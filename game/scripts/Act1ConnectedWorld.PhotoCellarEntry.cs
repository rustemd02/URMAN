using System;
using System.Linq;
using Godot;
using Urman.Core.Narrative;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private const string CellarPhotoEntryInteractionId = "urman.fullgame:interaction/pw-enter-cellar";
    private const string CellarPhotoFacadePath =
        "Act1CoreWorldGreybox/Act1AuthoredExteriorKitPresentation/BabaiApproachDwellingFacade";
    private Node3D? _cellarPhotoEntryFacade;
    private MeshInstance3D? _cellarPhotoEntryDoor;
    private CollisionShape3D? _cellarPhotoEntryStep;
    private Marker3D? _cellarPhotoEntryAnchor;
    private InteractionTarget? _cellarPhotoEntryTarget;

    private void BuildCellarPhotoEntry()
    {
        if (_cellarPhotoEntryAnchor is not null
            || GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge { IsPhotoWorldsCampaign: true }) return;
        _cellarPhotoEntryFacade = GetNode<Node3D>(CellarPhotoFacadePath);
        if (!TryResolveCellarPhotoEntryGeometry())
            throw new InvalidOperationException("The family house cellar entry requires its real seni door and step.");

        _cellarPhotoEntryAnchor = new Marker3D { Name = "CellarPhotoEntryAnchor" };
        _cellarPhotoEntryFacade.AddChild(_cellarPhotoEntryAnchor);
        _cellarPhotoEntryTarget = new InteractionTarget
        {
            Name = "CellarPhotoEntryTarget",
            InteractionId = CellarPhotoEntryInteractionId,
            CollisionLayer = 4u,
            CollisionMask = 0u,
            PresentationGate = CellarPhotoEntryInteractionWindowOpen
        };
        _cellarPhotoEntryTarget.ConfigureRayOnly();
        _cellarPhotoEntryTarget.AddChild(new CollisionShape3D
        {
            Name = "CellarPhotoEntryRay",
            Shape = new SphereShape3D { Radius = .42f }
        });
        _cellarPhotoEntryAnchor.AddChild(_cellarPhotoEntryTarget);
        _cellarPhotoEntryTarget.SetPresentationEnabled(false);
        UpdateCellarPhotoEntryPresentation();
    }

    private bool TryResolveCellarPhotoEntryGeometry()
    {
        if (_cellarPhotoEntryFacade is not { } facade || !GodotObject.IsInstanceValid(facade)
            || !facade.IsInsideTree() || facade.IsQueuedForDeletion()) return false;
        if (_cellarPhotoEntryDoor is not { } door || !GodotObject.IsInstanceValid(door)
            || !door.IsInsideTree() || door.IsQueuedForDeletion())
            _cellarPhotoEntryDoor = FindDescendants<MeshInstance3D>(facade)
                .SingleOrDefault(mesh => mesh.Name == "HeroHouse_StreetDoorClosed_LOD0");
        if (_cellarPhotoEntryStep is not { } step || !GodotObject.IsInstanceValid(step)
            || !step.IsInsideTree() || step.IsQueuedForDeletion())
        {
            // The deck and optional lower treads have already been fitted to
            // this yard. Their own contacts supply the stance, never a second
            // collider copied from the concealed side entrance of the old kit.
            var porch = _babaiNewExterior?.GetNodeOrNull<StaticBody3D>("BabaiContinuousShellContacts");
            if (porch is null) return false;
            _cellarPhotoEntryStep = porch.GetChildren().OfType<CollisionShape3D>()
                .Where(shape => shape.Shape is BoxShape3D && (shape.Name == "EntranceLandingContact"
                    || shape.Name.ToString().StartsWith("EntryTread", StringComparison.Ordinal)))
                .OrderByDescending(shape => shape.Position.Z)
                .FirstOrDefault();
        }
        return _cellarPhotoEntryDoor is { Mesh: not null } && _cellarPhotoEntryStep is { Shape: BoxShape3D };
    }

    internal bool TryGetCellarPhotoEntryAnchor(out Node3D anchor)
    {
        anchor = null!;
        if (!IsInsideTree() || IsQueuedForDeletion() || !TryResolveCellarPhotoEntryGeometry()
            || _cellarPhotoEntryAnchor is not { } marker || !GodotObject.IsInstanceValid(marker)
            || !marker.IsInsideTree() || marker.IsQueuedForDeletion()) return false;
        var step = _cellarPhotoEntryStep!;
        var door = _cellarPhotoEntryDoor!;
        var front = ObservationHorizontal(step.GlobalBasis.Z).Normalized();
        if (front.LengthSquared() < .5f || step.Shape is not BoxShape3D tread) return false;
        // Approach from the path, beyond the lowest riser. Keep the existing
        // physical stance, support, facing and campaign guards in charge.
        var edge = step.ToGlobal(new Vector3(0f, 0f, tread.Size.Z * .5f));
        var foot = GroundedYardPoint(edge + front * .40f) + Vector3.Up * .05f;
        var doorCenter = door.GlobalTransform * door.Mesh!.GetAabb().GetCenter();
        var towardDoor = doorCenter - foot;
        towardDoor.Y = 0f;
        marker.GlobalPosition = foot;
        marker.GlobalRotation = new Vector3(0f, Mathf.Atan2(-towardDoor.X, -towardDoor.Z), 0f);
        if (_cellarPhotoEntryTarget is { } target && GodotObject.IsInstanceValid(target)
            && target.IsInsideTree() && !target.IsQueuedForDeletion())
            target.GlobalPosition = doorCenter + front * .08f;
        anchor = marker;
        return true;
    }

    private bool CellarPhotoEntryProjectionReady() =>
        !IsQueuedForDeletion() && ActiveZoneId == "village_day"
        && _runtimeBridge is { IsPhotoWorldsCampaign: true } bridge && GodotObject.IsInstanceValid(bridge)
        && bridge.CurrentZoneId == "village_day" && bridge.SessionIdentity is { } session
        && bridge.CurrentFullGamePhotoWorldRouteProjection() is { ActiveSceneId: "urman.fullgame:scene/pw-home" } route
        && ReferenceEquals(route.SessionIdentity, session)
        && !PhotoWorldState.IsWorldCompleted(session.SelectState(), "W05")
        && bridge.IsInteractionAvailable(CellarPhotoEntryInteractionId);

    private bool CellarPhotoEntryInteractionWindowOpen() =>
        CellarPhotoEntryProjectionReady()
        && !MainMenuUi.AnyUndismissed(GetTree())
        && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController
            { ModalOpen: false, VehicleControlled: false, IsClimbingLadder: false, SessionTransitionActive: false };

    private void UpdateCellarPhotoEntryPresentation()
    {
        if (_cellarPhotoEntryTarget is not { } target || !GodotObject.IsInstanceValid(target)) return;
        var ready = TryGetCellarPhotoEntryAnchor(out _) && CellarPhotoEntryProjectionReady();
        if (_runtimeBridge is { } bridge && GodotObject.IsInstanceValid(bridge))
            target.Prompt = bridge.ResolveText("urman.fullgame:text/pw-label-enter-cellar");
        target.SetPresentationEnabled(ready);
    }
}
