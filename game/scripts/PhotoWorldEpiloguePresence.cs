using System;
using System.Linq;
using Godot;

namespace Urman.Godot;

/// <summary>Projects the epilogue actions onto the occupied home and its actual door.</summary>
public partial class PhotoWorldEpiloguePresence : Node3D
{
    private const string HomeZoneId = "house_old_pc";
    internal const string EpilogueSceneId = "urman.fullgame:scene/pw-epilogue";
    private const string HouseExitInteractionId = "urman.fullgame:interaction/pw-home-exit-house";
    internal const string TakeNowInteractionId = "urman.fullgame:interaction/pw-take-now-photo";
    internal const string TakeNowTargetName = "TakeNowPhotoTarget";
    internal const string PhotoContextGroup = "epilogue_photo_context";
    private const string FamilyTalkInteractionId = "urman.fullgame:interaction/pw-home-epilogue-talk";
    internal const string ReturnHomeInteractionId = "urman.fullgame:interaction/pw-epilogue-return-home";
    private const string HouseExitLabelId = "urman.fullgame:text/pw-label-home-exit-house";
    private const string TakeNowLabelId = "urman.fullgame:text/pw-label-take-now-photo";
    private const string FamilyTalkLabelId = "urman.fullgame:text/pw-label-home-epilogue-talk";

    private RuntimeBridge? _bridge;
    private InteractionTarget? _takeNowTarget;
    private InteractionTarget? _familyTalkTarget;
    private Node3D? _secondChair;
    private Transform3D _standingGulsina;
    private Transform3D _standingMansur;
    private MeshInstance3D? _table;
    private MeshInstance3D? _teaCup;
    private Node3D? _gulsina;
    private Node3D? _mansur;
    private StaticBody3D? _gulsinaBodyTarget;
    private InteractionTarget? _mansurBodyTarget;
    private InteractionTarget? _houseExit;
    private CollisionObject3D? _tableCollider;
    private bool _worldReferencesResolved;
    private bool _warnedMissingWorldObjects;
    private bool _photoContextEnabled;

    internal static void Attach(StyleBenchmarkZone home)
    {
        home.AddChild(new PhotoWorldEpiloguePresence { Name = nameof(PhotoWorldEpiloguePresence) });
    }

    public override void _Ready() => SetProcess(true);

    public override void _Process(double delta)
    {
        if (!ResolveWorldReferences())
        {
            SetPhotoContextEnabled(false);
            SetTargetsEnabled(false, false);
            return;
        }

        if (!TryBindBridge())
        {
            SetPhotoContextEnabled(false);
            SetTargetsEnabled(false, false);
            return;
        }

        var bridge = _bridge!;
        ProcessBookResult();
        var epilogueCurrent = IsEpilogueCurrent(bridge, out _);
        if (epilogueCurrent != (_secondChair is not null))
            SetFamilyTable((StyleBenchmarkZone)GetParent(), epilogueCurrent);
        var interactionWindowOpen = epilogueCurrent && IsInteractionWindowOpen();
        var hasNowPhoto = epilogueCurrent && HasNowPhoto(bridge);

        ConfigureTarget(_takeNowTarget, bridge, TakeNowLabelId);
        ConfigureTarget(_familyTalkTarget, bridge, FamilyTalkLabelId);
        // One physical door owns both actions and keeps the existing yard spawn.
        _houseExit!.SetAuthoredBinding(
            epilogueCurrent ? ReturnHomeInteractionId : HouseExitInteractionId,
            bridge.ResolveText(HouseExitLabelId),
            string.Empty);

        var takeNowReady = epilogueCurrent && interactionWindowOpen && !hasNowPhoto
            && IsInteractionReady(bridge, TakeNowInteractionId);
        SetPhotoContextEnabled(takeNowReady && _familyPhotoRequest is null);
        if (_takeNowTarget is { } takeNow && GodotObject.IsInstanceValid(takeNow))
        {
            takeNow.SetPresentationEnabled(takeNowReady);
        }

        var familyTalkReady = epilogueCurrent && interactionWindowOpen && hasNowPhoto && !_bookResultRecorded
            && IsInteractionReady(bridge, FamilyTalkInteractionId);
        _familyTalkTarget?.SetPresentationEnabled(familyTalkReady);
    }

