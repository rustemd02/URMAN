using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public sealed record AddressBuildingRegistration(Node3D Building,string SourceKey,string BuildingId,string ParcelId,string AddressId,string StreetId,string Number,string Cadastral,Vector3 AccessPoint,Vector3 SignPoint,Vector3 Outward,string Role="public",IReadOnlyList<Vector3>? ApproachPath=null,Vector3? SignOutward=null,string? SignSurfaceName=null);

public partial class Act1ConnectedWorld
{
    public SettlementRegistry? AddressRegistry { get; private set; }
    public event Action<string>? AddressRead;
    public IReadOnlyList<SettlementIssue> AddressImportIssues => _addressImportIssues;
    public IReadOnlyList<SettlementIssue> AddressInactiveBindings => _addressInactiveBindings;
    private readonly List<SettlementIssue> _addressImportIssues=[];
    private readonly List<SettlementIssue> _addressInactiveBindings=[];
    private readonly List<AddressBuildingRegistration> _addressExtraBuildings=[];
    private readonly List<(Node3D Building,string SourceKey,string PrimaryAddressId,string Role)> _addressInheritedBuildings=[];
    private readonly List<(string AccessId,Vector3 Point)> _addressPendingAccess=[];
    // Every value is a freshly built array from the verifier's Compact(), and no
    // code writes into its elements afterwards: re-verification replaces the whole
    // array. RefreshVerifiedWinterFootpaths relies on that — it memoises each route's
    // revision string by array identity, so an in-place edit here would silently keep
    // a stale revision and the old visible path.
    private readonly Dictionary<string,Vector3[]> _addressVerifiedPaths=new(StringComparer.Ordinal);
    private bool _addressGraphNeedsAttachment;
    private readonly global::Godot.Collections.Dictionary _addressAccessCommitFrames=new();
    private readonly global::Godot.Collections.Dictionary _addressAccessAttachFrames=new();
    private long _addressGraphAttachmentCount;
    internal bool AddressGraphAttachmentPending=>_addressGraphNeedsAttachment;
    internal ulong AddressGraphAttachmentFrame { get; private set; }=ulong.MaxValue;
    private readonly Dictionary<string,Vector3[]> _addressApproachPaths=new(StringComparer.Ordinal);
    private readonly List<AddressSignVisualComponent> _addressSigns=[];
    private Node3D? _addressRoot;
    private bool _addressRegistryBuildStarted;

    /// <summary>Register an existing building before BuildAddressRegistry. Geometry,
    /// collision, narrative and saving remain with their current owners.</summary>
    public void RegisterAddressedBuilding(AddressBuildingRegistration registration)
    {
        if(AddressRegistry is not null||_addressRegistryBuildStarted)throw new InvalidOperationException("Register buildings before importing the address registry.");
        if(_addressExtraBuildings.Any(r=>r.SourceKey==registration.SourceKey||r.AddressId==registration.AddressId))
            throw new InvalidOperationException("Duplicate public-building registration.");
        _addressExtraBuildings.Add(registration);
    }
    /// <summary>Authored waypoints are requests to the physical verifier. They
    /// become graph geometry only after every segment has been walked by it.</summary>
    public IReadOnlyList<Vector3> AddressApproachPath(string accessId)
        =>_addressApproachPaths.TryGetValue(accessId,out var path)?Array.AsReadOnly(path):Array.Empty<Vector3>();
    public void RegisterAddressInheritedBuilding(Node3D building,string sourceKey,string primaryAddressId,string role)
    {
        if(AddressRegistry is not null||_addressRegistryBuildStarted)throw new InvalidOperationException("Register inherited buildings before importing addresses.");
        if(string.IsNullOrWhiteSpace(sourceKey)||_addressInheritedBuildings.Any(r=>r.SourceKey==sourceKey||r.Building==building))
            throw new InvalidOperationException("Inherited building requires a unique committed source key.");
        _addressInheritedBuildings.Add((building,sourceKey,primaryAddressId,role));
    }

    public void BuildAddressRegistry()
    {
        foreach(var job in BuildAddressRegistryJobs())job();
    }

    internal IEnumerable<Action> BuildAddressRegistryJobs()
    {
        if(AddressRegistry is not null)yield break;
        if(_addressRegistryBuildStarted)throw new InvalidOperationException("The settlement address registry build has already started.");

        const int nodeBatchSize=256;
        var worldNodes=new List<Node3D>();
        var worldMeshes=new List<MeshInstance3D>();
        var interactionTargets=new List<InteractionTarget>();
        var nodesByName=new Dictionary<string,List<Node3D>>(StringComparer.Ordinal);
        var traversal=new Stack<(Node Parent,int NextChild)>();
        var traversalStarted=false;
        var traversalComplete=false;
        while(!traversalComplete)
        {
            yield return () =>
            {
                if(!traversalStarted)
                {
                    traversal.Push((this,0));
                    traversalStarted=true;
                }
                var visited=0;
                while(visited<nodeBatchSize&&traversal.Count>0)
                {
                    var frame=traversal.Pop();
                    visited++;
                    if(!IsLiveAddressNode(frame.Parent))continue;
                    var childCount=frame.Parent.GetChildCount();
                    if(frame.NextChild>=childCount)continue;
                    var candidate=frame.Parent.GetChild(frame.NextChild);
                    if(frame.NextChild+1<childCount)traversal.Push((frame.Parent,frame.NextChild+1));
                    if(!IsLiveAddressNode(candidate))continue;
                    if(candidate.GetChildCount()>0)traversal.Push((candidate,0));
                    if(candidate is not Node3D node)continue;
                    worldNodes.Add(node);
                    var name=node.Name.ToString();
                    if(!nodesByName.TryGetValue(name,out var matches))nodesByName.Add(name,matches=[]);
                    matches.Add(node);
                    if(node is MeshInstance3D mesh)worldMeshes.Add(mesh);
                    if(node is InteractionTarget target)interactionTargets.Add(target);
                }
                traversalComplete=traversal.Count==0;
            };
        }
        IEnumerable<Node3D> VisibleNodesNamed(string name)
            =>nodesByName.TryGetValue(name,out var matches)?matches.Where(node=>IsLiveAddressNode(node)&&node.IsVisibleInTree()):Array.Empty<Node3D>();
        RegisterAuthoredAddressAuxiliaries(VisibleNodesNamed);

        _addressRegistryBuildStarted=true;
        var registry=new SettlementRegistry();
        using var manifest=JsonDocument.Parse(global::Godot.FileAccess.GetFileAsString("res://content/urman.settlement.addresses.v1.json"));
        foreach(var row in manifest.RootElement.GetProperty("streets").EnumerateArray())
        {
            var street=row;
            yield return () => AddAddressStreetFromManifest(registry,street);
        }

        // Reserve every source address before visibility filtering and extras.
        foreach(var row in manifest.RootElement.GetProperty("buildings").EnumerateArray())
        {
            var address=row;
            yield return () => registry.ReserveAuthoredAddress(
                address.GetProperty("addressId").GetString()!,
                address.GetProperty("streetId").GetString()!,
                address.GetProperty("number").GetString()!);
        }

        yield return () =>
        {
            _addressRoot=new Node3D{Name="SettlementAddressPresentation"};
            _addressRoot.SetMeta("dataSource","res://content/urman.settlement.addresses.v1.json");
            _addressRoot.SetMeta("stateOwner","RuntimeBridge");
            AddChild(_addressRoot);
        };
        yield return () => ImportAddressRoads(registry,worldMeshes,worldNodes);

        AddressFacadeMount.PreparedWorldFaces? preparedWorldFaces=null;
        yield return () => preparedWorldFaces=AddressFacadeMount.PrepareWorldFaces(this);

        var imported=new HashSet<Node3D>();
        foreach(var row in manifest.RootElement.GetProperty("buildings").EnumerateArray())
        {
            var building=row;
            yield return () => ImportManifestAddressBuilding(
                building,VisibleNodesNamed,interactionTargets,imported,preparedWorldFaces!,registry);
        }

        foreach(var registration in _addressExtraBuildings)
        {
            var building=registration;
            yield return () =>
            {
                if(IsLiveAddressNode(building.Building)&&imported.Add(building.Building))ImportAddressBuilding(building,interactionTargets,registry);
            };
        }

        if(manifest.RootElement.TryGetProperty("addressAliases",out var aliases))
        {
            foreach(var alias in aliases.EnumerateObject())
            {
                var item=alias;
                yield return () =>
                {
                    var canonical=item.Value.GetString()!;
                    if(registry.Addresses.ContainsKey(canonical))registry.AddAddressAlias(item.Name,canonical);
                    else _addressImportIssues.Add(new("ALIAS_TARGET_NOT_IMPORTED",item.Name,canonical));
                };
            }
        }

        foreach(var inherited in _addressInheritedBuildings)
        {
            var item=inherited;
            yield return () =>
            {
                if(!IsLiveAddressNode(item.Building))return;
                if(!registry.TryResolve(item.PrimaryAddressId,out var address))
                    throw new InvalidOperationException("Inherited building has no imported primary address: "+item.PrimaryAddressId);
                ImportAddressAuxiliary(item.Building,item.SourceKey,registry.Buildings[address.BuildingId],item.Role,registry);
                imported.Add(item.Building);
            };
        }

        foreach(var job in ImportStandaloneAddressParcelJobs(imported,VisibleNodesNamed,registry))yield return job;

        foreach(var job in AuditUnboundDwellingsJobs(worldNodes,imported,nodeBatchSize))yield return job;

        foreach(var job in ImportAddressAuxiliaryJobs(imported,worldNodes,registry,nodeBatchSize))yield return job;
        yield return () => ImportAddressConstraints(registry);
        yield return () => FinalizeAddressRegistry(registry);
    }

