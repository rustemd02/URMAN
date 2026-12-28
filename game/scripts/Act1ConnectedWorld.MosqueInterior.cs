using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    internal const string MosqueVisitInteraction = "urman.chapter1:interaction/mosque-visit";
    private Node3D? _mosqueRoom;
    private readonly List<StaticBody3D> _facilityBodies = new();
    private readonly List<FacilityDoor> _facilityDoors = new();
    private readonly List<OmniLight3D> _facilityLights = new();
    private RuntimeBridge? _facilityBridge;
    private object? _facilitySession;
    private JsonElement _facilityProps;
    private bool _facilityBusy;
    private bool _facilityTickBuilt;
    // W4/P1: the per-tick projection below is a pure function of
    // FacilityExteriorActive (written only by SetActiveLogicalZone) plus the two
    // list lengths; the lists change only during the one-time world build.
    // ActiveZoneId is part of the key because the authored-kit collision pass
    // (Act1ConnectedWorld.AuthoredKitCollision.cs) also writes CollisionLayer on
    // every body tagged collisionOwner=act1-exterior-architecture, which
    // FacilitySolid stamps; that pass runs only on a zone change.
    // "not applied" starts false so the first tick after RefreshFacilityState
    // always writes the current state.
    private bool _facilityProjectionApplied;
    private bool _facilityProjectionExterior;
    private string _facilityProjectionZone = string.Empty;
    private int _facilityProjectionBodyCount = -1;
    private int _facilityProjectionLightCount = -1;

    private sealed class FacilityDoor
    {
        internal required string Key;
        internal required Node3D Hinge;
        internal required StaticBody3D Body;
        internal required InteractionTarget Target;
        internal required float Width;
        internal required float Height;
        internal required float RestYaw;
        internal required float OpenYaw;
        internal int GeometryVersion;
        internal Func<float, float>? LegacyAngleProjection;
        internal Func<bool>? Active;
        internal bool IsWindow;
        internal bool EnglishRoom => Key == "square/school/english";
        internal bool Open;
        internal bool Blocked;
    }

    private IEnumerable<Action> BuildMosqueInteriorJobs()
    {
        var complex = GetNode<Node3D>("Act1CoreWorldGreybox/VillageMosqueComplex");
        RotateMosqueComplexToQibla(complex);
        PlaceMosqueOnCentralParcel(complex, Vector3.Zero);
        _mosqueRoom = new Node3D { Name = "MosqueInterior" };
        complex.AddChild(_mosqueRoom);
        complex.SetMeta("visualOnly", false);
        complex.SetMeta("navigationOwner", nameof(Act1ConnectedWorld));
        complex.SetMeta("interactionOwner", "InteractionTarget / RuntimeBridge");
        complex.SetMeta("presentationRole", "two-storey timber mosque, accessible lantern and study");
        complex.SetMeta("safeInterior", true);
        _mosqueRoom.SetMeta("runtimeStateOwner", "RuntimeBridge/world.props");
        _mosqueRoom.SetMeta("culturalReview", "open: room arrangement and religious details require local review; no invented sacred text");
        yield return () => BuildMosqueEndWalls(_mosqueRoom);
        yield return () => BuildMosqueStairwell(_mosqueRoom);
        InteriorReflectionProbes.Add(_mosqueRoom, "MosqueHallReflectionProbe", new(-.7f, 1.87f, 0), new(11.85f, 3.74f, 9.15f), .7f);
        yield return BuildMosqueDecoratedCeiling;
        for (var side = -1; side <= 1; side += 2)
        {
            var z = side * 4.85f;
            FacilitySolid(_mosqueRoom, $"MosqueWindowWall{side}Below", new(12.4f, 1.51f, .55f), new(-.7f, .225f, z), "c9c1a9", "wood_painted_trim");
            FacilitySolid(_mosqueRoom, $"MosqueWindowWall{side}Above", new(12.4f, 1.35f, .55f), new(-.7f, 3.865f, z), "c9c1a9", "wood_painted_trim");
            float start = -6.9f;
            void Pier(float end)
            {
                var x = (start + end) / 2;
                FacilitySolid(_mosqueRoom, $"MosqueWindowPier{side}_{x:0.###}", new(end-start, 2.21f, .55f),
                    new(x, 2.085f, z), "c9c1a9", "wood_painted_trim");
            }
            foreach (var x in MosqueBays(side))
            {
                Pier(x-.70f);
                FacilityWindow(_mosqueRoom, $"MosqueWindow{side}_{x}", new(x, 2.085f, z), new(1.4f, 2.21f));
                if (side < 0 && x > -3) FacilityRadiator(_mosqueRoom, $"MosqueRadiator{side}_{x}", new(x, .52f, side * 4.39f), 0);
                start = x+.70f;
            }
            Pier(5.5f);
        }
        yield return BuildMosqueHallFinishes;
        yield return BuildMosqueEntranceFurniture;
        yield return BuildPlayerFootwearPlace;
        yield return BuildMosqueWashCorner;
        var prayerCarpetTop = 0f;
        yield return () =>
        {
            var prayerCarpet = BuildMosquePrayerAndLibrary();
            prayerCarpetTop = prayerCarpet.Position.Y + prayerCarpet.Mesh.GetAabb().End.Y;
        };
        yield return BuildMosqueSanctuaryQuran;
        yield return () => BuildMosqueImamOffice(complex);
        FacilityLamp(_mosqueRoom, "MosqueHallLamp", new(-3.35f, 2.63f, -.35f), "ffe0ad", 1.15f, 5.8f);
        FacilityLamp(_mosqueRoom, "MosqueHallSecondLamp", new(.35f, 2.63f, -.35f), "ffe0ad", 1.15f, 5.8f);
        FacilityLamp(_mosqueRoom, "MosqueVestibuleLamp", new(-5.63f, 3.24f, -1.80f), "ffe0b7", .42f, 3.2f);

        // The door opens from Tukay directly into the hall. Project either
        // historical swing sign into the same positive inward opening once.
        var entrance = FacilityManualDoor(_mosqueRoom, "MosqueEntrance", "mosque/entrance", new(-6.90f, 0, -2.52f), 1.44f, 2.20f, 0, 90);
        entrance.GeometryVersion = 2;
        entrance.LegacyAngleProjection = angle => Mathf.Abs(angle);
        entrance.Hinge.SetMeta("geometryRepair", "west street entrance; positive 90 degree inward sweep; old angle magnitude retained");
        entrance.Hinge.SetMeta("addressAccessPoint", true);
        yield return () => DressMosqueEntrance(entrance);
        // A MoveNext that builds the address and dresses the actor as it
        // leaves this iterator used to charge both to the first exterior job.
        yield return () => ProfileWorldBuildStep("mosque-address", () => MountMosqueAddress(complex, _mosqueRoom));
        yield return () => ProfileWorldBuildStep("mosque-resident", () => PlaceMosqueResident(_mosqueRoom, prayerCarpetTop));
    }

    private void MountMosqueAddress(Node3D complex, Node3D room)
    {
        var mosqueApproach = ExtendCentralMosqueApproach(BuildMosqueGardenEntrance(complex));
        var mosqueAccess = mosqueApproach[^1];
        // Keep the chosen clear wall explicit after the qibla yaw; the shared
        // mount solver checks its full plate contour, fasteners and sightline.
        var mosqueSign=Vector3.Zero;var mosqueSignOutward=Vector3.Zero;var mountOwner="";var mountFailure="No exterior entrance door";
        var mounted=false;
        // The original shell door is hidden when the accessible vestibule replaces it.
        // Mount from the visible FacilityManualDoor leaf so the plate follows the real entrance.
        // Its facing is known from the explicitly selected west wall. The generic door-to-building-
        // center heuristic points inward here because the entrance sits west of the complex origin.
        var doorFound=TryAddressDoor(complex,"MosqueEntranceLeaf",out var mosqueDoor,out _);
        complex.SetMeta(AddressFacadeMount.ReadingFloorMeta,room.Position);
        var mosqueExteriorOutward=complex.GlobalBasis*Vector3.Left;
        mosqueExteriorOutward.Y=0;
        mosqueExteriorOutward=mosqueExteriorOutward.Normalized();
        if(doorFound)
            mounted=AddressFacadeMount.TryFind(complex,mosqueDoor,mosqueExteriorOutward,this,out mosqueSign,out mosqueSignOutward,
                out mountOwner,out mountFailure,"MosqueOfficeConnectionNorth");
        var resolvedPoint=mosqueSign;
        var resolvedOutward=mosqueSignOutward;
        if(mounted&&!IsMosqueAddressMountOnExteriorFace(complex,mosqueSign,mosqueSignOutward,out mountFailure))
        {
            mounted=false;
            // Do not register an inward fallback that deferred qibla alignment
            // would rotate through the wall without moving.
            mosqueSign=Vector3.Zero;
            mosqueSignOutward=Vector3.Zero;
        }
        GD.Print($"mosque-address-mount available={mounted} doorFound={doorFound} door={mosqueDoor} preferredOutward={mosqueExteriorOutward} point={resolvedPoint} readingFloorY={room.GlobalPosition.Y} readingHeight={resolvedPoint.Y-room.GlobalPosition.Y} outward={resolvedOutward} owner={mountOwner} failure={mountFailure}");
        complex.SetMeta("addressSignMountAvailable",mounted);
        if(mounted)
        {
            complex.SetMeta("addressSignMountOwner",mountOwner);
            complex.SetMeta("addressSignDoor",mosqueDoor);
            complex.SetMeta("addressSignPreferredOutward",mosqueExteriorOutward);
        }
        else
        {
            complex.SetMeta("addressSignMountFailure",mountFailure);
            _addressImportIssues.Add(new("SIGN_MOUNT_NOT_FOUND","ADR-MOSQUE",complex.GetPath()+": "+mountFailure));
        }
        RegisterAddressedBuilding(new AddressBuildingRegistration(complex, "act1/mosque", "BLD-MOSQUE", "PAR-MOSQUE", "ADR-MOSQUE",
            "tukay", "23А", "URM-Q01-P0023", mosqueAccess, mosqueSign, mosqueExteriorOutward, ApproachPath: mosqueApproach,
            SignOutward: mosqueSignOutward,SignSurfaceName:"MosqueOfficeConnectionNorth"));
    }

    private void PlaceMosqueResident(Node3D room, float prayerCarpetTop)
    {
        // Move the existing actor and his existing interaction together; no duplicate imam.
        var timur = GetNode<Node3D>("Act1CoreWorldGreybox/Act1People/Npc_timur_hazrat");
        timur.Reparent(room, false);
        timur.Position = new(-.55f, prayerCarpetTop, -1.67f);
        // Authored character faces +Z; its prayer pose follows the same true bearing as the mihrab.
        timur.Rotation = timur.Rotation with { Y = Mathf.Atan2(MosqueLocalQibla.X, MosqueLocalQibla.Z) };
        timur.SetMeta("qiblaBearingDegrees", MosqueQiblaBearingDegrees);
        ConfigureMosqueTimurFootwear(timur);
        GeneratedCharacterKitDressing.GroundSolesOnAnchor(timur);
        var conversation = FindDescendants<InteractionTarget>(_zoneInstances["village_day"])
            .Single(target => target.InteractionId == "urman.chapter1:interaction/route-to-mosque");
        conversation.GlobalPosition = timur.GlobalPosition + Vector3.Up * .9f;
        conversation.SetMeta("facility", "mosque");
        FacilityTarget("MosqueVisit", MosqueVisitInteraction, "Осмотреть прихожую мечети", room,
            room.GetNode<Node3D>("MosqueShoeBench").Position + Vector3.Up * .68f, new(.50f, .34f, 1.7f));
        EnsureFacilityTick();
    }

    private static bool IsMosqueAddressMountOnExteriorFace(Node3D complex,Vector3 point,Vector3 outward,out string failure)
    {
        failure="";
        var expectedOutward=complex.GlobalBasis*Vector3.Left;
        expectedOutward.Y=0;
        if(expectedOutward.LengthSquared()<.00000001f)
        {
            failure="Mosque complex has no horizontal west-wall normal";
            return false;
        }
        expectedOutward=expectedOutward.Normalized();

        var wall=complex.GetNodeOrNull<MeshInstance3D>("MosqueInterior/MosqueOfficeConnectionNorth");
        if(wall?.Mesh is not { } mesh)
        {
            failure="Selected exterior wall has no visible mesh";
            return false;
        }
        var wallOutward=wall.GlobalBasis*Vector3.Left;
        wallOutward.Y=0;
        if(wallOutward.LengthSquared()<.00000001f)
        {
            failure="Selected exterior wall has no horizontal outward axis";
            return false;
        }
        wallOutward=wallOutward.Normalized();
        var wallFacingDot=wallOutward.Dot(expectedOutward);
        var candidateOutward=outward;
        candidateOutward.Y=0;
        if(candidateOutward.LengthSquared()<.00000001f)
        {
            failure="Shared solver returned no horizontal outward normal";
            return false;
        }
        candidateOutward=candidateOutward.Normalized();
        var facingDot=candidateOutward.Dot(expectedOutward);
        if(wallFacingDot<.999f||facingDot<.999f)
        {
            failure=$"Mosque west-wall normal mismatch: wallDot={wallFacingDot:0.000}, candidateDot={facingDot:0.000}";
            return false;
        }

        var bounds=mesh.GetAabb();
        var outerFace=wall.GlobalTransform*new Vector3(bounds.Position.X,
            bounds.Position.Y+bounds.Size.Y*.5f,bounds.Position.Z+bounds.Size.Z*.5f);
        var signedExteriorDistance=(point-outerFace).Dot(expectedOutward);
        if(signedExteriorDistance<=.005f)
        {
            failure=$"Shared solver returned a non-exterior wall candidate: distance={signedExteriorDistance:0.000} m";
            return false;
        }
        return true;
    }

    private void FinalizeFacilityContacts()
    {
        // The winter relief pass clips imported apron sheets too. During thaw
        // that pass is skipped, but grass-covered sheets still need the opening.
        if (!VillageSeason.Winter) ExcludeMosqueInteriorSnow();
        RegisterMosqueLowerFloor();
        RefreshFacilityState();
    }

    internal bool IsInsideMosque(Vector3 point) => FacilityExteriorActive && InMosqueRoom(point);

    private bool InMosqueRoom(Vector3 point) =>
        _mosqueRoom is not null && MosqueSanctuary.ContainsLocal(_mosqueRoom.ToLocal(point));

    public string FacilityInteriorAt(Vector3 point)
    {
        if (!FacilityExteriorActive) return string.Empty;
        if (InMosqueRoom(point)) return "mosque";
        if (_bathhouse is not null)
        {
            var p = _bathhouse.ToLocal(point);
            if (Math.Abs(p.X) < 1.89f && Math.Abs(p.Z) < 2.39f && p.Y > -.25f && p.Y < 2.55f)
                return "bathhouse";
        }
        if (InPolicePost(point)) return "police";
        return PublicInteriorAt(point);
    }

    internal bool CanUseFacilityInteraction(string id)
    {
        if (!CanUsePublicBuildingInteraction(id)) return false;
        if (id is not (MosqueVisitInteraction or BathhouseObservationInteraction)) return true;
        if (GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player) return false;
        if (id == MosqueVisitInteraction) return FacilityInteriorAt(player.GlobalPosition) == "mosque";
        var props = _runtimeBridge?.SelectWorldProps() ?? default;
        return FacilityInteriorAt(player.GlobalPosition) == "bathhouse"
            && _bathhouse!.ToLocal(player.GlobalPosition).Z < .30f
            && YardMechanism.Flag(props, "bathhouse/steam", "condensed");
    }

    private bool FacilityExteriorActive => ActiveZoneId is "village_day" or "zirat_road" or "kara_urman_night";

    private void EnsureFacilityTick()
    {
        if (_facilityTickBuilt) return;
        _facilityTickBuilt = true;
        AddChild(new Act1FacilityPresentation
        {
            Name = "FacilityPresentation", Tick = TickFacilities,
            Detached = () =>
            {
                if (_facilityBridge is not null && IsInstanceValid(_facilityBridge))
                    _facilityBridge.RuntimeStateChanged -= RefreshFacilityState;
                _facilityBridge = null;
            }
        });
    }

    internal void ProjectLoadedFacilities()
    {
        // The save owner calls this while ordinary actions remain closed. Only
        // project the existing snapshot; do not register or dispatch an effect.
        if (_facilityBridge is null && _runtimeBridge?.ProjectionSessionIdentity is not null)
        {
            _facilityBridge = _runtimeBridge;
            _facilityBridge.RuntimeStateChanged += RefreshFacilityState;
        }
        RefreshFacilityState();
        TickFacilities(0);
    }

    private void RefreshFacilityState()
    {
        if (_facilityBridge?.ProjectionSessionIdentity is not { } session) return;
        var reset = !ReferenceEquals(_facilitySession, session);
        _facilitySession = session;
        _facilityProps = _facilityBridge.SelectWorldProps();
        foreach (var door in _facilityDoors)
        {
            door.Open = YardMechanism.Flag(_facilityProps, door.Key, "open");
            if (reset)
            {
                var legacy = door.LegacyAngleProjection is not null
                    && FacilityNumber(_facilityProps, door.Key, "geometryVersion") < door.GeometryVersion;
                var fallback = legacy ? door.LegacyAngleProjection!(door.RestYaw) : door.RestYaw;
                var angle = (float)FacilityNumber(_facilityProps, door.Key, "angle", fallback);
                if (legacy) angle = door.LegacyAngleProjection!(angle);
                door.Hinge.Rotation = new(0, Mathf.Clamp(angle, Math.Min(door.RestYaw, door.OpenYaw), Math.Max(door.RestYaw, door.OpenYaw)), 0);
                door.Blocked = false;
            }
        }
        ApplyBathhouseState();
        ApplyPlayerFootwearState();
        RefreshBabaiLightSwitches();
    }

    internal bool TryGetSchoolEntranceObjectivePoint(Node3D school, float closedStandoffZ,
        float openPassageZ, out Vector3 worldPoint, out bool passageOpen)
    {
        passageOpen = false;
        FacilityDoor? left = null;
        FacilityDoor? right = null;
        foreach (var door in _facilityDoors)
        {
            if (door.Key == "square/school/entrance-l") left = door;
            else if (door.Key == "square/school/entrance-r") right = door;
            if (left is not null && right is not null) break;
        }
        if (left is null || right is null)
        {
            worldPoint = default;
            return false;
        }

        // Use the projected door state; keep the cue outside until its real swing settles.
        var leftOpen = left.Open && Mathf.IsEqualApprox(left.Hinge.Rotation.Y, left.OpenYaw);
        var rightOpen = right.Open && Mathf.IsEqualApprox(right.Hinge.Rotation.Y, right.OpenYaw);
        passageOpen = leftOpen || rightOpen;
        var leftX = school.ToLocal(left.Hinge.GlobalPosition).X;
        var rightX = school.ToLocal(right.Hinge.GlobalPosition).X;
        var openingCentreX = (leftX + rightX) * .5f;
        var gapCentreX = leftOpen && rightOpen ? openingCentreX
            : leftOpen ? (openingCentreX + leftX) * .5f
            : rightOpen ? (openingCentreX + rightX) * .5f
            : openingCentreX;
        var z = passageOpen ? openPassageZ : closedStandoffZ;
        worldPoint = school.ToGlobal(new Vector3(gapCentreX, .05f, z));
        return true;
    }

    private void TickFacilities(double delta)
    {
        if (_facilityBridge is null && _runtimeBridge?.SessionIdentity is not null)
        {
            _facilityBridge = _runtimeBridge;
            _facilityBridge.RuntimeStateChanged += RefreshFacilityState;
            RefreshFacilityState();
        }
        if (_facilityBridge is null) return;
        var exterior = FacilityExteriorActive;
        // W4/P1: 110-250 StaticBody3D and 13 OmniLight3D are re-stamped with the
        // same two constants on every physics tick. FacilityExteriorActive is
        // derived from ActiveZoneId, which only SetActiveLogicalZone writes, and
        // the only other writer of these bodies' CollisionLayer (the
        // authored-kit collision pass) runs on that same zone change and writes
        // the same value, so the loop cannot produce a different result while
        // this key is unchanged.
        if (!_facilityProjectionApplied || _facilityProjectionExterior != exterior
            || !string.Equals(_facilityProjectionZone, ActiveZoneId, StringComparison.Ordinal)
            || _facilityProjectionBodyCount != _facilityBodies.Count
            || _facilityProjectionLightCount != _facilityLights.Count)
        {
            foreach (var body in _facilityBodies) body.CollisionLayer = exterior ? 2u : 0u;
            foreach (var light in _facilityLights)
            {
                light.Visible = exterior;
                if (light.DistanceFadeEnabled) continue;
                // Keep the full pool across the room and through the doorway.
                // Fade shadows with the light so a distant lamp cannot start
                // shining through walls when its shadow map disappears.
                var begin = Mathf.Max(14f, light.OmniRange * 3f);
                light.DistanceFadeBegin = begin;
                light.DistanceFadeShadow = begin;
                light.DistanceFadeLength = 9f;
                light.DistanceFadeEnabled = true;
            }
            var warmth = VillageSeason.IsNight(ActiveZoneId == "kara_urman_night") ? .96f : .07f;
            foreach (var pane in _mosqueExteriorGlass) pane.SetShaderParameter("warmth", warmth);
            ProjectBabaiWindowContacts();
            _facilityProjectionApplied = true;
            _facilityProjectionExterior = exterior;
            _facilityProjectionZone = ActiveZoneId;
            _facilityProjectionBodyCount = _facilityBodies.Count;
            _facilityProjectionLightCount = _facilityLights.Count;
        }
        var paused = _facilityBridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None;
        foreach (var door in _facilityDoors)
        {
            var active = FacilityDoorActive(door);
            var next = Mathf.MoveToward(door.Hinge.Rotation.Y, door.Open ? door.OpenYaw : door.RestYaw, (float)delta * 2.8f);
            if ((!door.IsWindow || active) && !paused && !Mathf.IsEqualApprox(next, door.Hinge.Rotation.Y))
            {
                door.Blocked = !FacilityDoorSweepClear(door, door.Hinge.Rotation.Y, next);
                if (!door.Blocked) door.Hinge.Rotation = new(0, next, 0);
            }
            // W4/P1: the pose only changes while the hinge turns; while it stands
            // still the recomputed product is identical, so the physics-server
            // transform push is skipped. Target.Prompt and Target.CollisionLayer
            // stay per-tick writes: ApplyInteractionRouting owns that same layer.
            var pose = door.Hinge.GlobalTransform * new Transform3D(Basis.Identity, new(0, door.Height * .5f, door.Width * .5f));
            if (door.Target.GlobalTransform != pose) door.Target.GlobalTransform = pose;
            door.Target.Prompt = door.EnglishRoom
                ? door.Blocked ? "Stand clear of the door" : door.Open ? "Close the door" : "Open the door"
                : door.IsWindow
                ? door.Blocked ? "Створка упёрлась — освободить место" : door.Open ? "Закрыть окно" : "Открыть окно"
                : door.Blocked ? "Дверь упёрлась — отступить или убрать вещь" : door.Open ? "Закрыть дверь" : "Открыть дверь";
            door.Target.CollisionLayer = active ? 4u : 0u;
        }
        TickBathhouse(paused);
        TickPlayerFootwear();
    }

    private bool FacilityDoorActive(FacilityDoor door) => door.Active?.Invoke() ?? FacilityExteriorActive;

    private async Task<bool> CommitFacilityProps(JsonArray changes, string message, Vector3 source, string sound = "",
        Func<bool>? available = null)
    {
        if (_facilityBusy || !(available?.Invoke() ?? FacilityExteriorActive) || _runtimeBridge?.SessionIdentity is not { } session) return false;
        _facilityBusy = true;
        try
        {
            var ok = await _runtimeBridge.DispatchWorldPropsAsync(changes);
            if (!ok || !ReferenceEquals(session, _runtimeBridge.SessionIdentity) || !IsInsideTree()) return false;
            RefreshFacilityState();
            if (!string.IsNullOrEmpty(sound)) UiFoley.PlayWorld(this, source, sound);
            if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player) player.NotifyTraversal(message);
            // This is the existing session-selected store, including guarded debug saves.
            await _runtimeBridge.SaveSlotAsync(RuntimeBridge.CheckpointSlot);
            return ReferenceEquals(session, _runtimeBridge.SessionIdentity);
        }
        finally { _facilityBusy = false; }
    }

    private FacilityDoor FacilityManualDoor(Node3D parent, string name, string key, Vector3 hingeAt,
        float width, float height, float restDegrees, float swingDegrees)
    {
        var hinge = new Node3D { Name = name + "Hinge", Position = hingeAt, RotationDegrees = new(0, restDegrees, 0) };
        parent.AddChild(hinge);
        // The rendered leaf and contact share a real 12 mm floor clearance.
        var body = FacilitySolid(hinge, name + "Leaf", new(.065f, height - .012f, width), new(0, (height + .012f) * .5f, width * .5f), "806044", "wood_furniture");
        body.MaterialOverride = PainterlyMaterialLibrary.ForLocalWoodPiece("806044", body.Position, "wood_furniture");
        body.SetMeta("worldPropId", key);
        for (var i = 1; i < 5; i++)
        {
            var joint = AddVisualBox(hinge, name + "PlankJoint" + i, new(.069f, height - .04f, .008f), new(0, height * .5f, width * i / 5f), "62472f", "wood");
            joint.MaterialOverride = PainterlyMaterialLibrary.ForLocalWoodPiece("62472f", joint.Position, "wood");
        }
        foreach (var y in new[] { .25f, height - .25f })
        {
            FacilityRod(hinge, name + "HingePin" + y, new(0, y - .09f, .015f), new(0, y + .09f, .015f), .025f, "454a45");
            AddVisualBox(hinge, name + "HingeStrap" + y, new(.02f, .075f, .30f), new(-.045f, y, .16f), "454a45", "metal");
        }
        // Both grips keep their existing outer envelope. Their small fittings
        // occupy the former air gap to the leaf, with each rosette embedded
        // 1 mm into the wood. Batch the visual hardware into one mesh/surface.
        using (var fittings = new SurfaceTool())
        using (var rosette = new CylinderMesh { TopRadius = .020f, BottomRadius = .020f, Height = .0085f, RadialSegments = 12, Rings = 1 })
        using (var foot = new CylinderMesh { TopRadius = .0095f, BottomRadius = .0095f, Height = .061f, RadialSegments = 12, Rings = 1 })
        using (var screw = new CylinderMesh { TopRadius = .0025f, BottomRadius = .0025f, Height = .0025f, RadialSegments = 8, Rings = 1 })
        {
            fittings.Begin(Mesh.PrimitiveType.Triangles);
            var alongX = new Basis(Vector3.Forward, Mathf.Pi * .5f);
            foreach (var x in new[] { -.10f, .10f })
            {
                FacilityRod(hinge, name + "Handle" + x, new(x, .91f, width - .16f), new(x, 1.07f, width - .16f), .023f, "554f3e");
                var side = Math.Sign(x);
                foreach (var y in new[] { .935f, 1.045f })
                {
                    fittings.AppendFrom(rosette, 0, new(alongX, new(side * .03575f, y, width - .16f)));
                    fittings.AppendFrom(foot, 0, new(alongX, new(side * .0695f, y, width - .16f)));
                    foreach (var offset in new[] { -.013f, .013f })
                        fittings.AppendFrom(screw, 0, new(alongX, new(side * .04125f, y + offset, width - .16f)));
                }
            }
            fittings.Index();
            hinge.AddChild(new MeshInstance3D { Name = name + "HandleFittings", Mesh = fittings.Commit(),
                MaterialOverride = PainterlyMaterialLibrary.ForColor("554f3e", "metal") });
        }
        var target = FacilityTarget(name + "Use", "urman.chapter1:local/" + key, "Открыть дверь", hinge,
            new(0, height * .5f, width * .5f), new(.115f, height, width + .035f));
        var door = new FacilityDoor { Key = key, Hinge = hinge, Body = hinge.GetNode<StaticBody3D>(name + "LeafBody"), Target = target, Width = width, Height = height,
            RestYaw = Mathf.DegToRad(restDegrees), OpenYaw = Mathf.DegToRad(restDegrees + swingDegrees) };
        // Presence owns ray routing; the action itself rejects in-flight input.
        // A save commits while busy, so routing must not strand this target.
        target.PresentationRepeatAvailable = () => FacilityExteriorActive;
        target.PresentationRepeat = () => _ = ToggleFacilityDoor(door);
        _facilityDoors.Add(door);
        return door;
    }

    private async Task ToggleFacilityDoor(FacilityDoor door)
    {
        var player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        door.Target.SetMeta("lastDoorActionNumber", door.Target.GetMeta("lastDoorActionNumber", 0).AsInt32() + 1);
        door.Target.SetMeta("lastDoorActionResult", _facilityBusy ? "busy" : _runtimeBridge is null ? "no-runtime" : player is null ? "no-player" : "received");
        door.Target.SetMeta("lastDoorAction", JsonSerializer.Serialize(new {
            phase = "received", key = door.Key, busy = _facilityBusy,
            sessionReady = _runtimeBridge?.SessionIdentity is not null,
            feet = player?.GlobalPosition.ToString(), focus = DisplayServer.WindowIsFocused(),
            forward = Input.GetActionStrength("move_forward"), backward = Input.GetActionStrength("move_backward"),
            left = Input.GetActionStrength("move_left"), right = Input.GetActionStrength("move_right") }));
        if (_facilityBusy || _runtimeBridge is null || player is null || !FacilityDoorActive(door)) return;
        var destination = door.Open ? door.RestYaw : door.OpenYaw;
        if (!FacilityDoorSweepClear(door, door.Hinge.Rotation.Y, destination, recordProbe: true))
        {
            door.Target.SetMeta("lastDoorActionResult", "blocked-by-full-shape-sweep");
            player.NotifyTraversal(door.EnglishRoom ? "Please step back from the door." : door.IsWindow
                ? "Створке мешает человек или вещь. Освободите место перед окном."
                : "Створке мешает человек или вещь. Нужно освободить место перед дверью.");
            return;
        }
        var message = door.EnglishRoom ? door.Open ? "Door closed." : "Door open."
            : door.IsWindow ? door.Open ? "Окно закрыто." : "Окно открыто."
            : door.Open ? "Дверь закрыта." : "Дверь открыта.";
        var committed = await CommitFacilityProps(new JsonArray { FacilityDoorSnapshot(door, !door.Open) },
            message, door.Hinge.GlobalPosition + Vector3.Up, "door_creak", () => FacilityDoorActive(door));
        if (IsInsideTree()) door.Target.SetMeta("lastDoorActionResult", committed ? "committed" : "commit-rejected");
    }

    private bool FacilityDoorSweepClear(FacilityDoor door, float from, float to, bool recordProbe = false)
    {
        // Tip travel between samples is below half the leaf thickness. The
        // complete shape is checked again every physics tick, including the
        // player entering its path after the initial button press.
        var count = Math.Max(1, Mathf.CeilToInt(Math.Abs(to - from) * door.Width / .018f));
        var size = new Vector3(.065f, door.Height - .012f, door.Width);
        using var shape = new BoxShape3D { Size = size };
        var doorExclude = new global::Godot.Collections.Array<Rid> { door.Body.GetRid() };
        using var doorExcludeOwner = (global::Godot.Collections.Array)doorExclude;
        using var query = new PhysicsShapeQueryParameters3D { Shape = shape, CollisionMask = 3,
            Exclude = doorExclude, Margin = .002f };
        var owner = door.Hinge.GetParent<Node3D>();
        var space = door.Hinge.GetWorld3D().DirectSpaceState;
        var held = (GetTree().GetFirstNodeInGroup("carry_coordinator") as CarryCoordinator)?.HeldItem;
        for (var i = 1; i <= count; i++)
        {
            var yaw = Mathf.Lerp(from, to, (float)i / count);
            var hinge = owner.GlobalTransform * new Transform3D(new Basis(Vector3.Up, yaw), door.Hinge.Position);
            query.Transform = hinge * new Transform3D(Basis.Identity, new(0, (door.Height + .012f) * .5f, door.Width * .5f));
            var hits = space.IntersectShape(query, 1);
            using var hitsOwner = (global::Godot.Collections.Array)hits;
            if (hits.Count != 0)
            {
                if (recordProbe)
                {
                    var hit = hits[0];
                    var collider = hit["collider"].AsGodotObject() as Node;
                    var shapeIndex = hit["shape"].AsInt32();
                    var contact = collider is CollisionObject3D physical
                        ? physical.ShapeOwnerGetOwner(physical.ShapeFindOwner(shapeIndex)) as Node : null;
                    var source = contact?.HasMeta("authoredSourceMesh") == true ? contact
                        : collider?.HasMeta("authoredSourceMesh") == true ? collider : null;
                    door.Target.SetMeta("doorSweepProbe", JsonSerializer.Serialize(new {
                        clear = false, sample = i, samples = count, yaw, size = size.ToString(),
                        pose = query.Transform.ToString(), collider = collider?.GetPath().ToString(), shapeIndex,
                        shapePath = contact?.GetPath().ToString(),
                        authoredSourceMesh = source?.GetMeta("authoredSourceMesh").AsString() }));
                }
                return false;
            }
            // Held things intentionally have no physics layer; their same full
            // collision box must still stop the leaf.
            if (held is not null && FacilityVolumesOverlap(query.Transform, size,
                held.GlobalTransform * new Transform3D(Basis.Identity, Vector3.Up * held.Size.Y * .5f), held.Size))
            {
                if (recordProbe) door.Target.SetMeta("doorSweepProbe", JsonSerializer.Serialize(new {
                    clear = false, sample = i, samples = count, yaw, size = size.ToString(),
                    pose = query.Transform.ToString(), heldItem = held.ItemId, heldPose = held.GlobalTransform.ToString() }));
                return false;
            }
        }
        if (recordProbe) door.Target.SetMeta("doorSweepProbe", JsonSerializer.Serialize(new { clear = true, samples = count, from, to }));
        return true;
    }

    private static bool FacilityVolumesOverlap(Transform3D a, Vector3 aSize, Transform3D b, Vector3 bSize)
    {
        var aAxis = new[] { a.Basis.X, a.Basis.Y, a.Basis.Z };
        var bAxis = new[] { b.Basis.X, b.Basis.Y, b.Basis.Z };
        var axes = aAxis.Concat(bAxis).Concat(aAxis.SelectMany(left => bAxis.Select(left.Cross)));
        var center = b.Origin - a.Origin;
        foreach (var axis in axes)
        {
            if (axis.LengthSquared() < .000001f) continue;
            var aRadius = .5f * (Math.Abs(axis.Dot(aAxis[0])) * aSize.X + Math.Abs(axis.Dot(aAxis[1])) * aSize.Y + Math.Abs(axis.Dot(aAxis[2])) * aSize.Z);
            var bRadius = .5f * (Math.Abs(axis.Dot(bAxis[0])) * bSize.X + Math.Abs(axis.Dot(bAxis[1])) * bSize.Y + Math.Abs(axis.Dot(bAxis[2])) * bSize.Z);
            if (Math.Abs(axis.Dot(center)) > aRadius + bRadius + .002f * axis.Length()) return false;
        }
        return true;
    }

    internal async Task<bool> FlushFacilitiesForSaveAsync()
    {
        if (_runtimeBridge?.SessionIdentity is not { } session) return false;
        // RuntimeStateChanged is deferred. Compare with the live snapshot,
        // since a switch or door may have committed earlier in this frame.
        var hasProps = _runtimeBridge.SelectRuntimeState().TryGetProperty("world.props", out var props)
            && props.ValueKind == JsonValueKind.Object;
        JsonArray? changes = null;
        foreach (var door in _facilityDoors)
        {
            // Match the exact float used by RefreshFacilityState, including
            // partially open leaves. Missing fields and old swing conventions
            // still need the complete current snapshot, even for a shut door.
            if (hasProps && props.TryGetProperty(door.Key, out var saved) && saved.ValueKind == JsonValueKind.Object
                && saved.TryGetProperty("open", out var open) && open.ValueKind == (door.Open ? JsonValueKind.True : JsonValueKind.False)
                && saved.TryGetProperty("angle", out var angle) && angle.ValueKind == JsonValueKind.Number
                && angle.TryGetDouble(out var yaw) && double.IsFinite(yaw) && (float)yaw == door.Hinge.Rotation.Y
                && (door.GeometryVersion <= 0 || saved.TryGetProperty("geometryVersion", out var version)
                    && version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out var value) && value == door.GeometryVersion))
                continue;
            (changes ??= new JsonArray()).Add(FacilityDoorSnapshot(door, door.Open));
        }
        if (changes is not null && !await _runtimeBridge.DispatchWorldPropsAsync(changes)) return false;
        return ReferenceEquals(session, _runtimeBridge?.SessionIdentity);
    }

    private static JsonObject FacilityDoorSnapshot(FacilityDoor door, bool open)
    {
        var state = new JsonObject { ["propId"] = door.Key, ["open"] = open, ["angle"] = door.Hinge.Rotation.Y };
        // Publish the new pose and its convention together through the existing
        // world.props transaction. Projection never rewrites an old snapshot.
        if (door.GeometryVersion > 0) state["geometryVersion"] = door.GeometryVersion;
        return state;
    }

    private InteractionTarget FacilityTarget(string name, string id, string prompt, Node3D anchor, Vector3 at, Vector3 size)
    {
        var target = new InteractionTarget { Name = name, InteractionId = id, Prompt = prompt, CollisionLayer = 4, CollisionMask = 0 };
        target.AddChild(new CollisionShape3D { Name = "SurfaceRay", Shape = new BoxShape3D { Size = size } });
        _zoneInstances["village_day"].AddChild(target);
        target.GlobalTransform = anchor.GlobalTransform * new Transform3D(Basis.Identity, at);
        target.SetMeta("runtimeStateOwner", "RuntimeBridge");
        target.SetMeta("facilityTarget", true);
        return target;
    }

    private MeshInstance3D FacilitySolid(Node3D parent, string name, Vector3 size, Vector3 at, string color, string surface,
        Vector3 rotation = default)
    {
        var mesh = AddVisualBox(parent, name, size, at, color, surface);
        // Apply the same pose through the actual references: Godot may sanitize
        // punctuation in generated node names before they become NodePaths.
        mesh.Rotation = rotation;
        // Only the opaque pieces between actual openings can hide other
        // rooms. Keep a small inset on every face, including bevelled edges.
        if (!_studioPreview && size.X > .05f && size.Y > .05f && size.Z > .05f &&
            (name is "PoliceFloor" or "PoliceCeiling" or "PoliceRearSill" or "PoliceRearLintel"
                or "PoliceDoorLintel" or "BathFloor" or "BathCeiling" or "BathWestWall" or "BathFrontWall"
                or "BathEastWallBack" or "BathEastWallFront" or "OfficeTimberFloor" or "OfficeCeiling"
            || name.StartsWith("PoliceFrontPier", StringComparison.Ordinal)
            || name.StartsWith("PoliceRearPier", StringComparison.Ordinal)
            || name.StartsWith("PoliceSideWall", StringComparison.Ordinal)
            || name.StartsWith("PoliceWindowAbove", StringComparison.Ordinal)
            || name.StartsWith("PoliceWindowBelow", StringComparison.Ordinal)
            || name.StartsWith("MosqueTimberFloor", StringComparison.Ordinal)
            || name.StartsWith("MosqueWindowWall", StringComparison.Ordinal)
            || name.StartsWith("MosqueWindowPier", StringComparison.Ordinal)))
            mesh.AddChild(new OccluderInstance3D {
                Name = "OpaqueCore", Occluder = new BoxOccluder3D { Size = size - Vector3.One * .04f }
            });
        var body = new StaticBody3D { Name = name + "Body", Position = at, Rotation = rotation, CollisionLayer = 2, CollisionMask = 0 };
        body.SetMeta("collisionOwner", "act1-exterior-architecture");
        body.SetMeta("authoredSourceMesh", mesh.GetPath().ToString());
        body.SetMeta("facilityContact", true);
        body.AddChild(new CollisionShape3D { Name = "Contact", Shape = new BoxShape3D { Size = size } });
        parent.AddChild(body);
        _facilityBodies.Add(body);
        return mesh;
    }

    private void FacilityBench(Node3D parent, string name, Vector3 at, float width, float yaw)
    {
        var bench = RuralPropModels.Bench(parent, name, at, yaw, width, backrest: false);
        var body = new StaticBody3D { Name = "SeatContact" };
        body.AddChild(new CollisionShape3D { Position = new(0, .445f, 0), Shape = new BoxShape3D { Size = new(width, .075f, .425f) } });
        bench.AddChild(body);
        _facilityBodies.Add(body);

    }

    private void FacilityTable(Node3D parent, string name, Vector3 at, Vector3 size)
    {
        var table = new Node3D { Name = name, Position = at };
        parent.AddChild(table);
        FacilitySolid(table, "Top", new(size.X, .045f, size.Z), new(0, size.Y, 0), "8d7453", "wood_furniture");
        foreach (var x in new[] { -.5f, .5f }) foreach (var z in new[] { -.5f, .5f })
            FacilitySolid(table, $"Leg{x}_{z}", new(.055f, size.Y - .025f, .055f), new(x * (size.X - .13f), (size.Y - .025f) * .5f, z * (size.Z - .13f)), "63523f", "wood_furniture");
    }

    private void FacilityWindow(Node3D parent, string name, Vector3 center, Vector2 size)
    {
        var window = new Node3D { Name = name, Position = center };
        parent.AddChild(window);
        foreach (var x in new[] { -size.X * .5f, 0, size.X * .5f })
            FacilitySolid(window, "Mullion" + x, new(.065f, size.Y + .12f, .12f), new(x, 0, 0), "dacfb5", "wood_furniture");
        foreach (var y in new[] { -size.Y * .5f, size.Y * .5f })
            FacilitySolid(window, "Rail" + y, new(size.X + .12f, .065f, .12f), new(0, y, 0), "dacfb5", "wood_furniture");
        var glass = FacilitySolid(window, "Glass", new(size.X, size.Y, .018f), Vector3.Zero, "b6c8cb", "glass");
        glass.MaterialOverride = new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(.66f, .77f, .78f, .19f), Roughness = .12f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        if (parent == _mosqueRoom) DressMosqueWindowDepth(window, glass, size);
    }

    private void FacilityRadiator(Node3D parent, string name, Vector3 at, float yaw)
    {
        var radiator = RuralPropModels.Radiator(parent, name, at - Vector3.Up * .3f, .86f, yaw);
        var body = new StaticBody3D { Name = "RadiatorContact" };
        body.AddChild(new CollisionShape3D { Position = new(0, .3f, 0), Shape = new BoxShape3D { Size = new(.88f, .55f, .15f) } });
        radiator.AddChild(body);
        _facilityBodies.Add(body);

    }

    private void FacilityLamp(Node3D parent, string name, Vector3 at, string color, float energy, float range)
    {
        var light = new OmniLight3D { Name = name, Position = at, LightColor = Color.FromHtml(color), LightEnergy = energy,
            OmniRange = range, ShadowEnabled = true, ShadowBias = .03f,
            // P2: the shade diameter (0.34 m) softens the facility lamp's shadow edge.
            LightSize = .17f };
        parent.AddChild(light);
        _facilityLights.Add(light);
        if (name is "MosqueHallLamp" or "MosqueHallSecondLamp" or "MosqueVestibuleLamp" or "MosqueLibraryLamp")
        {
            light.LightSize = .30f;
            light.LightSpecular = .13f;
            return;
        }
        DiscoveryCylinder(parent, name + "Shade", .17f, .22f, .10f, at + Vector3.Up * .08f, "d5cbb1");
        DiscoveryCylinder(parent, name + "Diffuser", .14f, .14f, .025f, at + Vector3.Up * .015f, "f1dfb8");
    }

    private static void FacilityRod(Node3D parent, string name, Vector3 a, Vector3 b, float radius, string color)
    {
        var delta = b - a;
        var mesh = DiscoveryCylinder(parent, name, radius, radius, delta.Length(), (a + b) * .5f, color);
        mesh.Quaternion = new Quaternion(Vector3.Up, delta.Normalized());
    }

    private static Node3D FacilityVessel(Node3D parent, string name, Vector3 at, float radius, float height, string color, bool water)
    {
        var vessel = new Node3D { Name = name, Position = at };
        parent.AddChild(vessel);
        var outer = new MeshInstance3D { Name = "Bowl", Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius * .76f,
            Height = height, RadialSegments = 20, CapTop = false, CapBottom = true }, MaterialOverride = PainterlyMaterialLibrary.ForColor(color, "metal") };
        vessel.AddChild(outer);
        DiscoveryCylinder(vessel, "InnerBottom", radius * .73f, radius * .73f, .012f, new(0, -height * .44f, 0), color);
        if (water) DiscoveryCylinder(vessel, "Water", radius * .88f, radius * .88f, .006f, new(0, height * .27f, 0), "9caeae");
        return vessel;
    }

    private static void FacilityLabel(Node3D parent, string name, string text, Vector3 at, float yaw, float pixelSize)
    {
        parent.AddChild(new Label3D { Name = name, Text = text, Position = at, RotationDegrees = new(0, yaw, 0), FontSize = 40,
            PixelSize = pixelSize, Modulate = new Color("e3dcc7"), OutlineModulate = new Color("3d4540"), OutlineSize = 3 });
    }

    private static double FacilityNumber(JsonElement props, string key, string field, double fallback = 0) =>
        props.ValueKind == JsonValueKind.Object && props.TryGetProperty(key, out var record) && record.ValueKind == JsonValueKind.Object
        && record.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Number
        && value.TryGetDouble(out var number) && double.IsFinite(number) ? number : fallback;
}