    private bool ResolveWorldReferences()
    {
        if (_worldReferencesResolved)
            return _table is { } table && GodotObject.IsInstanceValid(table)
                && _teaCup is { } teaCup && GodotObject.IsInstanceValid(teaCup)
                && _gulsina is { } gulsina && GodotObject.IsInstanceValid(gulsina)
                && _mansur is { } mansur && GodotObject.IsInstanceValid(mansur)
                && _houseExit is { } houseExit && GodotObject.IsInstanceValid(houseExit);

        if (GetParent() is not StyleBenchmarkZone home)
            return false;

        var furniture = home.GetNodeOrNull<Node3D>("GeneratedHouseInteriorAct1");
        _table = furniture?.FindChildren("*", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().FirstOrDefault(mesh => mesh.Name == "HouseInterior_TableTop_LOD0");
        _teaCup = home.GetNodeOrNull<MeshInstance3D>("TeaCup");
        _gulsina = home.FindChild("Npc_gulsina", true, false) as Node3D;
        _mansur = home.FindChild("Npc_mansur", true, false) as Node3D;
        _gulsinaBodyTarget = home.GetNodeOrNull<StaticBody3D>("GulsinaPhysicalContact");
        _mansurBodyTarget = home.GetNodeOrNull<InteractionTarget>("MansurNpc");
        _houseExit = home.GetNodeOrNull<InteractionTarget>("HouseExit");
        _tableCollider = home.GetNodeOrNull<CollisionObject3D>("HouseInteriorFurnitureCollision");

        if (_table is null || _table.Mesh is null || _teaCup is null || _gulsina is null || _mansur is null
            || _gulsinaBodyTarget is null || _mansurBodyTarget is null || _houseExit is null || _tableCollider is null)
        {
            if (!_warnedMissingWorldObjects)
            {
                GD.PushWarning("PhotoWorldEpiloguePresence is waiting for the existing family table, tea, actors, and house door.");
                _warnedMissingWorldObjects = true;
            }
            return false;
        }

        var vertices = _table.Mesh.GetFaces().Select(vertex => home.ToLocal(_table.ToGlobal(vertex))).ToArray();
        if (vertices.Length == 0)
            return false;

        var top = vertices.Max(vertex => vertex.Y);
        var topVertices = vertices.Where(vertex => Mathf.Abs(vertex.Y - top) <= .003f).ToArray();
        if (topVertices.Length == 0)
            return false;

        var minX = topVertices.Min(vertex => vertex.X);
        var maxX = topVertices.Max(vertex => vertex.X);
        var maxZ = topVertices.Max(vertex => vertex.Z);
        var tablePoint = new Vector3((minX + maxX) * .5f, top + .035f, maxZ - .04f);
        // Suggested view from the rug. This marker never gates the shutter.
        AddChild(new Marker3D { Name = "SNowCameraStance", Position = new Vector3(0f, .05f, maxZ + 2.85f) });
        var takeNowTarget = CreateTarget(TakeNowTargetName, TakeNowInteractionId, home.ToGlobal(tablePoint),
            new SphereShape3D { Radius = .11f });
        var familyTalkTarget = CreateTarget("HomeEpilogueTalkTarget", FamilyTalkInteractionId,
            _gulsinaBodyTarget.GlobalPosition, new CapsuleShape3D { Radius = .37f, Height = 1.22f },
            "urman.fullgame:dialogue/pw-home-epilogue");
        _takeNowTarget = takeNowTarget;
        _familyTalkTarget = familyTalkTarget;
        takeNowTarget.PresentationGate = () => _familyPhotoRequest is null && CanFrameFamilyTablePhoto();
        takeNowTarget.PresentationBeforeDispatch = BeginFamilyPhoto;
        takeNowTarget.PresentationGateHint = "В кадре должны быть оба.";
        takeNowTarget.SetMeta("physicalSource", "existing family tea table surface; kernel action owns S-NOW");
        familyTalkTarget.SetMeta("physicalSource", "existing Gulsina at the family tea table");
        _worldReferencesResolved = true;
        return true;
    }

    internal void ProjectLoadedSeating()
    {
        if (ResolveWorldReferences() && TryBindBridge())
        {
            var seated = IsEpilogueCurrent(_bridge!, out _);
            if (seated != (_secondChair is not null)) SetFamilyTable((StyleBenchmarkZone)GetParent(), seated);
        }
    }

    private void SetFamilyTable(StyleBenchmarkZone home, bool seated)
    {
        var chair = home.GetNode<Node3D>("LivingRoomPlywoodChair");
        var chairBody = chair.GetNode<StaticBody3D>("LivingRoomChairContact");
        var gulsina = _gulsina!;
        var mansur = _mansur!;
        GeneratedCharacterKitDressing.SetFamilySeated(gulsina, seated);
        GeneratedCharacterKitDressing.SetFamilySeated(mansur, seated);
        var body = _gulsinaBodyTarget!;
        var shape = (CapsuleShape3D)body.GetChild<CollisionShape3D>(0).Shape;
        SetFamilyTea(seated);
        if (!seated)
        {
            _secondChair!.GetParent().RemoveChild(_secondChair);
            _secondChair.QueueFree();
            _secondChair = null;
            chair.Transform = new Transform3D(Basis.Identity, StyleBenchmarkInteriorFactory.FamilyChairAnchor);
            chairBody.RemoveMeta("familyPhotoSeat");
            gulsina.Transform = _standingGulsina;
            mansur.Transform = _standingMansur;
            body.Position = StyleBenchmarkInteriorFactory.GulsinaTalkAnchor;
            shape.Height = 1.62f;
            _mansurBodyTarget!.Position = StyleBenchmarkInteriorFactory.MansurAnchor + Vector3.Up * .9f;
            return;
        }

        _standingGulsina = gulsina.Transform;
        _standingMansur = mansur.Transform;
        chairBody.SetMeta("familyPhotoSeat", true);
        _secondChair = (Node3D)chair.Duplicate(0);
        _secondChair.Name = "MansurTeaChair";
        _secondChair.GetNode<StaticBody3D>("LivingRoomChairContact").SetMeta("familyPhotoSeat", true);
        home.AddChild(_secondChair);

        static void Seat(Node3D actor, Node3D seat, float x, float yaw)
        {
            seat.Position = new Vector3(x, 0f, -1.40f);
            seat.RotationDegrees = new Vector3(0f, yaw, 0f);
            actor.GlobalPosition = seat.GlobalPosition;
            actor.GlobalRotation = seat.GlobalRotation;
        }
        Seat(gulsina, chair, -1.25f, 104f);
        Seat(mansur, _secondChair, 1.25f, -104f);
        body.GlobalPosition = chair.GlobalPosition + Vector3.Up * .83f;
        shape.Height = 1.38f;
        _familyTalkTarget!.GlobalPosition = chair.GlobalPosition + Vector3.Up * 1.01f;
        _mansurBodyTarget!.GlobalPosition = _secondChair.GlobalPosition + Vector3.Up * .90f;
    }

    private InteractionTarget CreateTarget(string name, string interactionId, Vector3 globalPosition,
        Shape3D shape, string dialogueId = "")
    {
        var target = new InteractionTarget
        {
            Name = name,
            InteractionId = interactionId,
            DialogueId = dialogueId,
            Prompt = string.Empty,
            CollisionLayer = 4u,
            CollisionMask = 0u
        };
        target.ConfigureRayOnly();
        target.AddChild(new CollisionShape3D
        {
            Name = name + "Ray",
            Shape = shape
        });
        AddChild(target);
        target.GlobalPosition = globalPosition;
        target.SetPresentationEnabled(false);
        return target;
    }

    private bool CanFrameFamilyTablePhoto()
    {
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || !IsEpilogueCurrent(bridge, out var session)
            || !IsInteractionReady(bridge, TakeNowInteractionId)
            || _secondChair is null || GetParent() is not StyleBenchmarkZone home
            || _takeNowTarget is not { } target || !GodotObject.IsInstanceValid(target))
            return false;

        if (GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !GodotObject.IsInstanceValid(player) || player.ModalOpen || player.VehicleControlled
            || player.IsClimbingLadder || !player.IsOnFloor() || player.HasPhotoBookGrip
            || !Act1ConnectedWorld.InFamilyHall(home.ToLocal(player.GlobalPosition))
            || player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } camera)
            return false;