    private static bool IsLiveAddressNode(Node node)=>GodotObject.IsInstanceValid(node)&&node.IsInsideTree();

    private IEnumerable<Action> AuditUnboundDwellingsJobs(IReadOnlyList<Node3D> worldNodes,HashSet<Node3D> imported,int batchSize)
    {
        for(var start=0;start<worldNodes.Count;start+=batchSize)
        {
            var batchStart=start;
            yield return () =>
            {
                var end=Math.Min(batchStart+batchSize,worldNodes.Count);
                for(var index=batchStart;index<end;index++)
                {
                    var dwelling=worldNodes[index];
                    if(!IsLiveAddressNode(dwelling)||!dwelling.IsVisibleInTree()||!dwelling.HasMeta("logicalAnchor")
                        ||dwelling.HasMeta("presentationOnlyInstance")||imported.Contains(dwelling))continue;
                    var hasDwelling=false;
                    var childCount=dwelling.GetChildCount();
                    for(var childIndex=0;childIndex<childCount;childIndex++)
                    {
                        if(dwelling.GetChild(childIndex) is not Node3D child)continue;
                        var childName=child.Name.ToString();
                        if(childName.Contains("_Dwelling",StringComparison.Ordinal)||child.Name=="DwellingFacade_TimberPlaster")
                        {
                            hasDwelling=true;
                            break;
                        }
                    }
                    if(hasDwelling)_addressImportIssues.Add(new("UNBOUND_DWELLING",dwelling.Name.ToString(),dwelling.GetMeta("logicalAnchor").AsString()));
                }
            };
        }
    }

    private static void AddAddressStreetFromManifest(SettlementRegistry registry,JsonElement row)
    {
        var origin=row.GetProperty("origin");
        registry.AddStreet(new(row.GetProperty("id").GetString()!,row.GetProperty("tatar").GetString()!,row.GetProperty("russian").GetString()!,
            new(origin[0].GetDouble(),origin[1].GetDouble(),origin[2].GetDouble()),row.GetProperty("oddSide").GetString()!,row.GetProperty("protected").GetBoolean()));
    }

