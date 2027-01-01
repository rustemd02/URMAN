using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    internal void ProjectLoadedPhysicalState()
    {
        // Automatic entrances have no persisted angle. Publish the occupied
        // doorway before the same physics barrier that validates saved feet.
        if (ActiveZoneId == "village_day" && LifePlayer() is { } player)
        {
            var feet = player.GlobalPosition;
            if (GetNodeOrNull<Node3D>("Act1CoreWorldGreybox/Ashkhana") is { } room)
                room.Call("restore_entrance", feet);
            Market?.RestoreAutomaticEntrance(feet);
        }
        // Publish the seated family and both chairs before validating saved feet.
        GetZoneInstance("house_old_pc")?.GetNodeOrNull<PhotoWorldEpiloguePresence>(
            nameof(PhotoWorldEpiloguePresence))?.ProjectLoadedSeating();
        _carryCoordinator?.ProjectLoadedState();
        ProjectLoadedFacilities();
        UpdateAct1Discoveries();
        ApplyShopSupplyState();
    }

    private bool _mosqueAtmosphereInside;
    private string _physicalInterior = string.Empty;
    internal bool OpenVillageView => ActiveZoneId == "village_day" && _physicalInterior.Length == 0
        && !_mosqueAtmosphereInside && IsVisibleInTree();
    private AgentBAct1ExteriorLayer? _physicalWeather;
    private bool? _physicalPrecipitationSheltered;
    private AmbientAudioDirector? _physicalAmbience;

    internal bool? PhysicalShelterForCurrentView
    {
        get
        {
            if (!IsBuilt || LifePlayer() is not { } player) return null;
            // Keep routing aligned with the presentation owner: a protected
            // capture follows its DevViewCamera; ordinary play follows the player.
            var viewer = GetViewport().GetCamera3D() is { } camera && camera.Name == "DevViewCamera"
                ? camera.GlobalPosition : player.GlobalPosition;
            return FacilityInteriorAt(viewer).Length > 0;
        }
    }

    private void UpdatePhysicalInteriorPresentation(Vector3 viewer, Vector3 weatherViewer)
    {
        // Precipitation is a camera/roof boundary, independent of foot-based
        // interaction and atmosphere states. Hide it immediately at the threshold.
        _physicalWeather ??= GetNode<AgentBAct1ExteriorLayer>("Act1CoreWorldGreybox/AgentBExteriorWorld");
        var precipitationSheltered = _physicalWeather.IsPrecipitationSheltered(weatherViewer);
        if (_physicalPrecipitationSheltered != precipitationSheltered)
        {
            _physicalWeather.SetSheltered(precipitationSheltered);
            _physicalPrecipitationSheltered = precipitationSheltered;
        }
        var interior = FacilityInteriorAt(viewer);
        // The hall shelter AABB ends at its ceiling; it must not also cut the
        // visual warmth halfway up the enclosed minaret. This is presentation
        // only: sanctuary interactions, shelter and saved state keep their bounds.
        var mosqueAtmosphere = interior == "mosque";
        if (FacilityExteriorActive && _mosqueRoom is not null)
        {
            var local = _mosqueRoom.ToLocal(viewer) - MinaretCentre;
            mosqueAtmosphere |= local.X * local.X + local.Z * local.Z < 1.30f * 1.30f
                && local.Y > -.25f && local.Y < MinaretGalleryHeight;
        }
        var gradeChanged = mosqueAtmosphere != _mosqueAtmosphereInside;
        _mosqueAtmosphereInside = mosqueAtmosphere;
        if (interior == _physicalInterior)
        {
            if (gradeChanged) RefreshIndoorAtmosphereGrade();
            return;
        }
        _physicalInterior = interior;
        _physicalAmbience ??= GetTree().GetFirstNodeInGroup("ambient_audio") as AmbientAudioDirector;
        _physicalAmbience?.SetPhysicalShelter(interior.Length > 0);
        RefreshIndoorAtmosphereGrade();
        SetMeta("physicalInterior", interior);
    }
}
