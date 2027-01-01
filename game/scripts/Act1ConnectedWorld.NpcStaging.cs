using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private Node3D? _rinatNpc;
    private Node3D? _rinatCoreHost;
    private Node3D? _rinatHouseHost;
    private string? _rinatStage;
    private bool? _rinatTension;
    private object? _rinatSession;
    private bool? _rinatAlerted;
    private Tween? _rinatTurn;
    private Node3D? _gulsinaNpc;
    private bool? _gulsinaWarningHeard;
    private Tween? _gulsinaTurn;
    private float _gulsinaRestYaw;
    private object? _gulsinaSession;
    private DialogueUi? _homeDialogue;
    private Node3D? _homeAlbum;
    private string? _gulsinaSpeaker;
    private bool _gulsinaAtHome, _showBookPlace;
    private bool _mansurListening;
    private enum ArrivalLook { Waiting, Watching, Finished }
    private ArrivalLook _mansurArrival;
    private bool _arrivalTeaPending;
    private (string? Dialogue, string? Text) _gulsinaLine;
    private double _gulsinaTalkUntil;
    private AlsuStreetWalkPresentation? _alsuWalk;
    internal bool WalkingWithAlsu => _alsuWalk is { WalkingTogether: true };

    // At z = -4.8 the west edge of Tukay is x = -3.16. Keep the boots
    // inside the ploughed edge, west of the walk and clear of the fence drift.
    private static Vector3 RinatVillageFeet =>
        new(-3.15f, AgentBAct1HeightField.CollisionGround(-3.15f, -4.8f), -4.8f);

    private void StageVillageRinat(Node3D actor)
    {
        actor.RotationDegrees = new(0, 65f, 0);
        _conversationFacing[actor] = (actor.Rotation.Y, false, null, 0);
    }

    private Node3D StageStreetPeople()
    {
        var exterior = GetNode<Node3D>("Act1CoreWorldGreybox");
        var host = new Node3D { Name = "Act1People" };
        host.SetMeta("presentationOnly", true);
        exterior.AddChild(host);

        // Keep the dialogue in its logical zone, aligned to the visible actor.
        var talk = _zoneInstances["village_day"].GetNode<InteractionTarget>("RinatNpc");
        talk.GlobalPosition = host.ToGlobal(RinatVillageFeet + Vector3.Up * .88f);
        var villagePeople = _zoneInstances["village_day"].GetNode<Node3D>("Act1NpcPresentation");
        villagePeople.Reparent(host, keepGlobalTransform: true);
        var alsu = villagePeople.GetNode<Node3D>("Npc_alsu");
        var start = AlsuStreetWalkPresentation.Waypoints[0];
        alsu.Position = new(start.X, AgentBAct1HeightField.CollisionGround(start.X, start.Y), start.Y);
        alsu.RotationDegrees = new(0, -15f, 0);
        GeneratedCharacterKitDressing.GroundSolesOnAnchor(alsu);
        _alsuWalk = AlsuStreetWalkPresentation.Attach(alsu,
            _zoneInstances["village_day"].GetNode<InteractionTarget>("AlsuNpc"));
        // A home-first staged build creates this owner before street collision
        // jobs finish. Initialize it from the current logical zone synchronously,
        // before its first physics callback can validate against partial geometry.
        var activeZone = ActiveZoneId;
        var exteriorActive = activeZone.Length > 0
            && activeZone != "kara_urman_night"
            && Act1WorldLayout.TryGetPlacement(activeZone, out var activePlacement)
            && !activePlacement.Interior;
        _alsuWalk.SetZonePresentation(activeZone, exteriorActive);
        return host;
    }

    private void BuildAct1NpcStaging()
    {
        var host = StageStreetPeople();
        _gulsinaNpc = _zoneInstances["house_old_pc"]
            .GetNode<Node3D>("Act1NpcPresentation/Npc_gulsina");
        _gulsinaRestYaw = ConversationRestYaw(_gulsinaNpc);

        _rinatCoreHost = host;
        _rinatHouseHost = _zoneInstances["house_old_pc"]
            .GetNode<Node3D>("Act1NpcPresentation");
        _rinatNpc = _zoneInstances["zirat_road"].GetNode<Node3D>("Act1NpcPresentation/Npc_rinat");
        _rinatNpc.Reparent(host, keepGlobalTransform: true);
        var timur = GeneratedCharacterKitDressing.Attach(host, "timur_hazrat", "TimurHazrat",
            new(-3.8f, AgentBAct1HeightField.CollisionGround(-3.8f, -19f), -19f));
        timur.Name = "Npc_timur_hazrat";
        timur.RotationDegrees = new(0, 55f, 0);
        host.SetMeta("runtimeStateOwnership",
            "RuntimeBridge; presentation projects Gulsina.warning_heard, Rinat.alerted and final knowledge");
    }

    private void UpdateAct1NpcStaging()
    {
        if (_rinatNpc is null || _gulsinaNpc is null || _runtimeBridge?.ActiveSceneId is null) return;
        var session = _runtimeBridge.SessionIdentity;
        if (session is null) return;
        if (!ReferenceEquals(_gulsinaSession, session))
        {
            _gulsinaSession = session;
            _mansurListening = false;
            if (_mansurArrival == ArrivalLook.Watching && _dominoesMansur is { } elder
                && IsInstanceValid(elder) && _conversationFacing.TryGetValue(elder, out var arrival))
            {
                arrival.Turn?.Kill();
                if (!elder.HasMeta(GeneratedCharacterKitDressing.FamilyStandingYaw))
                    elder.Rotation = new Vector3(0f, arrival.RestYaw, 0f);
                _conversationFacing[elder] = (arrival.RestYaw, false, null, 0);
            }
            _mansurArrival = ArrivalLook.Waiting;
            _arrivalTeaPending = false;
            _gulsinaWarningHeard = null;
            _gulsinaTurn?.Kill();
            if (!_gulsinaNpc.HasMeta(GeneratedCharacterKitDressing.FamilyStandingYaw))
                _gulsinaNpc.Rotation = new Vector3(0f, _gulsinaRestYaw, 0f);
            if (_runtimeBridge.IsPhotoWorldsCampaign)
            {
                if (_conversationFacing.TryGetValue(_gulsinaNpc, out var previous)) previous.Turn?.Kill();
                _conversationFacing[_gulsinaNpc] = (_gulsinaRestYaw, false, null, 0);
                _homeDialogue = _runtimeBridge.GetNodeOrNull<DialogueUi>("../DialogueUi");
                _homeAlbum = _zoneInstances["house_old_pc"].GetNodeOrNull<Node3D>("PhotoWorldForestEntryTarget");
                // The kit's role is a description ("family keeper"). Dialogue
                // speaker roles instead match the actor's stable characterId.
                _gulsinaSpeaker = _gulsinaNpc.GetMeta("characterId").AsString();
                UpdateGulsinaSpeech(_gulsinaNpc, false);
            }
        }
        if (!ReferenceEquals(_rinatSession, session))
        {
            // New Game and a successful load replace the RuntimeKernel. Clear
            // only presentation caches; RuntimeBridge remains the state owner.
            _rinatSession = session;
            _rinatStage = null;
            _rinatTension = null;
            _rinatAlerted = null;
            _rinatTurn?.Kill();
        }

        var state = _runtimeBridge.SelectRuntimeState();
        var warningHeard = state.TryGetProperty("npc", out var npcState)
            && npcState.TryGetProperty("urman.chapter1:character/gulsina", out var gulsina)
            && gulsina.TryGetProperty("warning_heard", out var warning)
            && warning.ValueKind == System.Text.Json.JsonValueKind.True;
        if (_runtimeBridge.IsPhotoWorldsCampaign)
        {
            _gulsinaAtHome = _runtimeBridge.ActiveSceneId == "urman.fullgame:scene/pw-home";
            _arrivalTeaPending = _gulsinaAtHome && _mansurArrival != ArrivalLook.Finished
                && _runtimeBridge.IsInteractionAvailable("urman.fullgame:interaction/pw-arrival-tea-talk");
            _showBookPlace = _gulsinaAtHome && _runtimeBridge.IsInteractionAvailable("urman.fullgame:interaction/pw-book-handoff");
        }
        else if (_gulsinaWarningHeard != warningHeard)
        {
            var newlyHeard = _gulsinaWarningHeard == false && warningHeard;
            _gulsinaWarningHeard = warningHeard;
            _gulsinaTurn?.Kill();
            if (!warningHeard)
            {
                _gulsinaNpc.Rotation = new Vector3(0f, _gulsinaRestYaw, 0f);
            }
            else if (newlyHeard && ActiveZoneId == "house_old_pc")
            {
                _gulsinaTurn = TurnNpcTowardsPlayer(_gulsinaNpc);
            }
        }

        var alerted = state.TryGetProperty("npc", out var people)
            && people.TryGetProperty("urman.chapter1:character/rinat", out var rinat)
            && rinat.TryGetProperty("alerted", out var alert) && alert.ValueKind == System.Text.Json.JsonValueKind.True;
        var fapVisited = state.TryGetProperty("npc", out var fapPeople)
            && fapPeople.TryGetProperty("urman.chapter1:character/naila", out var naila)
            && naila.TryGetProperty("record_access_granted", out var recordAccess)
            && recordAccess.ValueKind == System.Text.Json.JsonValueKind.True;
        var routeReached = state.TryGetProperty("knowledge", out var knowledgeState)
            && knowledgeState.TryGetProperty("urman.chapter1:knowledge/route_kara_urman_edge_hint", out var routeHint)
            && routeHint.TryGetProperty("status", out var routeStatus)
            && routeStatus.GetString() == "confirmed";

        // The route clue alone does not put him at the distant forest edge.
        // Keep the ongoing house conversation coherent, then show the same
        // ordinary person and his lamp beside the mandatory zirat route.
        var roadsideStage = alerted && routeReached
            && (ActiveZoneId != "house_old_pc" || ObservationKnown("clue_rinat_at_roadside"));
        var forestStage = roadsideStage && ActiveZoneId == "kara_urman_night";
        var houseStage = !roadsideStage && (fapVisited || alerted);
        var desiredStage = forestStage ? "forest" : roadsideStage ? "roadside" : houseStage ? "house" : "village";
        if (_rinatStage != desiredStage)
        {
            _rinatTurn?.Kill();
            var desiredHost = desiredStage == "house" ? _rinatHouseHost : _rinatCoreHost;
            if (desiredHost is null) return;

            // End street attention before handing this same actor to a story
            // scene, even if a load replaced the session partway through a turn.
            if (_conversationFacing.Remove(_rinatNpc, out var street)) street.Turn?.Kill();
            var at = desiredStage switch
            {
                "house" => StyleBenchmarkInteriorFactory.RinatAnchor,
                "forest" => RinatForestAnchor,
                "roadside" => RinatRoadsideAnchor,
                _ => RinatVillageFeet
            };
            if (desiredStage is "forest" or "roadside")
            {
                at.Y = AgentBAct1HeightField.CollisionGround(at.X, at.Z);
            }

            if (!ReferenceEquals(_rinatNpc.GetParent(), desiredHost))
            {
                _rinatNpc.Reparent(desiredHost, keepGlobalTransform: false);
            }
            _rinatNpc.Position = at;
            if (desiredStage == "village") StageVillageRinat(_rinatNpc);
            else _rinatNpc.RotationDegrees = new(0, desiredStage == "house" ? 0f : -30f, 0);
            _rinatNpc.SetMeta("anchor", at);
            _rinatNpc.SetMeta("rinatStage", desiredStage);
            _rinatStage = desiredStage;
            _rinatPresence?.ApplyStage(desiredStage);
        }

        if (_rinatAlerted != alerted)
        {
            var newlyAlerted = _rinatAlerted == false && alerted;
            _rinatAlerted = alerted;
            if (newlyAlerted && houseStage && ActiveZoneId == "house_old_pc")
                _rinatTurn = TurnNpcTowardsPlayer(_rinatNpc);
        }

        var tension = state.TryGetProperty("knowledge", out var knowledge)
            && knowledge.TryGetProperty("urman.chapter1:knowledge/clue_do_not_answer_rule", out var rule)
            && rule.GetProperty("status").GetString() == "confirmed";
        if (_rinatTension != tension)
        {
            GeneratedCharacterKitDressing.PlayClip(_rinatNpc, tension ? "Tension" : "Idle");
            _rinatTension = tension;
        }
    }

    private readonly System.Collections.Generic.Dictionary<Node3D, (float RestYaw, bool Facing, Tween? Turn, ulong RetargetAfter)>
        _conversationFacing = new();
    // Reused per-frame key snapshot: the loop below removes entries as it goes, so it
    // must iterate a copy of the keys exactly like the previous Keys.ToArray() did.
    private readonly System.Collections.Generic.List<Node3D> _conversationFacingSnapshot = new();
    private bool _conversationFacingResolved;

    private static float ConversationRestYaw(Node3D actor) =>
        actor.GetMeta(GeneratedCharacterKitDressing.FamilyStandingYaw, actor.Rotation.Y).AsSingle();

    // Cancel an in-flight turn immediately: tweens run after the room's
    // _Process and could otherwise overwrite the chair's yaw on the first frame.
    internal void StopFamilyTurn(Node3D actor)
    {
        if (_conversationFacing.TryGetValue(actor, out var entry))
        {
            entry.Turn?.Kill();
            _conversationFacing[actor] = (entry.RestYaw, false, null, 0);
        }
        if (ReferenceEquals(actor, _gulsinaNpc))
        {
            _gulsinaTurn?.Kill();
            _gulsinaTurn = null;
            _gulsinaLine = default;
            _gulsinaTalkUntil = 0;
        }
        if (ReferenceEquals(actor, _dominoesMansur))
        {
            _mansurListening = false;
            if (_mansurArrival == ArrivalLook.Watching) _mansurArrival = ArrivalLook.Finished;
        }
    }

    // The entrance is 3 m from Gulsina. Exclude the kitchen, larder and
    // the floor directly above the same point in the hall.
    internal static bool InFamilyHall(Vector3 p) =>
        p.Y is > -.25f and < BabaiHousePlan.Headroom
        && p.Z is > BabaiHousePlan.ZalBack and < BabaiHousePlan.Front
        && p.X is > BabaiHousePlan.ZalWest and < BabaiHousePlan.East
        && (p.Z < BabaiHousePlan.LobbyBack || p.X > BabaiHousePlan.LobbyEast
            || Mathf.Abs(p.X - BabaiHousePlan.LobbyAxis) < BabaiHousePlan.LobbyPassage * .5f);

    /// <summary>
    /// Presentation-only idle behaviour for the NPCs the player talks to
    /// outside the story-driven turns (Alsu, Timur, Mansur, Naila, and the
    /// school staff member): they turn to face the player who stands in
    /// conversation range and return to their rest yaw when the player walks
    /// away. In PhotoWorlds Gulsina can also indicate the family album,
    /// and Mansur listens to her from across the hall.
    /// Rinat joins only while standing in the village. His story turns stay separate.
    /// </summary>
    internal void UpdateConversationFacing()
    {
        _lifePlayer = LifePlayer();
        if (_lifePlayer is null)
        {
            return;
        }

        // The small arrival street has only its explicitly staged actor here.
        // Do not search its baked geometry for the full village cast.
        if (IsBuilt && !_conversationFacingResolved)
        {
            _conversationFacingResolved = true;
            // The visible actors are separate siblings of their hidden ray
            // targets. Turning MansurNpc/NailaNpc only rotated those colliders
            // and left the people motionless during conversation.
            foreach (var name in new[] { "Npc_alsu", "Npc_timur_hazrat", "Npc_mansur", "Npc_naila", "Npc_school_staff" })
            {
                if (FindChild(name, recursive: true, owned: false) is Node3D npc)
                {
                    _conversationFacing[npc] = (ConversationRestYaw(npc), false, null, 0);
                }
            }

            SetMeta("conversationFacingNpcCount", _conversationFacing.Count);
        }

        var playerPosition = _lifePlayer.GlobalPosition;
        var now = Time.GetTicksMsec();
        // Resolve the line before either actor turns, regardless of the order
        // in which they joined the scene. The dialogue itself is modal.
        var together = false;
        var welcomeStarted = false;
        Vector3? familySpeaker = null;
        if (_gulsinaNpc is { } gulsina && IsInstanceValid(gulsina) && _gulsinaSpeaker is { Length: > 0 })
        {
            together = _gulsinaAtHome && ActiveZoneId == "house_old_pc"
                && _runtimeBridge?.SessionIdentity is not null && gulsina.IsVisibleInTree()
                && InFamilyHall(_zoneInstances["house_old_pc"].ToLocal(playerPosition));
            var allowSpeechMotion = together && !_lifePlayer.ReducedMotion;
            var previousDialogue = _gulsinaLine.Dialogue;
            UpdateGulsinaSpeech(gulsina, allowSpeechMotion);
            if (allowSpeechMotion && _gulsinaLine.Dialogue is not null && _dominoesLayer is null
                && !_lifePlayer.SessionTransitionActive && _runtimeBridge?.IsPhotoWorldPresentationDeferred == false
                && !gulsina.IsQueuedForDeletion() && InFamilyHall(_zoneInstances["house_old_pc"].ToLocal(gulsina.GlobalPosition)))
            {
                familySpeaker = gulsina.GlobalPosition;
                // One correction when the greeting starts, even if the player
                // took a last step during the approach turn. Leave Talk alone.
                welcomeStarted = previousDialogue != _gulsinaLine.Dialogue
                    && _gulsinaLine.Dialogue == "urman.fullgame:dialogue/pw-arrival-tea"
                    && _homeDialogue?.CurrentNodeId == "home-book-request";
            }
        }
        // Same iteration contract as the previous Keys.ToArray(): a snapshot taken
        // before the loop, so removals inside it stay legal and are not revisited.
        // Only the per-frame array/LINQ allocation is gone.
        _conversationFacingSnapshot.Clear();
        foreach (var npc in _conversationFacing.Keys) _conversationFacingSnapshot.Add(npc);
        foreach (var npc in _conversationFacingSnapshot)
        {
            if (!IsInstanceValid(npc))
            {
                _conversationFacing.Remove(npc);
                continue;
            }

            if ((ReferenceEquals(npc, _gulsinaNpc) || ReferenceEquals(npc, _dominoesMansur))
                && npc.HasMeta(GeneratedCharacterKitDressing.FamilyStandingYaw)) continue;
            var entry = _conversationFacing[npc];
            if (ReferenceEquals(npc, _rinatNpc) && (!OpenVillageView || GetTree().Paused
                || _lifePlayer.ModalOpen || _lifePlayer.InIntro || _lifePlayer.VehicleControlled
                || _lifeCameraIsArrivalFlyover || _runtimeBridge?.IsPhotoWorldPresentationDeferred != false)) continue;
            if (_alsuWalk is { ControlsFacing: true } && ReferenceEquals(npc, _alsuWalk.Actor))
            {
                entry.Turn?.Kill();
                entry.Turn = null;
                entry.Facing = false;
                _conversationFacing[npc] = entry;
                continue;
            }
            var family = ReferenceEquals(npc, _gulsinaNpc);
            var greeting = family && welcomeStarted;
            var indicateBook = false;
            var focus = playerPosition;
            var distance = npc.GlobalPosition.DistanceTo(playerPosition);
            var listening = false;
            var recogniseArrival = false;
            var leavingConversation = false;
            if (family)
            {
                if (!together) distance = float.PositiveInfinity;
                else if (greeting)
                    focus = _lifePlayer.GetNodeOrNull<Camera3D>("Head/Camera3D")?.GlobalPosition ?? playerPosition;
                else if (_showBookPlace && !_lifePlayer.ModalOpen && !_lifePlayer.ReducedMotion
                    && !_lifePlayer.SessionTransitionActive && _runtimeBridge?.IsPhotoWorldPresentationDeferred == false
                    && _homeDialogue?.CurrentDialogueId is null && _dominoesLayer is null
                    && _homeAlbum is { } album && IsInstanceValid(album))
                {
                    // Keep Aidar in view. With the book directly behind her,
                    // keep the shoulder already turned towards the table rather
                    // than switching sides with every small step he takes.
                    var listener = (playerPosition - npc.GlobalPosition).Slide(Vector3.Up);
                    var book = (album.GlobalPosition - npc.GlobalPosition).Slide(Vector3.Up);
                    if (listener.LengthSquared() > .0001f && book.LengthSquared() > .0001f)
                    {
                        var angle = listener.SignedAngleTo(book, Vector3.Up);
                        if (Mathf.Abs(angle) > Mathf.DegToRad(155f) && entry.Facing)
                        {
                            var current = listener.SignedAngleTo(npc.GlobalBasis.Z.Slide(Vector3.Up), Vector3.Up);
                            if (Mathf.Abs(current) > Mathf.DegToRad(20f)) angle = Mathf.Sign(current) * Mathf.Abs(angle);
                        }
                        // Keep eye contact while the album is still across the
                        // room. As Aidar reaches the tea table, let Gulsina's
                        // existing slow turn settle toward the actual place
                        // she just indicated, instead of holding a fixed
                        // in-between stare for the whole approach.
                        var bookApproach = 1f - Mathf.SmoothStep(1.15f, 3.8f, listener.DistanceTo(book));
                        var lookWeight = Mathf.Lerp(.18f, .92f, bookApproach);
                        var limit = Mathf.DegToRad(55f);
                        focus = npc.GlobalPosition + listener.Rotated(Vector3.Up,
                            Mathf.Clamp(angle * lookWeight, -limit, limit));
                        indicateBook = true;
                    }
                }
            }
            else if (!npc.IsVisibleInTree()) continue;
            else if (ReferenceEquals(npc, _dominoesMansur))
            {
                if (familySpeaker is { } speaker && !npc.IsQueuedForDeletion()
                    && InFamilyHall(_zoneInstances["house_old_pc"].ToLocal(npc.GlobalPosition)))
                {
                    _mansurArrival = ArrivalLook.Finished;
                    // Both actors stand at fixed anchors. Turn once, even if
                    // Mansur was already looking at Aidar when she started.
                    if (_mansurListening) continue;
                    focus = speaker;
                    listening = true;
                }
                else if (_mansurArrival == ArrivalLook.Watching)
                {
                    // Hold the first glance without following every step. A
                    // close approach still owns the usual spoken greeting.
                    if (GetTree().Paused) continue;
                    if (_arrivalTeaPending && together && !_lifePlayer.ReducedMotion
                        && !_lifePlayer.SessionTransitionActive && distance is > 2.9f and < 5.3f) continue;
                    _mansurArrival = ArrivalLook.Finished;
                    if (distance <= 2.9f) entry.Facing = false;
                    else distance = float.PositiveInfinity;
                }
                else if (_mansurArrival == ArrivalLook.Waiting && _arrivalTeaPending && together
                    && distance <= 4.8f && !GetTree().Paused && !_lifePlayer.ModalOpen
                    && !_lifePlayer.ReducedMotion && !_lifePlayer.InIntro && !_lifePlayer.VehicleControlled
                    && _runtimeBridge?.IsPhotoWorldPresentationDeferred == false && _dominoesLayer is null
                    && _homeDialogue?.CurrentDialogueId is null && !npc.IsQueuedForDeletion()
                    && InFamilyHall(_zoneInstances["house_old_pc"].ToLocal(npc.GlobalPosition)))
                {
                    // The entry is already in range, but the wall of the seni
                    // hides Mansur. Save his glance for the turn into the hall.
                    if (entry.Facing || distance <= 2.9f)
                        _mansurArrival = ArrivalLook.Finished;
                    else if (CurrentLifeCamera() is { } camera && _lifePlayer.IsAncestorOf(camera)
                        && _zoneInstances["house_old_pc"].ToLocal(camera.GlobalPosition).Z < BabaiHousePlan.LobbyBack
                        && camera.IsPositionInFrustum(npc.GlobalPosition + Vector3.Up * 1.55f))
                    {
                        recogniseArrival = true;
                        _mansurArrival = ArrivalLook.Watching;
                    }
                }
                leavingConversation = _mansurListening && !listening;
                _mansurListening = listening;
            }
            if (recogniseArrival || listening || ((!entry.Facing || leavingConversation || greeting) && distance <= (family ? 3.25f : 2.9f)))
            {
                entry.Turn?.Kill();
                entry.Turn = TurnNpcTowards(npc, focus, indicateBook, greeting || recogniseArrival);
                entry.Facing = true;
                entry.RetargetAfter = now + 730;
                _conversationFacing[npc] = entry;
                npc.SetMeta("conversationFacing", listening ? "towards-gulsina" : "towards-player");
                RecordConversationTurn(npc, recogniseArrival ? "family-arrival" : greeting ? "family-welcome" : listening ? "family-speaking"
                    : leavingConversation ? "family-finished" : "entered-range");
                if (!family && !recogniseArrival && !listening && !leavingConversation) GreetOnApproach(npc, now);
            }
            else if (entry.Facing && (leavingConversation || distance >= 3.9f))
            {
                entry.Turn?.Kill();
                var back = CreateTween();
                back.SetTrans(Tween.TransitionType.Sine);
                back.SetEase(Tween.EaseType.Out);
                var rest = npc.Rotation.Y + Mathf.AngleDifference(npc.Rotation.Y, entry.RestYaw);
                back.TweenProperty(npc, "rotation:y", rest, .55f);
                entry.Turn = back;
                entry.Facing = false;
                _conversationFacing[npc] = entry;
                npc.SetMeta("conversationFacing", "rest");
                RecordConversationTurn(npc, "left-range");
            }
            else if (entry.Facing && now >= entry.RetargetAfter
                && (entry.Turn is null || !IsInstanceValid(entry.Turn) || !entry.Turn.IsRunning()))
            {
                // Keep the existing ground origin, foot rig and short yaw
                // tween. A person walking around a speaker changes the target,
                // while a still listener or a small shift does not restart it.
                var direction = npc.GetParent<Node3D>().ToLocal(focus) - npc.Position;
                direction.Y = 0f;
                if (direction.LengthSquared() <= .0001f
                    || Mathf.Abs(Mathf.AngleDifference(npc.Rotation.Y,
                        Mathf.Atan2(direction.X, direction.Z))) <= Mathf.DegToRad(18f)) continue;
                entry.Turn = TurnNpcTowards(npc, focus, indicateBook);
                // Longer gestures must also finish before another retarget.
                entry.RetargetAfter = now + 730;
                _conversationFacing[npc] = entry;
                RecordConversationTurn(npc, "observer-moved");
            }
        }
    }

    private void UpdateGulsinaSpeech(Node3D actor, bool together)
    {
        if (_runtimeBridge is not { } bridge || actor.HasMeta(GeneratedCharacterKitDressing.FamilyStandingYaw)) return;
        if (together && _homeDialogue is { } ui && IsInstanceValid(ui)
            && ui.CurrentDialogueId is { } dialogue && ui.SpokenLine is { } text
            && ui.CurrentSpeakerRole == _gulsinaSpeaker)
        {
            if (_gulsinaLine != (dialogue, text))
            {
                _gulsinaLine = (dialogue, text);
                // Let the gesture settle while Aidar considers a reply, even
                // when the same caption stays on screen for a long time.
                var worried = dialogue == RuntimeBridge.FamilyReturnDialogue && ui.CurrentNodeId == "water-return-account"
                    && bridge.MentionedRiverWoman;
                if ((!worried && _gulsinaTalkUntil > 0)
                    || GeneratedCharacterKitDressing.PlayClip(actor, worried ? "Tension" : "Talk", .16))
                    _gulsinaTalkUntil = bridge.PlayTimeSeconds + Math.Clamp(.9 + text.Length * .055, 1.5, 6);
            }
            if (_gulsinaTalkUntil > bridge.PlayTimeSeconds) return;
        }
        else _gulsinaLine = default;
        if (_gulsinaTalkUntil <= 0) return;
        GeneratedCharacterKitDressing.PlayClip(actor, "Idle", .2);
        _gulsinaTalkUntil = 0;
    }

    private static void RecordConversationTurn(Node3D npc, string reason)
    {
        npc.SetMeta("conversationTurnCount", npc.GetMeta("conversationTurnCount", 0L).AsInt64() + 1);
        npc.SetMeta("conversationTurnReason", reason);
    }

    private Tween? TurnNpcTowardsPlayer(Node3D npc) =>
        LifePlayer() is { } player ? TurnNpcTowards(npc, player.GlobalPosition) : null;

    private Tween? TurnNpcTowards(Node3D npc, Vector3 focus, bool indicateBook = false, bool greeting = false)
    {
        var toPlayer = npc.GetParent<Node3D>().ToLocal(focus) - npc.Position;
        toPlayer.Y = 0f;
        if (toPlayer.LengthSquared() <= .0001f) return null;
        var yaw = npc.Rotation.Y + Mathf.AngleDifference(npc.Rotation.Y, Mathf.DegToRad(DirectionYaw(toPlayer)));
        var turn = CreateTween();
        turn.SetTrans(Tween.TransitionType.Sine);
        turn.SetEase(indicateBook || greeting ? Tween.EaseType.InOut : Tween.EaseType.Out);
        var duration = ReferenceEquals(npc, _gulsinaNpc) && _gulsinaAtHome
            ? Mathf.Clamp(Mathf.Abs(yaw - npc.Rotation.Y) * .34f, .48f, .95f) : .48f;
        if (greeting && ReferenceEquals(npc, _dominoesMansur))
        {
            var limit = Mathf.DegToRad(65f);
            yaw = npc.Rotation.Y + Mathf.Clamp(yaw - npc.Rotation.Y, -limit, limit);
            duration = .82f;
        }
        if (indicateBook) duration = Mathf.Max(duration, .82f);
        turn.TweenProperty(npc, "rotation:y", yaw, duration);
        return turn;
    }
    private void UpdateOrdinaryNpcNightPresence(bool night)
    {
        // Before the staging job reparents the actors, the village still
        // owns Alsu. Afterwards her walk controller follows the same actor.
        var alsu = _alsuWalk?.Actor;
        if (alsu is null && _zoneInstances.TryGetValue("village_day", out var village))
            alsu = village.GetNodeOrNull<Node3D>("Act1NpcPresentation/Npc_alsu");
        if (alsu is not null && IsInstanceValid(alsu))
        {
            alsu.Visible = !night;
            alsu.SetMeta("nightPresence", night ? "indoors" : "daytime-street-route");
        }
        _alsuWalk?.SetZonePresentation(ActiveZoneId, FacilityExteriorActive && !night);
        if (_rinatNpc is not null)
            _rinatNpc.Visible = !night || _rinatStage is "forest" or "roadside" or "house";
        // Rinat's authored roadside/forest meeting stays with UpdateAct1NpcStaging.
        // Outdoor greetings must not come from an empty night street.
        if (night)
            foreach (var target in FindDescendants<InteractionTarget>(_zoneInstances["village_day"]))
                if (target.Name == "AlsuNpc" || _rinatStage is null or "village" && target.Name == "RinatNpc") target.CollisionLayer = 0;
    }

}