    private void ImportManifestAddressBuilding(JsonElement row,Func<string,IEnumerable<Node3D>> visibleNodesNamed,
        IReadOnlyList<InteractionTarget> interactionTargets,HashSet<Node3D> imported,
        AddressFacadeMount.PreparedWorldFaces preparedWorldFaces,SettlementRegistry registry)
    {
        var name=row.GetProperty("sourceName").GetString()!;
        var replacement=_addressExtraBuildings.SingleOrDefault(e=>IsLiveAddressNode(e.Building)&&e.Building.Name==name);
        if(replacement is not null)
        {
            // A rebuilt room keeps its authored manifest position as well as its
            // registered IDs. Do not put it behind background houses.
            if(IsLiveAddressNode(replacement.Building)&&imported.Add(replacement.Building))ImportAddressBuilding(replacement,interactionTargets,registry);
            return;
        }
        var node=visibleNodesNamed(name).FirstOrDefault();
        if(node is null)return; // Retired/hidden source bindings stay reserved in data.
        // HidePresentationNode hides meshes, not necessarily the root. The old
        // greybox root must not become a second inhabited house.
        if(node.HasMeta("authoredExteriorKitSuppressionReason")
            &&!FindDescendants<MeshInstance3D>(node).Any(m=>m.Mesh is not null&&m.IsVisibleInTree()))
        {
            _addressInactiveBindings.Add(new("RESERVED_REPLACED_SOURCE",row.GetProperty("addressId").GetString()!,
                name+": "+node.GetMeta("authoredExteriorKitSuppressionReason").AsString()));
            node.SetMeta("addressBindingInactive",true);
            imported.Add(node);
            return;
        }
        if(!TryAddressDoor(node,row.TryGetProperty("primaryDoor",out var doorName)?doorName.GetString():null,out var door,out var outward))
        {
            _addressImportIssues.Add(new("DOOR_NOT_IMPORTED",row.GetProperty("addressId").GetString()!,node.GetPath().ToString()));
            return;
        }
        var access=AddressGround(door+outward*1.05f);
        if(row.TryGetProperty("accessXZ",out var accessRow))
        {
            access=AddressGround(new(accessRow[0].GetSingle(),0,accessRow[1].GetSingle()));
        }
        // Explicit accessXZ values are audited data. Import never drags an
        // entrance point along a stale transform.
        var addressId=row.GetProperty("addressId").GetString()!;
        if(addressId=="ADR-BABAI")
        {
            var target=interactionTargets.FirstOrDefault(t=>IsLiveAddressNode(t)&&t.Name=="HouseDoor");
            if(target is not null)access=AddressGround(target.GlobalPosition+outward*.85f);
        }
        else if(addressId=="ADR-FAP")
        {
            var target=interactionTargets.FirstOrDefault(t=>IsLiveAddressNode(t)&&t.TargetZoneId=="fap_clinic");
            if(target is not null)access=AddressGround(target.GlobalPosition+outward*.85f);
        }
        string? signSurface=row.TryGetProperty("signSurface",out var surfaceRow)?surfaceRow.GetString():null;
        var signOutward=outward;
        if(signSurface is not null)
        {
            var surface=FindDescendants<MeshInstance3D>(node).Single(n=>IsLiveAddressNode(n)&&n.Name==signSurface&&n.Mesh is not null&&n.IsVisibleInTree());
            signOutward=surface.GlobalBasis*Vector3.Right;signOutward.Y=0;signOutward=signOutward.Normalized();
        }
        node.SetMeta("addressSignDoor",door);
        node.SetMeta("addressSignPreferredOutward",signOutward);
        var mounted=AddressFacadeMount.TryFind(node,door,signOutward,this,out var sign,out var mountedOutward,out var mountOwner,out var mountFailure,
            signSurface,preparedWorldFaces);
        if(mounted)signOutward=mountedOutward;
        else _addressImportIssues.Add(new("SIGN_MOUNT_NOT_FOUND",addressId,node.GetPath()+": "+mountFailure));
        node.SetMeta("addressSignMountAvailable",mounted);
        node.SetMeta("addressSignMountOwner",mountOwner);
        var registration=new AddressBuildingRegistration(node,row.GetProperty("sourceKey").GetString()!,row.GetProperty("buildingId").GetString()!,
            row.GetProperty("parcelId").GetString()!,addressId,row.GetProperty("streetId").GetString()!,row.GetProperty("number").GetString()!,
            row.GetProperty("cadastral").GetString()!,access,sign,outward,row.GetProperty("role").GetString()!,
            SignOutward:signOutward,SignSurfaceName:signSurface);
        ImportAddressBuilding(registration,interactionTargets,registry);
        imported.Add(node);
    }

    private IEnumerable<Action> ImportAddressAuxiliaryJobs(HashSet<Node3D> primary,IReadOnlyList<Node3D> worldNodes,
        SettlementRegistry registry,int batchSize)
    {
        var ownersByParent=new Dictionary<Node,List<Node3D>>();
        foreach(var owner in primary)
        {
            if(!IsLiveAddressNode(owner)||!owner.HasMeta("building_id")||owner.HasMeta("addressInherited"))continue;
            var parent=owner.GetParent();
            if(parent is null)continue;
            if(!ownersByParent.TryGetValue(parent,out var siblings))ownersByParent.Add(parent,siblings=[]);
            siblings.Add(owner);
        }

        for(var start=0;start<worldNodes.Count;start+=batchSize)
        {
            var batchStart=start;
            var candidates=new List<Node3D>();
            yield return () =>
            {
                candidates.Clear();
                var end=Math.Min(batchStart+batchSize,worldNodes.Count);
                for(var index=batchStart;index<end;index++)
                {
                    var node=worldNodes[index];
                    if(!IsLiveAddressNode(node)||!node.IsVisibleInTree()||!node.HasMeta("logicalAnchor")
                        ||node.HasMeta("presentationOnlyInstance")||primary.Contains(node))continue;
                    var hasShed=false;
                    var childCount=node.GetChildCount();
                    for(var childIndex=0;childIndex<childCount;childIndex++)
                    {
                        if(node.GetChild(childIndex) is Node3D child
                            &&child.Name.ToString().StartsWith("OutbuildingShed_",StringComparison.Ordinal))
                        {
                            hasShed=true;
                            break;
                        }
                    }
                    if(hasShed)candidates.Add(node);
                }
            };

            foreach(var candidate in candidates)
            {
                var node=candidate;
                yield return () =>
                {
                    if(!IsLiveAddressNode(node)||!node.IsVisibleInTree()||!node.HasMeta("logicalAnchor")
                        ||node.HasMeta("presentationOnlyInstance")||primary.Contains(node))return;
                    var parent=node.GetParent();
                    if(parent is null||!ownersByParent.TryGetValue(parent,out var owners))
                    {
                        _addressImportIssues.Add(new("AUXILIARY_OWNER_UNBOUND",node.Name.ToString(),"Explicit authored parcel ownership is required."));
                        return;
                    }
                    Node3D? owner=null;
                    foreach(var possibleOwner in owners)
                    {
                        if(!IsLiveAddressNode(possibleOwner)||possibleOwner.GetParent()!=parent
                            ||!possibleOwner.HasMeta("building_id")||possibleOwner.HasMeta("addressInherited"))continue;
                        if(owner is not null)
                        {
                            owner=null;
                            break;
                        }
                        owner=possibleOwner;
                    }
                    if(owner is null)
                    {
                        _addressImportIssues.Add(new("AUXILIARY_OWNER_UNBOUND",node.Name.ToString(),"Explicit authored parcel ownership is required."));
                        return;
                    }
                    var ownerId=owner.GetMeta("building_id").AsString();
                    if(!registry.Buildings.TryGetValue(ownerId,out var main))
                        throw new InvalidOperationException("Explicit auxiliary owner was not imported: "+node.Name);
                    var source="act1/outbuilding/"+node.Name;
                    ImportAddressAuxiliary(node,source,main,"shed",registry);
                };
            }
        }
    }

    private void FinalizeAddressRegistry(SettlementRegistry registry)
    {
        // ImportAddressRoads already built the final road graph. Registrations
        // above add addresses and constraints, not road vertices or streets.
        SetMeta("addressAccessCommitFrames",_addressAccessCommitFrames);
        SetMeta("addressAccessAttachFrames",_addressAccessAttachFrames);
        SetMeta("addressGraphAttachmentFrame",-1L);
        SetMeta("addressGraphAttachmentCount",0L);
        var audit=new AddressAccessVerifier{Name="AddressAccessVerification"};
        audit.Initialize(this,_addressPendingAccess.ToArray());
        AddChild(audit);
        SetMeta("addressRegistryVersion",SettlementRegistry.RegistryVersion);
        SetMeta("addressRegistryCount",registry.Addresses.Count);
        SetMeta("addressImportIssues",_addressImportIssues.Count);
        SetMeta("addressInactiveBindings",_addressInactiveBindings.Count);
        AddressRegistry=registry;
    }

