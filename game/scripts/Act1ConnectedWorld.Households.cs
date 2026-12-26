using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using Urman.Core.Narrative;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private VillageHouseholdDirector? _households;
    private WeakReference<object>? _lastRestoredHouseholdAudioSession;
    private string? _lastRestoredHouseholdAudioTicketId;

    internal bool TryCaptureHouseholdAudioSchedule(out JsonElement snapshot)
    {
        snapshot = default;
        if (!IsInsideTree() || IsQueuedForDeletion()
            || _households is not { } households || !GodotObject.IsInstanceValid(households)
            || !households.IsInsideTree() || households.IsQueuedForDeletion()
            || !households.IsScheduleInitialized) return false;
        snapshot = households.CaptureScheduleSnapshot();
        return true;
    }

    internal bool TryRestoreHouseholdAudioSchedule(object session, string ticketId, JsonElement snapshot)
    {
        if (session is null || !ReferenceEquals(_runtimeBridge?.SessionIdentity, session)
            || string.IsNullOrWhiteSpace(ticketId) || !IsInsideTree() || IsQueuedForDeletion()) return false;
        if (_households is not { } households || !GodotObject.IsInstanceValid(households)
            || !households.IsInsideTree() || households.IsQueuedForDeletion()
            || !households.IsScheduleInitialized) return false;
        PhotoWorldState.ValidateHouseholdAudioSnapshot(snapshot);
        if (_lastRestoredHouseholdAudioSession is { } restoredSessionReference
            && restoredSessionReference.TryGetTarget(out var restoredSession)
            && ReferenceEquals(restoredSession, session)
            && _lastRestoredHouseholdAudioTicketId == ticketId) return true;
        households.RestoreScheduleSnapshot(snapshot);
        _lastRestoredHouseholdAudioSession = new WeakReference<object>(session);
        _lastRestoredHouseholdAudioTicketId = ticketId;
        return true;
    }

    private VillageSoundMoodDirector? _soundMood;
    private ForestEdgePresence? _forestEdge;
    private ClubGramophone? _gramophone;
    private VillagePaSystem? _paSystem;
    private WindowSilhouettes? _silhouettes;
    private MosqueSanctuary? _mosqueSanctuary;
    private VillageChimneySmoke? _chimneySmokeSystem;

    private void BuildVillageHouseholds()
    {
        foreach (var job in BuildVillageHouseholdJobs()) job();
    }

    private IEnumerable<Action> BuildVillageHouseholdJobs()
    {
        // Each job scans the village meshes once. The staged loader can yield
        // between the three scans without changing the order of the directors.
        yield return BuildInhabitedWindows;
        yield return BuildVillageSoundAndSilhouettes;
        yield return BuildVillageChimneySmoke;
    }

    private void BuildInhabitedWindows()
    {
        _households=new VillageHouseholdDirector {Name="InhabitedVillage"};
        AddChild(_households);_households.Initialize(this);
    }

    private void BuildVillageSoundAndSilhouettes()
    {
        // SuspendPending hides groups between jobs. MosqueSanctuary resolves
        // village_sound_mood here, so both must initialize in the same job.
        _soundMood=new VillageSoundMoodDirector {Name="VillageSoundMood"};
        AddChild(_soundMood);
        _soundMood.Initialize(_households!,GetTree()?.GetFirstNodeInGroup("ambient_audio") as AmbientAudioDirector);
        _forestEdge=new ForestEdgePresence {Name="ForestEdgePresence"};
        AddChild(_forestEdge);_forestEdge.Initialize(this);
        _gramophone=new ClubGramophone {Name="ClubGramophone"};
        AddChild(_gramophone);_gramophone.Initialize(this);
        _paSystem=new VillagePaSystem {Name="VillagePaSystem"};
        AddChild(_paSystem);_paSystem.Initialize(this);
        _silhouettes=new WindowSilhouettes {Name="WindowSilhouettes"};
        AddChild(_silhouettes);_silhouettes.Initialize(this);
        _mosqueSanctuary=new MosqueSanctuary {Name="MosqueSanctuary"};
        AddChild(_mosqueSanctuary);_mosqueSanctuary.Initialize(this);
    }

    private void BuildVillageChimneySmoke()
    {
        _chimneySmokeSystem=new VillageChimneySmoke {Name="VillageChimneySmoke"};
        AddChild(_chimneySmokeSystem);
        // The authored village-life plumes already smoke their own two chimneys;
        // handing that root over lets the pool skip those recorded source paths,
        // so no chimney ever carries two emitters.
        _chimneySmokeSystem.Initialize(this,_households!,_villageLife,
            GetViewport().GetCamera3D()?.GlobalPosition??LifePlayer()?.GlobalPosition??Vector3.Zero);
    }
    private void UpdateVillageHouseholds(double delta, FirstPersonController player, Vector3 position,
        Vector3 cameraPosition, bool presenting)
    {
        if (_households is null) return;
        var audible = !player.ModalOpen && !presenting && !GetTree().Paused && !_lifeCameraIsArrivalFlyover;
        var outside = _physicalInterior.Length == 0;
        var transitioning = player.SessionTransitionActive;
        var day = ActiveZoneId == "village_day";
        var night = ActiveZoneId == "kara_urman_night";
        var forestAudible = (day || night) && outside && audible;
        var villageAudible = forestAudible && !transitioning;
        var clubAudible = day && audible;
        // The Kara night zone is the authored night state of the same village,
        // so it gets its own audible path instead of the director going fully
        // silent there: night-only motifs and the VillageSoundMoodDirector
        // night levels become reachable, while interiors, the mosque, dialogue,
        // pause and the flyover still cut both zones. The day zone keeps
        // night=false, so dayOnly filtering stays honest.
        // Inaudible Tick still advances the director's clock. A transition
        // must also preserve its remaining deadline and fractional tick.
        _households.Tick(transitioning ? 0d : delta, cameraPosition, position, villageAudible, night);
        _soundMood?.Tick(delta, ActiveZoneId, villageAudible);
        // Smoke follows the zone gate, not the audio gate: it stays alive during
        // dialogue and the arrival flyover, and freezes under reduced motion
        // exactly like the authored village-life plumes already do.
        _chimneySmokeSystem?.Tick(delta, cameraPosition, day, !player.ReducedMotion);
        _forestEdge?.Tick(delta, position, forestAudible);
        _gramophone?.Tick(delta, position, clubAudible);
        // Indoors goes to the PA separately: the square horns must stop in the
        // mosque/bath/school while the club's own speakers stay an indoor
        // exception (VillagePaSystem.Tick decides by mode).
        _paSystem?.Tick(delta, position, clubAudible, !outside);
        _silhouettes?.Tick(delta, cameraPosition, day && villageAudible);
        // The live room was resolved at the player's feet earlier this frame.
        // A detached capture camera can be in a different building.
        _mosqueSanctuary?.Tick(delta, position,
            (IsBuilt && !_lifeCameraIsDevView ? _physicalInterior : FacilityInteriorAt(position)) == "mosque");
    }
}
