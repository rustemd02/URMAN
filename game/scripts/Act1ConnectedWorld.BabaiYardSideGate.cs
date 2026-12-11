using System;
using System.Linq;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private const string BabaiYardSideGateSlug = "babai-yard-loose-side-gate-board";
    private const string BabaiYardSideGateWoodPath = "res://assets/models/act1/babai-side-gate-wood-pbr-2k-v1.glb";

    // This frontage is surveyed in the final street frame. The old line
    // rotated with the yard, taking one end into the rebuilt window bay and
    // the moving board across the porch. Lay it parallel to the new facade.
    // The 1.37 m leaf opens towards the street, clear of the carriageway.
    private const float BabaiFenceX = BabaiRelocation.DoorX + 4.55f;
    private const float BabaiSideHingeZ = -6.17f;
    private const float BabaiServiceGapZ = BabaiSideHingeZ - 1.38f;
    private static Vector3 BabaiFenceStation(float z) => new(BabaiFenceX, 0f, z);

    // Keep this plan independent of terrain and the scene tree. It is
    // consumed while constructing the height field, before any house exists.
    internal static FarBankRoad BabaiPorchWalk => BabaiWalkPlan.Path;

    private static class BabaiWalkPlan
    {
        // The retained entry portal in room space: 1.325 * .82 + 2.634.
        private const float PortalZ = 3.7205f;
        private const float LandingX = BabaiRelocation.DoorX + BabaiHousePlan.PorchEnd - PortalZ;
        private const float LandingZ = BabaiRelocation.DoorZ;
        internal static readonly FarBankRoad Path = new("walk-babai-porch", "tukay",
            [AgentBAct1Layout.HousePathAxis[^1], new(BabaiFenceX - 1.27f, LandingZ + 3.06f),
             new(LandingX + 1.39f, LandingZ + 2.59f), new(LandingX + .91f, LandingZ + 1.61f),
             new(LandingX + .56f, LandingZ + .54f), new(LandingX, LandingZ)], 1.15f);
    }

    // The arrival path and the fence are in the final street frame. The
    // opening follows their intersection, including a revised street survey.
    private static float BabaiEntryZ
    {
        get
        {
            var axis = AgentBAct1Layout.HousePathAxis;
            var a = axis[^2];
            var b = axis[^1];
            return Mathf.Lerp(a.Y, b.Y, Mathf.InverseLerp(a.X, b.X, BabaiFenceX));
        }
    }

    private static Vector3[] BabaiYardSideGateLoopPoints =>
    [
        new(BabaiFenceX + 1f, 0f, BabaiEntryZ),
        new(BabaiFenceX + 1f, 0f, BabaiSideHingeZ + .75f),
        new(BabaiFenceX - 1f, 0f, BabaiSideHingeZ + .75f),
        new(BabaiFenceX - 1f, 0f, BabaiEntryZ),
        new(BabaiFenceX + 1f, 0f, BabaiEntryZ)
    ];

    // The path arrives at the actual deck edge. On a low patch of terrain,
    // divide only the measured rise into ordinary supported timber treads.
    private void FitBabaiPorchToPath()
    {
        if (_babaiNewExterior is not { } shell) return;
        var body = shell.GetNode<StaticBody3D>("BabaiContinuousShellContacts");
        var landing = body.GetNode<CollisionShape3D>("EntranceLandingContact");
        if (landing.Shape is not BoxShape3D deck || body.HasNode("EntryTread0")) return;
        var width = deck.Size.X - .14f;
        var front = landing.Position.Z + deck.Size.Z * .5f;
        var level = landing.Position.Y + deck.Size.Y * .5f;
        const float depth = .38f, maxRise = FirstPersonController.MaximumStepHeight - .04f;
        float GroundAt(float x, float z)
        {
            var point = shell.ToGlobal(new(landing.Position.X + x, level, front + z));
            return shell.ToLocal(GroundedYardPoint(point)).Y;
        }
        // Sample both feet along the full approach and just outside each
        // riser. Include the capsule lead-in when sizing the bottom step.
        var ground = level;
        var count = 0;
        for (var edge = 0; edge <= count; edge++)
        {
            var z = edge * depth + .25f;
            for (var i = -2; i <= 2; i++) ground = Math.Min(ground, GroundAt(i * width * .23f, z));
            count = Math.Clamp(Mathf.CeilToInt((level - ground) / maxRise) - 1, 0, 4);
        }
        if (count == 0) return;
        var rise = (level - ground) / (count + 1);
        var planks = PainterlyMaterialLibrary.ForColor("856d50", "wood_floor_planked");
        var footing = PainterlyMaterialLibrary.ForColor("847d70", "stone");
        for (var i = 0; i < count; i++)
        {
            var top = level - (i + 1) * rise;
            var at = new Vector3(landing.Position.X, top, front + (i + .5f) * depth);
            var height = top - ground + .055f;
            RuralPropGeometry.Block(shell, "EntryTread" + i, new(width, .055f, depth - .003f),
                at - Vector3.Up * .0275f, planks, .004f);
            RuralPropGeometry.Block(shell, "EntryRiser" + i, new(width - .046f, height - .055f, depth - .03f),
                at - Vector3.Up * ((height + .055f) * .5f), footing, .005f);
            body.AddChild(new CollisionShape3D
            {
                Name = "EntryTread" + i, Shape = new BoxShape3D { Size = new(width, height, depth) },
                Position = at - Vector3.Up * (height * .5f)
            });
        }
    }

    private const string BabaiStreetLeaf = "BabaiOpenYardLeaf";

    private static float FitBabaiStreetGate(Node3D core, StaticBody3D body)
    {
        var gate = core.GetNode<Node3D>("Act1AuthoredExteriorKitPresentation/BabaiYardAuthoredGate");
        gate.SetMeta("babaiRelocated", true);
        gate.GlobalPosition = GroundedYardPoint(BabaiFenceStation(BabaiEntryZ));
        gate.GlobalRotationDegrees = new Vector3(0, 90, 0);
        // Keep the actual kit leaf, including its diagonal repair. It rests
        // inside the left jamb. The independent loose side board still moves.
        var hinge = ReparentMainStreetGateLeaf(gate);
        hinge.Name = BabaiStreetLeaf;
        var latch = BypassMesh(gate, "Gate_LatchPlate_LOD0");
        foreach (var member in MeshPair(gate, latch)) member.Reparent(hinge, true);
        hinge.RotationDegrees = new(0, 105f, 0);
        var petrol = PainterlyMaterialLibrary.ForColor("365b61", "wood_painted_trim");
        var ivory = PainterlyMaterialLibrary.ForColor("e1d8bd", "wood_painted_trim");
        var iron = PainterlyMaterialLibrary.ForColor("474d48", "iron");
        var oak = PainterlyMaterialLibrary.ForColor("756049", "wood_fence_rail");
        var left = BypassMesh(gate, "Gate_PostLeft_LOD0");
        var right = BypassMesh(gate, "Gate_PostRight_LOD0");
        var header = BypassMesh(gate, "Gate_Header_Crooked_LOD0");
        var crown = Math.Max(GroundedYardPoint(left.GlobalPosition).Y, GroundedYardPoint(right.GlobalPosition).Y) + 2.26f;
        var raise = crown - (header.GlobalTransform * header.GetAabb()).Position.Y;
        foreach (var mesh in FindDescendants<MeshInstance3D>(gate))
        {
            var name = mesh.Name.ToString();
            if (!name.StartsWith("Gate_", StringComparison.Ordinal)) continue;
            var full = name.EndsWith("_LOD0", StringComparison.Ordinal);
            if (name.StartsWith("Gate_PostLeft_", StringComparison.Ordinal)
                || name.StartsWith("Gate_PostRight_", StringComparison.Ordinal))
            {
                var old = mesh.GlobalTransform * mesh.GetAabb();
                var foot = GroundedYardPoint(mesh.GlobalPosition).Y - .045f;
                var top = old.End.Y + raise;
                var pose = mesh.GlobalTransform;
                pose.Basis.Y *= (top - foot) / old.Size.Y;
                pose.Origin.Y += foot - (pose * mesh.GetAabb()).Position.Y;
                mesh.GlobalTransform = pose;
                mesh.MaterialOverride = petrol;
                if (full) AddBypassMeshCollision(body, mesh);
            }
            else if (name.Contains("PostCap", StringComparison.Ordinal) || name.Contains("Header", StringComparison.Ordinal))
            {
                mesh.GlobalPosition += Vector3.Up * raise;
                mesh.MaterialOverride = ivory;
                if (full) AddBypassMeshCollision(body, mesh);
            }
            else if (name.Contains("ThresholdStone", StringComparison.Ordinal))
            {
                // A gate sill is sunk flush in the path. Do not introduce a
                // second raised walking plane under the player's feet.
                var top = (mesh.GlobalTransform * mesh.GetAabb()).End.Y;
                mesh.GlobalPosition += Vector3.Up * (GroundedYardPoint(mesh.GlobalPosition).Y + .005f - top);
                mesh.MaterialOverride = PainterlyMaterialLibrary.ForColor("766f61", "stone");
            }
            else if (name.Contains("Hinge", StringComparison.Ordinal) || name.Contains("Handle", StringComparison.Ordinal)
                     || name.Contains("Latch", StringComparison.Ordinal))
                mesh.MaterialOverride = iron;
            else if (name.Contains("Brace", StringComparison.Ordinal))
                mesh.MaterialOverride = oak;
            else if (name.Contains("Picket", StringComparison.Ordinal))
                mesh.MaterialOverride = petrol;
        }
        // The open leaf's oriented footprint follows the real pivot. Keep a
        // single contact under its timber, outside the surveyed walk chain.
        var leaf = FindDescendants<MeshInstance3D>(hinge)
            .Where(m => m.Name.ToString().EndsWith("_LOD0", StringComparison.Ordinal))
            .Select(m => PublicBuildingShell.Bounds(hinge, m)).Aggregate((a, b) => a.Merge(b));
        AddBabaiFenceContact(body, "OpenStreetLeaf", hinge.ToGlobal(leaf.GetCenter()),
            hinge.GlobalBasis.Orthonormalized(), leaf.Size * hinge.GlobalBasis.Scale.Abs());
        return (right.GlobalTransform * right.GetAabb()).Position.Z;
    }

    private Node3D? _babaiYardSideGatePivot;
    private StaticBody3D? _babaiYardSideFenceCollision;
    private StaticBody3D? _babaiYardSideGateCollision;
    private bool? _babaiYardSideGateFound;
    private Tween? _babaiYardSideGateTween;
    // EX05.3: the drift over the yard's service gap and its physical barrier.
    private MeshInstance3D? _ex05PassageDrift;
    private StaticBody3D? _ex05PassageBarrier;

    private void BuildBabaiYardSideGateExploration()
    {
        var village = _zoneInstances["village_day"] as StyleBenchmarkZone
            ?? throw new InvalidOperationException(
                "Connected Act I layout is missing the village_day interaction zone.");
        var core = GetNodeOrNull<Node3D>("Act1CoreWorldGreybox")
            ?? throw new InvalidOperationException(
                "Act I core world is missing before the Babai side gate is built.");
        var exteriorLayer = core.GetNodeOrNull<AgentBAct1ExteriorLayer>("AgentBExteriorWorld")
            ?? throw new InvalidOperationException(
                "Act I exterior layer is missing before the Babai side gate is built.");

        // The visible panels and contacts need a single owner. The approach
        // to the porch stays open even with the loose board still closed.
        RetireAgentBBabaiSideFenceSpan(exteriorLayer);

        var presentation = new Node3D { Name = "BabaiYardSideGateExploration" };
        presentation.SetMeta("babaiRelocated", true);
        presentation.SetMeta("presentationOnly", true);
        presentation.SetMeta("visualOnly", true);
        presentation.SetMeta("presentationOwner", nameof(Act1ConnectedWorld));
        presentation.SetMeta("visualZone", "BabaiEbiYard");
        presentation.SetMeta("interactionOwner", "RuntimeBridge / existing InteractionTarget");
        presentation.SetMeta("runtimeStateOwner", "RuntimeBridge");
        presentation.SetMeta(
            "routePolicy",
            "side opening reconnects to the existing HouseExteriorApproach path; the porch approach remains open");
        presentation.SetMeta(
            "loopPolyline",
            string.Join('|', BabaiYardSideGateLoopPoints.Select(
                point => $"{point.X:0.00},{point.Z:0.00}")));
        core.AddChild(presentation);

        var lowerFenceStart = BabaiFenceStation(BabaiRelocation.DoorZ - BabaiRelocation.YardSideMax);
        var lowerFenceEnd = BabaiFenceStation(BabaiSideHingeZ - .04f);
        var upperFenceStart = BabaiFenceStation(BabaiSideHingeZ + 1.59f);
        // EX05.3: the lower run carries one more opening - a service gap into
        // the lower street, banked over with a drift. Nothing on the authored
        // route uses it, so clearing it is a genuine convenience and never a
        // chore on the critical path, while the snowed-up look still reads as
        // "the yard's own way through is closed for the winter".
        var gapNorth = BabaiFenceStation(BabaiServiceGapZ + .55f);
        var gapSouth = BabaiFenceStation(BabaiServiceGapZ - .55f);
        var gate = new Node3D
        {
            Name = "BabaiYardLooseSideGate",
            Position = presentation.ToLocal(GroundedYardPoint(BabaiFenceStation(BabaiSideHingeZ)))
        };
        gate.SetMeta("presentationOnly", true);
        gate.SetMeta("visualOnly", true);
        gate.SetMeta("physicalAction", "отвести расшатанный щит");
        presentation.AddChild(gate);

        var leafPivot = new Node3D { Name = "LooseBoardHinge" };
        leafPivot.SetMeta("presentationOnly", true);
        gate.AddChild(leafPivot);
        _babaiYardSideGatePivot = leafPivot;
        // The donor retains these exact eight wood members and their local
        // transforms. Its imported PBR replaces only their old box presentation.
        var packedWood = ResourceLoader.Load<PackedScene>(BabaiYardSideGateWoodPath)
            ?? throw new InvalidOperationException($"The Babai side-gate wood is missing: {BabaiYardSideGateWoodPath}.");
        var wood = packedWood.Instantiate<Node3D>()
            ?? throw new InvalidOperationException("The Babai side-gate wood has no 3D root.");
        try
        {
            var nodes = new Node[] { wood }.Concat(FindDescendants<Node>(wood)).ToArray();
            var meshes = nodes.OfType<MeshInstance3D>().ToArray();
            string[] expectedNames = ["LooseBoardPlank0", "LooseBoardPlank1", "LooseBoardPlank2",
                "LooseBoardPlank3", "LooseBoardPlank4", "LooseBoardBattenLow", "LooseBoardBattenHigh", "LooseBoardBrace"];
            if (!IsIdentityTransform(wood.Transform)
                || nodes.Any(node => node is CollisionObject3D or CollisionShape3D or CollisionPolygon3D)
                || meshes.Length != expectedNames.Length || meshes.Any(mesh => mesh.Mesh is null)
                || !meshes.Select(mesh => mesh.Name.ToString()).ToHashSet(StringComparer.Ordinal).SetEquals(expectedNames))
                throw new InvalidOperationException("The Babai side-gate wood must retain exactly its eight named visual members, identity root and no physics.");
            wood.Name = "BabaiSideGateWoodPbr";
            wood.SetMeta("presentationOnly", true);
            wood.SetMeta("assetSource", BabaiYardSideGateWoodPath);
            leafPivot.AddChild(wood);
            var bounds = meshes.Select(mesh => PublicBuildingShell.Bounds(leafPivot, mesh)).Aggregate((a, b) => a.Merge(b));
            if (!bounds.Position.IsFinite() || !bounds.Size.IsFinite()
                || bounds.Position.DistanceTo(new Vector3(-.0495f, .04f, .01f)) > .0002f
                || bounds.End.DistanceTo(new Vector3(.015f, 1.09f, 1.3702f)) > .0002f)
                throw new InvalidOperationException("The Babai side-gate wood differs from its measured donor bounds.");
        }
        catch
        {
            wood.Free();
            throw;
        }
        DiscoveryCylinder(
            gate,
            "LooseBoardHingePin",
            .034f,
            .034f,
            1.00f,
            new(-.07f, .53f, .02f),
            "49382d");
        // The loose leaf pivots around its existing donor origin. Bridge
        // the clearance between the stationary pin and the jamb behind it.
        foreach (var y in new[] { .27f, .83f })
            AddVisualBox(gate, "JambStrap", new(.025f, .068f, .20f),
                new(-.072f, y, -.062f), "4a4d4a", "metal");
        AddVisualBox(gate, "LatchKeeper", new(.045f, .064f, .41f),
            new(-.073f, .83f, 1.47f), "4a4d4a", "metal");
        AddVisualBox(
            leafPivot,
            "LooseBoardLatch",
            new(.16f, .12f, .08f),
            new(-.08f, .83f, 1.24f),
            "49382d",
            "metal");

        // The interaction volume is on the village/east side of the latch. It
        // remains reachable while the board is closed, and the ordinary
        // porch approach stays open independently of the discovery.
        var target = DiscoveryTarget(
            village,
            BabaiYardSideGateSlug,
            new(.60f, .92f, .62f),
            village.ToLocal(gate.GlobalPosition + new Vector3(.18f, .83f, 1.24f)),
            journal: false);
        target.SetMeta("babaiRelocated", true);
        target.SetMeta("targetRole", "yard-side gate latch, approached from the village-side yard");
        target.SetMeta("physicalAction", "отвести расшатанный щит");
        target.WorldFoleySample = "door_creak";
        target.SetMeta("targetWorldPosition", target.GlobalPosition);
        target.SetMeta("routeReconnect", "Act1AuthoredExteriorKitPresentation/BabaiYardAuthoredGate");

        // The new body is under the existing logical zone, like the FAP
        // exploration body. Its shapes are inert in both interiors and are
        // restored on every RuntimeStateChanged/load/new-session projection.
        _babaiYardSideFenceCollision = CreateYardCollisionBody(
            village,
            "BabaiYardSideFenceCollision");
        _babaiYardSideFenceCollision.SetMeta("babaiRelocated", true);
        var upperFenceEnd = BabaiFenceStation(FitBabaiStreetGate(core, _babaiYardSideFenceCollision));
        AddYardSideFenceSpan(presentation, _babaiYardSideFenceCollision, "LowerFence", lowerFenceStart, gapSouth);
        AddYardSideFenceSpan(presentation, _babaiYardSideFenceCollision, "LowerFenceGapNorth", gapNorth, lowerFenceEnd);
        AddYardSideFenceSpan(presentation, _babaiYardSideFenceCollision, "UpperFence", upperFenceStart, upperFenceEnd);

        // EX05.3/EX05.4: the drift banked over the service gap. It is the only
        // EX05 barrier with real physics, so clearing it changes a passage; the
        // visible pile is the barrier - same volume, grounded the same way - and
        // not a decoration beside an invisible wall.
        _ex05PassageDrift = AddVisualLandformSurface(
            presentation,
            "ToolSnowPileServiceGap",
            .72f, .46f, 1.38f,
            BabaiFenceStation(BabaiServiceGapZ),
            "eef2f6", "snow_ground", 0,
            conformToTerrain: true);
        // The bank profile tapers into the terrain on all four sides. Keep
        // the same volume, ray target and saved shovel result in warm weather.
        if (!VillageSeason.Winter)
            _ex05PassageDrift.MaterialOverride = PainterlyMaterialLibrary.ForColor("846649", "earth");
        _ex05PassageDrift.SetMeta("visualOnly", false);
        _ex05PassageDrift.SetMeta("terrainRole", "shovelable service-gap bank; visible surface owns its matching barrier");
        _ex05PassageBarrier = CreateYardCollisionBody(presentation, "Ex05PassageDriftBarrier");
        _ex05PassageBarrier.SetMeta("footstepSurface", VillageSeason.Winter ? "snow" : "earth");
        var driftContact = new CollisionShape3D
        {
            Name = "ServiceGapDriftBlock",
            Shape = _ex05PassageDrift.Mesh.CreateTrimeshShape(),
            Transform = _ex05PassageBarrier.GlobalTransform.AffineInverse() * _ex05PassageDrift.GlobalTransform
        };
        driftContact.SetMeta("authoredSourceMesh", _ex05PassageDrift.GetPath().ToString());
        _ex05PassageBarrier.AddChild(driftContact);
        SetYardCollisionEnabled(_ex05PassageBarrier, true);

        _babaiYardSideGateCollision = CreateYardCollisionBody(
            village,
            "BabaiYardSideGateCollision");
        _babaiYardSideGateCollision.SetMeta("babaiRelocated", true);
        // Match the eight-member donor's actual hinge datum. A second
        // terrain sample at mid-leaf could detach the contact on a slope.
        AddBabaiFenceContact(_babaiYardSideGateCollision, "LooseBoardCollision",
            gate.GlobalPosition + new Vector3(-.017f, .565f, .69f), Basis.Identity, new(.14f, 1.06f, 1.38f));
        SetYardCollisionEnabled(_babaiYardSideFenceCollision, false);
        SetYardCollisionEnabled(_babaiYardSideGateCollision, false);
    }

    private void UpdateBabaiYardSideGateExploration()
    {
        if (_runtimeBridge?.ActiveSceneId is null)
        {
            return;
        }

        var knowledge = _runtimeBridge.SelectRuntimeState().GetProperty("knowledge");
        var found = knowledge.TryGetProperty(
                DiscoveryPrefix + BabaiYardSideGateSlug,
                out var entry)
            && entry.GetProperty("status").GetString() is "confirmed" or "hypothesis";
        var exteriorActive = ActiveZoneId is "village_day" or "zirat_road" or "kara_urman_night";

        if (_babaiYardSideGatePivot is not null && _babaiYardSideGateFound != found)
        {
            _babaiYardSideGateTween?.Kill();
            var openRotation = found ? Mathf.Pi * .5f : 0f;
            if (_babaiYardSideGateFound == false && found && exteriorActive)
            {
                _babaiYardSideGateTween = CreateTween();
                _babaiYardSideGateTween.TweenProperty(
                    _babaiYardSideGatePivot,
                    "rotation:y",
                    openRotation,
                    .45f);
            }
            else
            {
                _babaiYardSideGatePivot.Rotation = new Vector3(0f, openRotation, 0f);
            }

            _babaiYardSideGateFound = found;
        }

        SetYardCollisionEnabled(_babaiYardSideFenceCollision, exteriorActive);
        SetYardCollisionEnabled(
            _babaiYardSideGateCollision,
            exteriorActive && !found);
    }

    private static void RetireAgentBBabaiSideFenceSpan(AgentBAct1ExteriorLayer layer)
    {
        var kit = layer.GetNodeOrNull<Node3D>("AgentB_VillageBuildingsKit")
            ?? throw new InvalidOperationException(
                "Agent B village kit is missing before the Babai side fence opening.");
        var architecture = layer.GetNodeOrNull<StaticBody3D>("AgentB_ArchitectureCollision")
            ?? throw new InvalidOperationException("Agent B architecture collision is missing before the Babai side fence opening.");
        // Retire each preview member and its matching contact together. The
        // photograph gate and the working loose board have independent owners.
        var removed = new HashSet<string>(StringComparer.Ordinal);
        var required = new HashSet<string>(StringComparer.Ordinal);
        const string reason = "Babai frontage rebuilt from the entrance and service openings in the final street frame";
        foreach (var mesh in kit.FindChildren("*Babai*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            var name = mesh.Name.ToString();
            var contact = "Col_" + name;
            if (name is "FenceBabaiW_S_RailHigh0" or "FenceBabaiW_S_RailLow0" or "FenceBabaiW_S_Brace0"
                || name.StartsWith("FenceBabaiW_S_Board0_", StringComparison.Ordinal))
                required.Add(contact);
            else if (!name.StartsWith("FenceBabaiW_S_Post", StringComparison.Ordinal)
                && !name.StartsWith("FenceBabaiW_N_", StringComparison.Ordinal)
                && !name.StartsWith("FenceBabaiN_", StringComparison.Ordinal)
                && !name.StartsWith("GateBabai_", StringComparison.Ordinal)) continue;
            removed.Add(contact);
            mesh.Visible = false;
            mesh.SetMeta("agentBPresentationSuppressed", true);
            mesh.SetMeta("suppressionReason", reason);
        }
        if (required.Count != 6)
            throw new InvalidOperationException("Babai's source panel needs two rails, one brace and three board accents.");
        foreach (var shape in architecture.FindChildren("Col_*Babai*", nameof(CollisionShape3D), true, false).OfType<CollisionShape3D>())
        {
            var name = shape.Name.ToString();
            if (!removed.Contains(name)) continue;
            required.Remove(name);
            shape.Disabled = true;
            shape.SetMeta("suppressionReason", reason);
        }
        if (required.Count != 0)
            throw new InvalidOperationException("Babai's original fence collision does not mirror its source panel.");
    }

    private static void AddYardSideFenceSpan(Node3D parent, StaticBody3D body,
        string name, Vector3 start, Vector3 end)
    {
        // Street-facing boards run along +Z. One set of stations seats
        // the pickets, the two rails and the matching collision together.
        const float inset = .075f;
        var length = end.Z - start.Z - 2f * inset;
        var bays = Math.Max(1, Mathf.CeilToInt(length / 2.2f));
        var panel = new Node3D { Name = name + "BoardedPanel", Position = GroundedYardPoint(start) };
        parent.AddChild(panel);
        var posts = new Vector3[bays + 1];
        for (var i = 0; i <= bays; i++)
        {
            var foot = GroundedYardPoint(start + Vector3.Back * (inset + length * i / bays));
            posts[i] = foot;
            var upright = foot + Vector3.Up * .55f;
            AddVisualBox(panel, name + "Post" + i, new(.14f, 1.22f, .14f),
                panel.ToLocal(upright), "74604b", "wood_fence_vertical");
            AddVisualBox(panel, name + "Cap" + i, new(.17f, .055f, .17f),
                panel.ToLocal(foot + Vector3.Up * 1.185f), "bdad90", "wood_fence_rail");
            AddBabaiFenceContact(body, name + "Post" + i, upright + Vector3.Up * .025f,
                Basis.Identity, new(.16f, 1.28f, .16f));
        }

        using var pickets = new SurfaceTool();
        pickets.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < bays; i++)
        {
            var a = posts[i];
            var b = posts[i + 1];
            var beam = BeamBasis(a, b);
            var centre = (a + b) * .5f;
            var bayLength = a.DistanceTo(b);
            var prefix = i == 0 ? name : name + i;
            foreach (var (suffix, height) in new[] { ("RailHigh", .83f), ("RailLow", .27f) })
            {
                var rail = AddVisualBox(panel, prefix + suffix, new(.065f, .098f, bayLength),
                    panel.ToLocal(centre + Vector3.Up * height), "806e59", "wood_fence_rail");
                rail.GlobalBasis = beam;
            }
            AddBabaiFenceContact(body, prefix + "RailHigh", centre + Vector3.Up * .54f,
                beam, new(.16f, 1.08f, bayLength));
            var clear = b.Z - a.Z - .14f;
            var count = Math.Max(1, Mathf.FloorToInt(clear / .155f));
            var pitch = clear / count;
            for (var k = 0; k < count; k++)
            {
                var z = a.Z + .07f + pitch * (k + .5f);
                var t = (z - a.Z) / (b.Z - a.Z);
                var x = start.X + .047f;
                var bottom = AgentBAct1HeightField.CollisionGround(x, z) + .075f;
                var top = Mathf.Lerp(a.Y, b.Y, t) + 1.06f - .065f * Mathf.Sin(Mathf.Pi * t);
                var pose = new Transform3D(Basis.Identity.Scaled(new(.034f, top - bottom, .106f)),
                    panel.ToLocal(new(x, (top + bottom) * .5f, z)));
                TimberHomeStyle.AppendMetricBox(pickets, pose);
            }
        }
        pickets.Index();
        var boards = new MeshInstance3D
        {
            Name = name + "Pickets", Mesh = pickets.Commit(),
            MaterialOverride = PainterlyMaterialLibrary.ForColor("8b7966", "wood_fence_vertical")
        };
        boards.SetMeta("visualOnly", true);
        panel.AddChild(boards);
    }

    private StaticBody3D CreateYardCollisionBody(
        Node3D parent,
        string name)
    {
        var body = new StaticBody3D { Name = name };
        body.SetMeta("collisionOwner", nameof(Act1ConnectedWorld));
        body.SetMeta("runtimeStateOwner", "RuntimeBridge");
        body.CollisionLayer = 1u;
        body.CollisionMask = 1u;
        parent.AddChild(body, forceReadableName: true);
        return body;
    }

    private static void AddBabaiFenceContact(StaticBody3D body, string name, Vector3 centre, Basis basis, Vector3 size)
    {
        body.AddChild(new CollisionShape3D
        {
            Name = name, Shape = new BoxShape3D { Size = size },
            Transform = body.GlobalTransform.AffineInverse() * new Transform3D(basis, centre)
        });
    }

    private static void SetYardCollisionEnabled(StaticBody3D? body, bool enabled)
    {
        if (body is null || !GodotObject.IsInstanceValid(body))
        {
            return;
        }

        body.CollisionLayer = enabled ? 1u : 0u;
        body.CollisionMask = enabled ? 1u : 0u;
        foreach (var shape in FindDescendants<CollisionShape3D>(body))
        {
            shape.Disabled = !enabled;
        }
    }

    private static Vector3 GroundedYardPoint(Vector3 point) =>
        new(point.X, AgentBAct1HeightField.CollisionGround(point.X, point.Z), point.Z);
}