    private void RegisterAuthoredAddressAuxiliaries(Func<string,IEnumerable<Node3D>> visibleNodesNamed)
    {
        // These are committed import bindings, transcribed from the actual
        // AddAct1AuthoredExteriorParcel calls and named holding declarations in
        // Act1ConnectedWorld. A shared presentation parent contains many plots;
        // neither sibling count nor nearest-house distance establishes ownership.
        var bindings=new (string Source,string Primary,string Evidence)[]
        {
            ("ArrivalEastNearAuthoredShed","ADR-H009","ArrivalEastNearAuthoredFacade parcel call"),
            ("ArrivalForwardWestShed","ADR-H016","ArrivalForwardWestFacade parcel call"),
            ("ArrivalForwardEastShed","ADR-H017","ArrivalForwardEastFacade parcel call"),
            ("ArrivalFarWestShed","ADR-H003","ArrivalFarWestFacade parcel call"),
            ("PerimeterWestArrivalShed","ADR-H006","PerimeterWestArrivalFacade parcel call"),
            ("PerimeterEastArrivalShed","ADR-H007","PerimeterEastArrivalFacade parcel call"),
            ("EastStreetFarHoldingShed","ADR-H037","EastStreetFarHolding fenced plot and storage declaration"),
            ("ZiratWestHoldingShed","ADR-H027","ZiratWestLateralHouse enclosed holding and gate"),
            ("PerimeterEastStreetShed","ADR-H035","MainStreetEastNearMidHouse explicitly owns this holding's storage"),
            ("EastStreetSideClosureShed","ADR-H035","EastStreetSideClosureParcel explicitly belongs to the near-mid holding"),
            ("BabaiEastDepthServiceShed","ADR-BABAI","house_old_pc@east-depth-service-yard authored owner")
        };
        foreach(var binding in bindings)
        {
            var source=visibleNodesNamed(binding.Source).SingleOrDefault();
            if(source is null||_addressInheritedBuildings.Any(r=>r.Building==source))continue;
            source.SetMeta("addressParcelOwnershipEvidence",binding.Evidence);
            RegisterAddressInheritedBuilding(source,"act1/outbuilding/"+binding.Source,binding.Primary,"shed");
        }
    }

    private void ReconcileAddressSignsAfterFrontages()
    {
        // Frontages need the imported registry, but can obscure a mount chosen
        // before their meshes existed. Reuse the same geometry policy after
        // construction; keep every still-supported sign exactly where it was.
        var sources=FindDescendants<Node3D>(this)
            .Where(n=>n.HasMeta("address_id")&&n.HasMeta("addressSignDoor"))
            .ToDictionary(n=>n.GetMeta("address_id").AsString(),StringComparer.Ordinal);
        // A plate is excluded from the sightline geometry. Moving a plate or
        // fitting its backing leaves every other candidate face unchanged.
        AddressFacadeMount.PreparedWorldFaces? faces = null;
        foreach(var sign in _addressSigns.ToArray())
        {
            if(sign.HasMeta("timberGateMount"))continue;
            if(!sources.TryGetValue(sign.AddressId,out var source))continue;
            var surface=source.HasMeta("addressSignSurfaceName")?source.GetMeta("addressSignSurfaceName").AsString():null;
            faces ??= AddressFacadeMount.PrepareWorldFaces(this);
            var mount=AddressFacadeMount.Inspect(source,sign.GlobalPosition,sign.GlobalBasis.Z,this,surface,faces);
            if(mount.Supported)
            {
                sign.FitBacking(mount.Depth);
                continue;
            }
            if(!AddressFacadeMount.TryFind(source,source.GetMeta("addressSignDoor").AsVector3(),
                source.GetMeta("addressSignPreferredOutward").AsVector3(),this,
                out var point,out var outward,out var owner,out var failure,surface,faces))
            {
                _addressImportIssues.Add(new("SIGN_MOUNT_OCCLUDED",sign.AddressId,failure));
                source.SetMeta("addressSignMountAvailable",false);
                _addressSigns.Remove(sign);
                sign.QueueFree();
                continue;
            }
            if(sign.AddressId=="ADR-MOSQUE"&&surface=="MosqueOfficeConnectionNorth"
                &&!IsMosqueAddressMountOnExteriorFace(source,point,outward,out var exteriorFailure))
            {
                _addressImportIssues.Add(new("SIGN_MOUNT_OCCLUDED",sign.AddressId,exteriorFailure));
                source.SetMeta("addressSignMountAvailable",false);
                source.SetMeta("addressSignMountFailure",exteriorFailure);
                _addressSigns.Remove(sign);
                sign.QueueFree();
                continue;
            }
            sign.GlobalPosition=point;
            sign.GlobalBasis=new Basis(Vector3.Up,Mathf.Atan2(outward.X,outward.Z));
            source.SetMeta("addressSignMountOwner",owner);
            sign.FitBacking(AddressFacadeMount.Inspect(source,point,outward,this,surface,faces).Depth);
        }
        SetMeta("addressImportIssues",_addressImportIssues.Count);
    }