        if (MainMenuUi.AnyUndismissed(GetTree())
            || GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator
                { HeldItem: not null } or CarryCoordinator { ActionInProgress: true })
            return false;

        var tablePoint = target.GlobalPosition;
        var gulsinaPoint = _gulsina!.GlobalPosition + Vector3.Up * 1.28f;
        var mansurPoint = _mansur!.GlobalPosition + Vector3.Up * 1.37f;
        var teaPoint = FamilyTeaPoint;
        if (!camera.IsPositionInFrustum(tablePoint) || !camera.IsPositionInFrustum(teaPoint)
            || !camera.IsPositionInFrustum(gulsinaPoint) || !camera.IsPositionInFrustum(mansurPoint))
            return false;

        var exclusions = new global::Godot.Collections.Array<Rid> { player.GetRid() };
        var space = GetWorld3D().DirectSpaceState;
        if (!WitnessFramedAndVisible(camera, tablePoint, _tableCollider, space, exclusions)
            || !WitnessFramedAndVisible(camera, teaPoint, _tableCollider, space, exclusions)
            || !WitnessFramedAndVisible(camera, gulsinaPoint, _gulsinaBodyTarget, space, exclusions)
            || !WitnessFramedAndVisible(camera, mansurPoint, _mansurBodyTarget, space, exclusions))
            return false;