    private void ImportAddressBuilding(AddressBuildingRegistration r,IReadOnlyList<InteractionTarget> interactionTargets,SettlementRegistry registry)
    {
        if(!IsLiveAddressNode(r.Building))return;
        var accessId="ACC-"+r.AddressId;
        var footprint=AddressFootprint(r.Building);
        IReadOnlyList<SettlementPoint> parcelPolygon;
        if (VillagePlan.Current.LotsById.TryGetValue(r.AddressId, out var lot))
        {
            // The cadastral edge follows the surveyed posts, including skew
            // corners shared by two owners. The building envelope is separate.
            parcelPolygon = lot.Corners.Select(c => new SettlementPoint(c.X, 0, c.Y)).ToArray();
            static bool Inside(YardLot plot, Vector3 feet) =>
                plot.Contains(new(feet.X, feet.Z));
            if (lot.Kind == "kit" && r.Role == "residential" && r.ApproachPath is null
                && !Inside(lot, r.AccessPoint) && r.Building.HasMeta("addressSignDoor"))
            {
                // Relocated kit houses can carry a world-space accessXZ from
                // the former site. Recover the actual seni landing, leaving
                // room for the projecting sill on the return wall. The normal
                // standing-body verifier must still reach this point.
                var door = r.Building.GetMeta("addressSignDoor").AsVector3();
                var across = Vector3.Up.Cross(r.Outward).Normalized();
                var side = (door - r.Building.GlobalPosition).Dot(across);
                var offset = Mathf.Abs(side) > 1f ? .16f * Mathf.Sign(side) : 0f;
                r = r with { AccessPoint = AddressGround(door + r.Outward * 1.20f + across * offset) };
                r.Building.SetMeta("addressAccessOwner", "relocated dwelling door");
            }
            if (lot.Kind != "keep" && r.Role == "residential" && !Inside(lot, r.AccessPoint))
                throw new InvalidOperationException("Residential entrance is outside its surveyed parcel: " + r.AddressId);
        }
        else parcelPolygon=AddressParcelPolygon(footprint,AddressPoint(r.AccessPoint));
        if(r.ApproachPath is {Count:>0} approach)
        {
            if(approach.Any(p=>!p.IsFinite())||approach[^1].DistanceTo(r.AccessPoint)>.03f)
                throw new InvalidOperationException("Authored approach must contain finite world points and finish at its real access point: "+r.AddressId);
            _addressApproachPaths.Add(accessId,approach.ToArray());
        }
        var parcel=new SettlementParcel(r.ParcelId,r.Cadastral.Split('-')[1],r.Cadastral,r.BuildingId,accessId,parcelPolygon);
        var record=new AddressRecord(r.AddressId,r.BuildingId,r.ParcelId,r.StreetId,r.Number,accessId,[]);
        registry.Register(new(r.BuildingId,r.SourceKey,r.ParcelId,r.AddressId,r.Role,AddressPoint(r.Building.GlobalPosition),footprint),
            parcel,record,new(accessId,r.BuildingId,"entrance",AddressPoint(r.AccessPoint),"","pending-physics"));
        foreach(var (key,value) in new[]{("building_id",r.BuildingId),("parcel_id",r.ParcelId),("address_id",r.AddressId),("settlement_source_key",r.SourceKey)})
            r.Building.SetMeta(key,value);
        r.Building.SetMeta("addressAccessPoint",r.AccessPoint);
        if(r.SignSurfaceName is not null)r.Building.SetMeta("addressSignSurfaceName",r.SignSurfaceName);
        _addressPendingAccess.Add((accessId,r.AccessPoint));
        var doorBasis=new Basis(Vector3.Up,Mathf.Atan2(r.Outward.X,r.Outward.Z));
        if(!r.Building.HasMeta("addressSignMountAvailable") || r.Building.GetMeta("addressSignMountAvailable").AsBool())
        {
            var plate=new AddressSignVisualComponent();
            _addressRoot!.AddChild(plate);
            plate.Bind(registry,r.AddressId);
            if(r.AddressId=="ADR-MOSQUE")ApplyMosqueAddressArtwork(plate);
            if (r.SourceKey.StartsWith("act1/square/",StringComparison.Ordinal)) plate.FitBacking(.035f);
            plate.GlobalPosition=r.SignPoint;
            var signOutward=r.SignOutward??r.Outward;
            plate.GlobalBasis=new Basis(Vector3.Up,Mathf.Atan2(signOutward.X,signOutward.Z));
            _addressSigns.Add(plate);
            var read=new InteractionTarget{Name="Read_"+r.AddressId,InteractionId="urman.address:read/"+r.AddressId,Prompt="Прочитать табличку",
                CollisionLayer=4,CollisionMask=0,PresentationRepeatAvailable=()=>true};
            plate.AddChild(read);
            read.AddChild(new CollisionShape3D{Shape=new BoxShape3D{Size=new(1.20f,.44f,.07f)}});
            read.PresentationRepeat=()=>
            {
                AddressRead?.Invoke(r.AddressId);
                (GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)?.NotifyTraversal(registry.FormatAddress(r.AddressId));
            };
        }
        // Existing hero/public interactions continue to own their real doors.
        // Later imports add Read_/Knock_ targets with empty zone/dialogue IDs, so
        // the pre-address action snapshot preserves the old action predicate.
        var hasDoorAction=interactionTargets.Any(t=>IsLiveAddressNode(t)&&t.GlobalPosition.DistanceTo(r.AccessPoint+Vector3.Up)<2.6f
            && (t.TargetZoneId.Length>0 || t.DialogueId.Length>0));
        if(r.Role=="residential" && r.AddressId!="ADR-BABAI" && !hasDoorAction)
        {
            var knock=new InteractionTarget{Name="Knock_"+r.AddressId,InteractionId="urman.address:knock/"+r.AddressId,
                Prompt="Постучать",CollisionLayer=4,CollisionMask=0,PresentationRepeatAvailable=()=>true};
            _addressRoot!.AddChild(knock);
            knock.GlobalPosition=r.AccessPoint-r.Outward*.8f+Vector3.Up;
            knock.AddChild(new CollisionShape3D{Shape=new BoxShape3D{Size=new(.85f,1.65f,.20f)}});
            knock.GlobalBasis=doorBasis;
            knock.PresentationRepeat=()=>
            {
                // Knocking is a knuckle tap, not a door swing: door_creak here
                // sounded like the door opening while the notice says nobody
                // answered. wood_tap is the honest stand-in until a real knock
                // sample is recorded (review 2026-09-28, R062).
                UiFoley.PlayWorld(knock,knock.GlobalPosition,"wood_tap");
                (GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)?.NotifyTraversal(
                    "Никто не открыл. "+registry.FormatAddress(r.AddressId)+". Можно свериться с записной книжкой.");
            };
        }
    }
    private void ImportAddressAuxiliary(Node3D node,string source,SettlementBuilding main,string role,SettlementRegistry registry)
    {
        if(!IsLiveAddressNode(node))return;
        var id=SettlementRegistry.StableId("BLD",source);
        registry.RegisterAuxiliary(new(id,source,main.ParcelId,main.AddressId,role,AddressPoint(node.GlobalPosition),AddressFootprint(node)));
        node.SetMeta("building_id",id);node.SetMeta("parcel_id",main.ParcelId);node.SetMeta("address_id",main.AddressId!);
        node.SetMeta("addressInherited",true);node.SetMeta("settlement_source_key",source);
    }

    private void ImportAddressRoads(SettlementRegistry registry,IReadOnlyList<MeshInstance3D> worldMeshes,IReadOnlyList<Node3D> worldNodes)
    {
        void Road(string id,string street,IReadOnlyList<Vector2> points,double width,SettlementTravelMode modes)
        {
            registry.Graph.AddRoad(new(id,street,points.Select(p=>AddressPoint(AddressGround(new(p.X,0,p.Y)))).ToArray(),width,"snow_trampled",modes));
        }
        // Surface strips stop at the main road's shoulder. Navigation needs
        // the centreline junction even when the carriageways already overlap.
        var main = AgentBAct1Layout.MainRoadAxis;
        Vector2 MainJoin(Vector2 tip)
        {
            for (var i = 1; i < main.Length; i++)
            {
                var a = main[i - 1];
                var b = main[i];
                if (tip.Y <= a.Y && tip.Y >= b.Y && a.Y > b.Y)
                    return a.Lerp(b, (tip.Y - a.Y) / (b.Y - a.Y));
            }
            throw new InvalidDataException($"Street junction outside Tukay: {tip}");
        }
        Road("authored/main-axis", "tukay", main, 4.5, SettlementTravelMode.All);
        Road("authored/fap-axis","urman",AgentBAct1Layout.FapBranchAxis,3.8,SettlementTravelMode.All);
        var bridgeApproach = AgentBAct1Layout.BridgeApproachAxis;
        Road("authored/bridge-approach-axis", "urman", bridgeApproach[..^2], 3.8, SettlementTravelMode.All);
        foreach (var path in ArrivalPaths.All.Concat(_civicApproaches))
        {
            // The old parcel now holds the office. Its stable road key is
            // retained. The mosque has its own surveyed approach across Tukay.
            var id = path.Id == "walk-plaza-office" ? "mosque-walk" : path.Id;
            Road("authored/" + id, path.Street, path.Points, path.Width, SettlementTravelMode.Foot);
        }
        var drive = AgentBAct1Layout.PlazaDriveAxis;
        var walk = AgentBAct1Layout.PlazaWalkAxis;
        Road("authored/plaza-drive", "urman", [MainJoin(drive[0]), .. drive, MainJoin(drive[^1])], 4.0, SettlementTravelMode.All);
        Road("authored/plaza-walk", "urman", [MainJoin(walk[0]), .. walk], 2.4, SettlementTravelMode.Foot);
        foreach(var road in OpenPartPlot().Roads)
            Road("authored/"+road.Id,road.Street,road.Points,road.Width,
                road.FootOnly ? SettlementTravelMode.Foot : SettlementTravelMode.All);
        Road("authored/zirat-axis","tukay",AgentBAct1Layout.ZiratRoadAxis,3.8,SettlementTravelMode.All);
        Road("authored/kara-axis","",AgentBAct1Layout.KaraRoadAxis,3.5,SettlementTravelMode.Foot);  // crosses on the suspension bridge
        var family = AgentBAct1Layout.HousePathAxis;
        Road("authored/house-path", "tukay", [MainJoin(family[0]), .. family], 1.15, SettlementTravelMode.Foot);
        foreach(var connector in Act1WorldLayout.Connectors)
            Road("connector/"+connector.ConnectorId,connector.ConnectorId.Contains("fap",StringComparison.Ordinal)?"urman":connector.ConnectorId.Contains("kara",StringComparison.Ordinal)?"":"tukay",
                [new(connector.Start.X,connector.Start.Z),new(connector.End.X,connector.End.Z)],connector.Width,
                connector.ConnectorId.Contains("kara",StringComparison.Ordinal)?SettlementTravelMode.Foot:SettlementTravelMode.All);
        // A bank stays reachable after the middle span falls. Only the
        // sloping deck edges follow the opening bridge's live state.
        Road("authored/ravine-bridge-approach", "urman", RavineBridgeApproach, 3.8, SettlementTravelMode.All);
        // Tamara Gennadievna's driveway: the car may turn into the breach.
        // The graph ends 1.3 m short of the fence face: its tip is where a standing
        // body is anchored, and inside the intact panels there is no such point.
        var driveway=TamaraFenceQuest.ApproachAxis.ToArray();
        if(driveway.Length>1)
        {
            var tip=driveway[^1];var back=driveway[^2];
            driveway[^1]=tip+(back-tip).Normalized()*Mathf.Min(1.3f,tip.DistanceTo(back)*.5f);
        }
        Road("authored/tamara-fence-approach","tukay",driveway,3.2,SettlementTravelMode.All);
        // Заречье: its streets come from the far-bank plot. The span between the bridge
        // approach and the first far street is the bridge itself (walkable until the night).
        foreach(var road in FarBankPlot().Roads.Append(VillagePlan.Current.WellWalk))
            Road("authored/"+road.Id,road.Street,road.Points,road.Width,
                road.FootOnly ? SettlementTravelMode.Foot : SettlementTravelMode.All);
        var bridgeCentre = RavineCentreX(RavineBridgeZ);
        var deck = new[] { -8f, -5.6f, 5.6f, 8f }.Select(dx =>
        {
            var x = bridgeCentre + dx;
            return new SettlementPoint(x, OpeningBridgeRoadHeight(x) + .035f, RavineBridgeZ);
        }).ToArray();
        registry.Graph.AddRoad(new("authored/ravine-bridge-span", "yar", deck, 2.8, "wood",
            SettlementTravelMode.Foot, GateKey: "ravine-intact"));
        if (FarBankBridgeApproach(FarBankPlot().Roads) is { } approach)
            Road("authored/" + approach.Id, approach.Street, approach.Points, approach.Width, SettlementTravelMode.Foot);
        registry.Graph.Rebuild(registry.Streets);
        foreach(var (name,street) in new[]{("ZiratWestHoldingAccess","usal"),("EastStreetPlotAccessPath","urman"),("ConnectiveWestHouseDrive","tukay"),("ReturnEastFarmDrive","tukay"),("FapClinicEntryPath","urman")})
        {
            var mesh=worldMeshes.FirstOrDefault(m=>IsLiveAddressNode(m)&&m.Name==name && m.Mesh is ArrayMesh && m.IsVisibleInTree());
            if(mesh?.Mesh is not ArrayMesh array)continue;
            using var plateArrays=array.SurfaceGetArrays(0);
            var vertices=plateArrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            if(vertices.Length<10 || vertices.Length%5!=0){_addressImportIssues.Add(new("PATH_MESH_FORMAT",name,"Expected existing five-column landform ribbon."));continue;}
            // Import the centre column of the actual rendered ribbon.
            var points=new List<SettlementPoint>();
            for(var i=2;i<vertices.Length;i+=20)points.Add(AddressPoint(AddressGround(mesh.GlobalTransform*vertices[i])));
            var last=AddressPoint(AddressGround(mesh.GlobalTransform*vertices[^3]));
            if(points[^1].DistanceXZ(last)>.01)points.Add(last);
            if(points.Count<2)continue;
            var nearest=registry.Graph.Nearest(points[0]);
            if(nearest is { } link && link.Distance>.01 && link.Distance<5)
                registry.Graph.AddRoad(new("surface-link/"+name,street,[link.Point,points[0]],1.1,"snow_trampled",SettlementTravelMode.Foot));
            registry.Graph.AddRoad(new("surface/"+name,street,points,1.1,"snow_trampled",SettlementTravelMode.Foot));
        }
        foreach(var node in worldNodes.Where(n=>IsLiveAddressNode(n)&&n.HasMeta("routePolyline")))
        {
            var points=node.GetMeta("routePolyline").AsString().Split('|').Select(x=>x.Split(','))
                .Where(x=>x.Length==2).Select(x=>AddressPoint(AddressGround(new(float.Parse(x[0],CultureInfo.InvariantCulture),0,float.Parse(x[1],CultureInfo.InvariantCulture))))).ToArray();
            if(points.Length<2)continue;
            var gate=node.Name.ToString().Contains("MainStreet",StringComparison.Ordinal)?"main-service-gate":"connective-service-gate";
            registry.Graph.AddRoad(new("route/"+node.Name,"",points,1.04,"snow_trampled",SettlementTravelMode.Foot,false,gate));
        }
        registry.Graph.GateIsOpen = key => key switch
        {
            "main-service-gate" => _mainStreetServiceGateCollision?.Disabled == true,
            "connective-service-gate" => _connectiveShedBypassGateCollision?.Disabled == true,
            "ravine-intact" => _intactOpeningBridge is { Visible: true },
            _ => false
        };
        registry.Graph.Rebuild(registry.Streets);
    }
    private void ImportAddressConstraints(SettlementRegistry registry)
    {
        // The southern gorge (relayout v3): nothing crosses it except on the suspension bridge.
        var gorgeNear=new List<SettlementPoint>();var gorgeFar=new List<SettlementPoint>();
        for(var x=AgentBAct1HeightField.MinX;x<=AgentBAct1HeightField.MaxX;x+=4f)
        {
            if(Math.Abs(x-SuspensionBridgeX)<2.5f){x=SuspensionBridgeX+2.5f;}
            gorgeNear.Add(new(x,0,GorgeNearRim(x)));gorgeFar.Add(new(x,0,GorgeFarRim(x)));
        }
        gorgeFar.Reverse();
        IReadOnlyList<SettlementPoint> gorgeWest=[..gorgeNear.Where(p=>p.X<SuspensionBridgeX),..gorgeFar.Where(p=>p.X<SuspensionBridgeX)];
        IReadOnlyList<SettlementPoint> gorgeEast=[..gorgeNear.Where(p=>p.X>SuspensionBridgeX),..gorgeFar.Where(p=>p.X>SuspensionBridgeX)];
        registry.AddConstraint(new("water/gorge-west","water",gorgeWest,SettlementTravelMode.All));
        registry.AddConstraint(new("water/gorge-east","water",gorgeEast,SettlementTravelMode.All));
        var ravineWest=new List<SettlementPoint>();var ravineEast=new List<SettlementPoint>();
        for(var z=-92f;z<=AgentBAct1HeightField.MaxZ;z+=4f)
        {
            var centre=AgentBAct1HeightField.RavineCentre(z);
            ravineWest.Add(new(centre-AgentBAct1HeightField.RavineHalfWidth,0,z));
            ravineEast.Add(new(centre+AgentBAct1HeightField.RavineHalfWidth,0,z));
        }
        ravineEast.Reverse();
        IReadOnlyList<SettlementPoint> ravine=[..ravineWest,..ravineEast];
        registry.AddConstraint(new("water/ravine","water",ravine,SettlementTravelMode.All));
        var min=AgentBAct1ExteriorLayer.ForestRingInnerMin;var max=AgentBAct1ExteriorLayer.ForestRingInnerMax;
        registry.AddConstraint(new("forest-ring","forest-edge",[new(min.X,0,min.Y),new(max.X,0,min.Y),new(max.X,0,max.Y),new(min.X,0,max.Y)],SettlementTravelMode.Car|SettlementTravelMode.Motorcycle));
        RegisterCarTravelPolicy(registry,gorgeWest,gorgeEast,ravine);
    }
    /// <summary>Vehicle drive policy. Cars and motorcycles can also use the
     /// terrain inside the authored settlement boundary. The verge width is
     /// 2.6 m: the largest gap from a carriageway edge to a real lot's front
     /// line is 2.36 m (ADR-H030, Tukay), so the band reaches every fenced
     /// parcel and its open gate; the only larger gaps belong to the two
     /// nominal kit plots with no visible building (3.10 m / 3.75 m). The
     /// gorge/ravine water and the forest ring still refuse, and the bridge
     /// mouth between the two gorge polygons is blocked for cars although the
     /// foot decks stay out of it. The horse cart remains on its corridor
     /// and yards; actual vehicle collision, support and slope checks stay in
     /// VehicleController.</summary>
    private void RegisterCarTravelPolicy(SettlementRegistry registry,IReadOnlyList<SettlementPoint> gorgeWest,IReadOnlyList<SettlementPoint> gorgeEast,IReadOnlyList<SettlementPoint> ravine)
    {
        var yards=new List<CarDriveLot>();
        foreach(var lot in YardLots())
            yards.Add(new(lot.Centre.X,lot.Centre.Y,lot.Yaw,lot.Size.X*.5f,lot.Size.Y*.5f));
        // The relocated babai yard is the open yard on the walk chain; its own
        // fences, gate, bath and workshop stay the physical stops. Bounds mirror
        // BabaiRelocation.OutsideNewYard (forward = x-DoorX, side = -(z-DoorZ)).
        yards.Add(new(
            BabaiRelocation.DoorX+(BabaiRelocation.YardBack+BabaiRelocation.YardFront)*.5f,
            BabaiRelocation.DoorZ-(BabaiRelocation.YardSideMin+BabaiRelocation.YardSideMax)*.5f,
            0f,(BabaiRelocation.YardFront-BabaiRelocation.YardBack)*.5f,
            (BabaiRelocation.YardSideMax-BabaiRelocation.YardSideMin)*.5f));
        // The two gorge polygons leave the suspension-bridge strip open so a
        // walking body can cross; a car must not use that mouth. Close it for
        // the car policy: x spans the excluded strip, z spans near to far rim.
        IReadOnlyList<SettlementPoint> bridgeMouth=
        [
            new(-4.0f,0,GorgeNearRim(-4.0f)),new(2.5f,0,GorgeNearRim(2.5f)),
            new(2.5f,0,GorgeFarRim(2.5f)),new(-4.0f,0,GorgeFarRim(-4.0f))
        ];
        var min=AgentBAct1ExteriorLayer.ForestRingInnerMin;var max=AgentBAct1ExteriorLayer.ForestRingInnerMax;
        registry.Graph.SetCarTravelPolicy(new(2.6,new CarBox(min.X,min.Y,max.X,max.Y),yards,[gorgeWest,gorgeEast,bridgeMouth,ravine])
        {OpenTerrainModes=SettlementTravelMode.Car|SettlementTravelMode.Motorcycle});
    }
    public bool CanVehicleTraverse(Vector3 from,Vector3 to,SettlementTravelMode mode,out string reason)
    {
        if(AddressRegistry is null){reason="Дорога ещё загружается.";return false;}
        return AddressRegistry.Graph.CanTraverse(AddressPoint(from),AddressPoint(to),mode,out reason);
    }
    /// <summary>Packed carriageway only, for surface-family queries. The car's
     /// verge and yard envelope is open snow, so it must not read as road.</summary>
    public bool OnVehicleCarriageway(Vector3 from,Vector3 to,SettlementTravelMode mode)
    {
        if(AddressRegistry is null)return false;
        return AddressRegistry.Graph.OnCarriageway(AddressPoint(from),AddressPoint(to),mode);
    }
    public void RefreshAddressSigns(){foreach(var sign in _addressSigns)if(GodotObject.IsInstanceValid(sign))sign.RefreshLabels();}
    internal void CommitAddressAccess(string accessId,Vector3[]? path,string failure,SettlementPoint? graphAnchor=null)
    {
        var registry=AddressRegistry!;
        if(path is null)
        {
            _addressVerifiedPaths.Remove(accessId);
            _addressAccessCommitFrames.Remove(accessId);
            _addressAccessAttachFrames.Remove(accessId);
            var removed=registry.Graph.RemoveVerifiedFootAccess(accessId);
            registry.SetAccessState(accessId,"blocked: "+failure);
            if(removed)AttachVerifiedAddressAccessPaths();
            return;
        }
        var access=registry.AccessPoints[accessId];
        var graphPath=path.Select(AddressPoint).ToArray();
        // Retain the exact double X/Z projection for graph connectivity, but keep
        // the supporting height verified by physics rather than the road's interpolated Y.
        if(graphAnchor is { } anchor)graphPath[0]=new(anchor.X,graphPath[0].Y,anchor.Z);
        if(path.Zip(path.Skip(1),(a,b)=>new Vector2(a.X-b.X,a.Z-b.Z).Length()).Any(length=>length>.00001f))
            registry.Graph.SetVerifiedFootAccess(accessId,graphPath);
        _addressVerifiedPaths[accessId]=path;
        _addressAccessCommitFrames[accessId]=(long)Engine.GetPhysicsFrames();
        _addressAccessAttachFrames.Remove(accessId);
        _addressGraphNeedsAttachment=true;
        // The physical verifier retains the actual supporting surface height,
        // including porch treads; do not put the registered entrance below it.
        registry.UpdateAccess(access with{Position=AddressPoint(path[^1]),State="pending-graph-attachment"});
    }
    internal void CompleteAddressAccessAudit()
    {
        if(_addressGraphNeedsAttachment)AttachVerifiedAddressAccessPaths();
        SetMeta("addressAccessAuditCompleted",true);
        SetMeta("addressAccessVerifiedCount",AddressRegistry!.AccessPoints.Values.Count(a=>a.State=="verified"));
    }
    // Attaching a verified subset does not declare the ordinary audit complete.
    internal void AttachVerifiedAddressAccessPaths()
    {
        var registry=AddressRegistry!;
        registry.Graph.Rebuild(registry.Streets);
        PublishVerifiedAddressAccessPaths();
    }