        return ReferenceEquals(session, bridge.SessionIdentity);
    }

    internal InteractionTarget? FamilyPhotoContextTarget(FirstPersonController player) =>
        _photoContextEnabled && _familyPhotoRequest is null
        && ReferenceEquals(GetTree().GetFirstNodeInGroup("player_controller"), player)
        && CanFrameFamilyTablePhoto() ? _takeNowTarget : null;

    private void SetPhotoContextEnabled(bool enabled)
    {
        if (_photoContextEnabled == enabled) return;
        _photoContextEnabled = enabled;
        if (enabled) AddToGroup(PhotoContextGroup);
        else RemoveFromGroup(PhotoContextGroup);
    }

    private static bool WitnessFramedAndVisible(Camera3D camera, Vector3 point,
        CollisionObject3D? expectedCollider, PhysicsDirectSpaceState3D space,
        global::Godot.Collections.Array<Rid> exclusions)
    {
        using var ray = PhysicsRayQueryParameters3D.Create(camera.GlobalPosition, point, 3u, exclusions);
        using var hit = space.IntersectRay(ray);
        if (hit.Count == 0)
            return true;
        return expectedCollider is not null
            && hit["collider"].AsGodotObject() is CollisionObject3D actual
            && ReferenceEquals(actual, expectedCollider);
    }

    private bool TryBindBridge()
    {
        if (_bridge is { } current && GodotObject.IsInstanceValid(current))
            return true;
        _bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
        if (_bridge is not null) _bridge.RuntimeStateChanged += MarkBookResultDirty;
        return _bridge is not null;
    }

    private static bool IsEpilogueCurrent(RuntimeBridge bridge, out object session)
    {
        session = null!;
        if (!GodotObject.IsInstanceValid(bridge) || !bridge.IsPhotoWorldsCampaign
            || !string.Equals(bridge.CurrentZoneId, HomeZoneId, StringComparison.Ordinal)
            || bridge.SessionIdentity is not { } currentSession
            || bridge.CurrentFullGamePhotoWorldRouteProjection() is not { } route
            || !ReferenceEquals(route.SessionIdentity, currentSession)
            || !string.Equals(route.ActiveSceneId, EpilogueSceneId, StringComparison.Ordinal)
            || !string.Equals(bridge.ActiveSceneId, route.ActiveSceneId, StringComparison.Ordinal))
            return false;

        session = currentSession;
        return true;
    }

    private bool IsInteractionWindowOpen() => !MainMenuUi.AnyUndismissed(GetTree())
        && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController
            { ModalOpen: false, VehicleControlled: false, IsClimbingLadder: false };

    private static bool IsInteractionReady(RuntimeBridge bridge, string interactionId) =>
        bridge.IsInteractionAvailable(interactionId) && bridge.CanPhysicallyUseInteraction(interactionId);

    private static bool HasNowPhoto(RuntimeBridge bridge) => bridge.PhotoBookPhotos()
        .Any(photo => string.Equals(photo.PhotoId, "S-NOW", StringComparison.Ordinal));

    private static void ConfigureTarget(InteractionTarget? target, RuntimeBridge bridge, string labelId)
    {
        if (target is { } current && GodotObject.IsInstanceValid(current) && !current.IsQueuedForDeletion())
            current.Prompt = bridge.ResolveText(labelId);
    }

    private void SetTargetsEnabled(bool takeNow, bool familyTalk)
    {
        _takeNowTarget?.SetPresentationEnabled(takeNow);
        _familyTalkTarget?.SetPresentationEnabled(familyTalk);
    }

    public override void _ExitTree()
    {
        SetPhotoContextEnabled(false);
        _familyPhotoRequest = null;
        SetTargetsEnabled(false, false);
        if (_bridge is { } bridge && GodotObject.IsInstanceValid(bridge))
            bridge.RuntimeStateChanged -= MarkBookResultDirty;
        _bridge = null;
    }
}