    internal void PublishVerifiedAddressAccessPaths()
    {
        var registry=AddressRegistry!;
        var start=registry.Graph.NodeAt(registry.Graph.Roads["authored/main-axis"].Points[0]);
        var connected=start is null?new HashSet<string>():registry.Graph.ReachableNodes(start,SettlementTravelMode.Foot);
        foreach(var (accessId,path) in _addressVerifiedPaths)
        {
            var nodeId=registry.Graph.NodeAt(AddressPoint(path[^1]));
            var access=registry.AccessPoints[accessId];
            var verified=nodeId is not null&&connected.Contains(nodeId);
            registry.UpdateAccess(access with{GraphNodeId=nodeId??"",State=verified?"verified":"graph-attachment-failed"});
            if(verified&&access.State=="pending-graph-attachment")
                _addressAccessAttachFrames[accessId]=(long)Engine.GetPhysicsFrames();
            else if(!verified)_addressAccessAttachFrames.Remove(accessId);
        }
        _addressGraphNeedsAttachment=false;
        AddressGraphAttachmentFrame=Engine.GetPhysicsFrames();
        SetMeta("addressGraphAttachmentFrame",(long)AddressGraphAttachmentFrame);
        SetMeta("addressGraphAttachmentCount",++_addressGraphAttachmentCount);
        RefreshVerifiedWinterFootpaths();
    }
    internal static Vector3 AddressGround(Vector3 p)=>new(p.X,AgentBAct1HeightField.CollisionGround(p.X,p.Z)+.035f,p.Z);
    internal static SettlementPoint AddressPoint(Vector3 p)=>new(p.X,p.Y,p.Z);
    internal static Vector3 AddressVector(SettlementPoint p)=>new((float)p.X,(float)p.Y,(float)p.Z);
    private static bool TryAddressDoor(Node3D building,string? preferred,out Vector3 center,out Vector3 outward)
    {
        center=default;outward=default;
        var meshes=FindDescendants<MeshInstance3D>(building).Where(m=>m.Mesh is not null).ToArray();
        var door=preferred is not null?meshes.FirstOrDefault(m=>m.Name==preferred):null;
        door??=meshes.Where(m=>m.IsVisibleInTree() && m.Name.ToString().Contains("Door",StringComparison.Ordinal)
            && !new[]{"Frame","Trim","Lintel","Handle","Step","Canopy","Awning","Hinge","Jamb","Rail","Recess"}.Any(s=>m.Name.ToString().Contains(s,StringComparison.Ordinal)))
            .OrderBy(m=>m.Name.ToString().Contains("StreetDoorClosed",StringComparison.Ordinal)?0:m.Name.ToString().Contains("SeniEntry_Door0_Leaf",StringComparison.Ordinal)?1:2)
            .ThenBy(m=>m.Name.ToString(),StringComparer.Ordinal).FirstOrDefault();
        door??=meshes.FirstOrDefault(m=>m.Name=="CoreFrontOpening");
        if(door?.Mesh is null)return false;
        var bounds=door.Mesh.GetAabb();center=door.GlobalTransform*(bounds.Position+bounds.Size*.5f);
        var axis=bounds.Size.X<bounds.Size.Z?Vector3.Right:Vector3.Back;
        outward=door.GlobalBasis*axis;outward.Y=0;outward=outward.Normalized();
        var fromHouse=center-building.GlobalPosition;fromHouse.Y=0;
        // The seni door faces the street even though its centre is behind the
        // dwelling origin. A centre-to-centre heuristic would point into the wall.
        var authoredLeaf=door.Name.ToString().Contains("SeniEntry_Door0_Leaf",StringComparison.Ordinal)
            || door.Name.ToString().Contains("StreetDoorClosed",StringComparison.Ordinal);
        if(!authoredLeaf && outward.Dot(fromHouse)<0)outward=-outward;
        if(outward.LengthSquared()<.1f)outward=Vector3.Back;
        return true;
    }
    public bool TryGetAddressSourceEntrance(string sourceName,out Vector3 center,out Vector3 outward)
    {
        var building=FindDescendants<Node3D>(this).FirstOrDefault(n=>n.Name==sourceName && n.IsVisibleInTree());
        center=default;outward=default;
        return building is not null && TryAddressDoor(building,null,out center,out outward);
    }
    private static IReadOnlyList<SettlementPoint> AddressFootprint(Node3D root)
    {
        var corners=new List<Vector3>();
        foreach(var mesh in new[]{root}.Concat(FindDescendants<Node3D>(root)).OfType<MeshInstance3D>().Where(m=>m.Mesh is not null && m.IsVisibleInTree()))
        {
            var b=mesh.Mesh!.GetAabb();
            for(var x=0;x<2;x++)for(var y=0;y<2;y++)for(var z=0;z<2;z++)
                corners.Add(mesh.GlobalTransform*(b.Position+new Vector3(b.Size.X*x,b.Size.Y*y,b.Size.Z*z)));
        }
        if(corners.Count==0)return [AddressPoint(root.GlobalPosition)];
        var minX=corners.Min(p=>p.X);var maxX=corners.Max(p=>p.X);var minZ=corners.Min(p=>p.Z);var maxZ=corners.Max(p=>p.Z);
        return [new(minX,0,minZ),new(maxX,0,minZ),new(maxX,0,maxZ),new(minX,0,maxZ)];
    }
    private static IReadOnlyList<SettlementPoint> AddressParcelPolygon(IReadOnlyList<SettlementPoint> footprint,SettlementPoint access)
    {
        var points=footprint.Append(access).ToArray();
        return [new(points.Min(p=>p.X)-.5,0,points.Min(p=>p.Z)-.5),new(points.Max(p=>p.X)+.5,0,points.Min(p=>p.Z)-.5),
            new(points.Max(p=>p.X)+.5,0,points.Max(p=>p.Z)+.5),new(points.Min(p=>p.X)-.5,0,points.Max(p=>p.Z)+.5)];
    }
}
