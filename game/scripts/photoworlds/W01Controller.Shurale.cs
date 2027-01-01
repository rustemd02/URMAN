using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class W01Controller
{
    private const string ShuraleScenePath = "res://assets/photoworlds/shurale/shurale_v1.glb";
    private const string ShuraleRootedShootScenePath = "res://assets/photoworlds/shurale/shurale_rooted_work_shoot_v1.glb";
    private const string ShuraleWorkAudioPath = "res://assets/audio/act1/sound_mood/forest_branch.wav";
    private const string ShuraleInteractionId = "urman.fullgame:interaction/pw-forest-shurale";
    private const string ShuraleDialogueId = "urman.fullgame:dialogue/pw-forest-shurale-d06";
    private const string ShuralePrompt = "Окликнуть незнакомца";
    private const string ShuraleInstructionsFactId = "forest_shurale_instructions_heard";
    private const string ShuraleEncounterFactId = "forest_encounter_resolved";
    private const string ShuraleSpeakerRole = "shurale";
    private const string ShuraleAnchorPath = "Anchors/F14/ShuraleRoot";
    private const float ShuraleNoticeDistance = 5f;
    private const float ShuraleAttentionReleaseDistance = 7f;
    private const double ShuraleNoticeHoldSeconds = 0.9;
    private const float ShuraleHeadGazeInfluence = 0.58f;
    private const float ShuraleNeckGazeInfluence = 0.22f;

    private enum ShuraleAnimationPhase
    {
        Resting,
        Noticing,
        Gesturing,
        Speaking,
        Yielding
    }

    private Node3D? _shuraleRoot;
    private Marker3D? _shuraleAnchor;
    private MeshInstance3D? _shuraleLod0;
    private MeshInstance3D? _shuraleLod1;
    private Node3D? _shuraleWorkBranch;
    private StaticBody3D? _shuraleContact;
    private InteractionTarget? _shuraleTarget;
    private AnimationPlayer? _shuraleAnimation;
    private Node3D? _shuraleGazeTarget;
    private Camera3D? _shuraleView;
    private FirstPersonController? _shuraleViewer;
    private LookAtModifier3D? _shuraleHeadGaze;
    private LookAtModifier3D? _shuraleNeckGaze;
    private object? _shuraleSessionIdentity;
    private bool _shuraleProjectionInitialized;
    private bool _shuraleWasVisible;
    private bool _shuraleInstructionsHeard;
    private bool _shuraleEncounterResolved;
    private bool _shuraleApproachTriggered;
    private double _shuraleLookSeconds = -1;
    private bool _shuraleTwigReleased;
    private CpuParticles3D? _shuralePowder;
    private string? _shuraleCurrentAnimation;
    private string? _shuraleActiveDialogueId;
    private string? _shuraleActiveDialogueNodeId;
    private ShuraleAnimationPhase _shuraleAnimationPhase;
    private readonly RandomNumberGenerator _shuraleWorkAudioRandom = new();
    private WorldFoleyPlayer? _shuraleWorkFoley;
    private bool _shuraleBoughCuePlayed;
    private double _shuralePreviousWorkAudioPhase = -1;
    private int _shuraleWorkCyclesUntilAudio;
    private double _shuraleNoticeHoldRemaining;
    private double _shuraleHelpGazeRemaining;

    private static Color F14ContactColor(float strength) => new(.010f, .016f, .027f, .74f * strength);

    private static StandardMaterial3D F14ContactMaterial() => new()
    {
        AlbedoTexture = SoftDot(), AlbedoColor = F14ContactColor(1f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };

    private void BuildShuralePresentation()
    {
        if (_shuraleRoot is { } existing && GodotObject.IsInstanceValid(existing)) return;

        _shuraleWorkAudioRandom.Randomize();
        _shuraleAnchor = GetNode<Marker3D>(ShuraleAnchorPath);
        var root = LoadScene(ShuraleScenePath).Instantiate<Node3D>();
        root.Name = "W01Shurale_PhysicalInstance";
        root.Visible = false;
        AddChild(root);
        root.GlobalTransform = _shuraleAnchor.GlobalTransform;

        // The F14 terrain is flat. Both soles stay planted throughout the
        // encounter clips, so the two LODs can share the same contact patches.
        var imprint = new PlaneMesh { Size = new Vector2(.39f, .63f), Material = F14ContactMaterial() };
        foreach (var x in new[] { -.29f, .29f })
            root.AddChild(new MeshInstance3D
            {
                Name = x < 0f ? "LeftFootShade" : "RightFootShade",
                Mesh = imprint, Position = new Vector3(x, .004f, -.035f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });

        // The shoot mesh is authored in F14 space; it joins the fixed root
        // to the left-supported work branch without adding an interaction collider.
        var rootedShoot = LoadScene(ShuraleRootedShootScenePath).Instantiate<Node3D>();
        rootedShoot.Name = "ShuraleRootedWorkShoot";
        root.AddChild(rootedShoot);
        rootedShoot.GlobalTransform = GetNode<Marker3D>("Anchors/F14").GlobalTransform;

        _shuraleLod0 = RequireDescendant<MeshInstance3D>(root, "ShuraleBody_LOD0");
        _shuraleLod1 = RequireDescendant<MeshInstance3D>(root, "ShuraleBody_LOD1");
        ConfigureShuraleLod(_shuraleLod0, _shuraleLod1);
        const uint snowBounce = 1u << 14;
        _shuraleLod0.Layers |= snowBounce;
        _shuraleLod1.Layers |= snowBounce;
        root.AddChild(new OmniLight3D
        {
            Name = "SnowBounce", Position = new(-.65f, 2.30f, -1.65f),
            LightColor = new("ffe4bd"), LightEnergy = 2f, LightSpecular = .16f,
            LightCullMask = snowBounce, OmniRange = 3.2f, OmniAttenuation = 1.35f
        });
        root.AddChild(new OmniLight3D
        {
            Name = "ClearingRim", Position = new(1.30f, 2.16f, .53f),
            LightColor = new("c7e0ff"), LightEnergy = 1.05f, LightSpecular = .32f,
            LightCullMask = snowBounce, OmniRange = 3.45f, OmniAttenuation = 1.1f
        });
        if (_bagRoot is { } bag)
            foreach (var mesh in Descendants<MeshInstance3D>(bag)) mesh.Layers |= snowBounce;
        _shuraleWorkBranch = RequireDescendant<Node3D>(root, "ShuraleWorkBranch");

        // Local projection keeps the grain fixed in the hand.
        var shootBark = PainterlyMaterialLibrary.ForLocalWoodPiece("c6ab90", Vector3.Zero, "bark_pine", sheltered: true);
        void DressWood(Node3D part, bool oldRoot = false)
        {
            var bark = oldRoot
                ? PainterlyMaterialLibrary.ForLocalWoodPiece("b2afa8", Vector3.Zero, "wood_bark", sheltered: false)
                : shootBark;
            foreach (var mesh in Descendants<MeshInstance3D>(part))
                if (mesh.Mesh is { } wood)
                {
                    mesh.Layers |= snowBounce;
                    var finish = PainterlyMaterialLibrary.PreserveSourceCulling(bark, wood.SurfaceGetMaterial(0));
                    if (oldRoot)
                    {
                        // Keep XYZ so the grain follows the root along Z and rises up the fork.
                        var exposed = (ShaderMaterial)finish.Duplicate();
                        exposed.SetShaderParameter("local_floor_texture", true);
                        exposed.SetShaderParameter("upright_texture", true);
                        exposed.SetShaderParameter("texture_scale", new Vector2(1.20f, .74f));
                        exposed.SetShaderParameter("texture_strength", 1.08f);
                        exposed.SetShaderParameter("proc_relief_freq", new Vector2(15f, 5f));
                        exposed.SetShaderParameter("snow_coverage", VillageSeason.Winter ? .60f : 0f);
                        exposed.SetShaderParameter("snow_settle_band", new Vector2(.58f, .88f));
                        finish = exposed;
                    }
                    mesh.MaterialOverride = finish;
                }
        }
        if (_f14OldRootSupportVisual is { } fork) DressWood(fork, oldRoot: true);
        DressWood(rootedShoot);
        DressWood(_shuraleWorkBranch);

        var skeleton = _shuraleLod0.GetNodeOrNull<Skeleton3D>(_shuraleLod0.Skeleton)
            ?? throw new InvalidOperationException("W01 Shurale LOD0 is missing its imported Skeleton3D.");
        // Godot replaces glTF bone-name colons with underscores during import.
        var headBone = FindShuraleBone(skeleton, "head", "mixamorig_Head");
        var neckBone = FindShuraleBone(skeleton, "neck_01", "mixamorig_Neck");
        if (headBone < 0)
            throw new InvalidOperationException("W01 Shurale rig is missing head or mixamorig_Head.");
        _shuraleGazeTarget = new Node3D { Name = "W01Shurale_GazeTarget" };
        root.AddChild(_shuraleGazeTarget);
        _shuraleGazeTarget.GlobalPosition = root.GlobalPosition + Vector3.Up * 1.9f
            + root.GlobalBasis * Vector3.Forward * 2f;
        if (neckBone >= 0)
            _shuraleNeckGaze = AddShuraleLookModifier(
                root, skeleton, neckBone, _shuraleGazeTarget, "W01Shurale_NeckGaze", 15f, 8f);
        _shuraleHeadGaze = AddShuraleLookModifier(
            root, skeleton, headBone, _shuraleGazeTarget, "W01Shurale_HeadGaze", 24f, 12f);

        var animation = Descendants<AnimationPlayer>(root).FirstOrDefault()
            ?? throw new InvalidOperationException("W01 Shurale asset is missing its imported AnimationPlayer.");
        foreach (var clip in new[] { "work", "noticed", "gesture", "speak", "yield", "step", "idle" })
        {
            if (!animation.HasAnimation(clip))
                throw new InvalidOperationException($"W01 Shurale asset is missing animation: {clip}");

            animation.GetAnimation(clip).LoopMode = clip is "work" or "idle"
                ? Animation.LoopModeEnum.Linear
                : Animation.LoopModeEnum.None;
        }

        var contact = new StaticBody3D
        {
            Name = "W01Shurale_PhysicalContact",
            CollisionLayer = 0u,
            CollisionMask = 0u,
            Position = new Vector3(0f, 1.175f, 0f)
        };
        contact.AddChild(new CollisionShape3D
        {
            Name = "W01Shurale_BodyCapsule",
            Shape = new CapsuleShape3D { Radius = .21f, Height = 2.35f }
        });
        // Keep the original walking clearance at the feet. At waist height
        // the wider capsule hid the bag behind empty air beside his hip.
        contact.AddChild(new CollisionShape3D
        {
            Name = "W01Shurale_Footing",
            Position = Vector3.Down * .725f,
            Shape = new CapsuleShape3D { Radius = .30f, Height = .90f }
        });
        root.AddChild(contact);

        var target = new InteractionTarget
        {
            Name = "W01Shurale_InteractionTarget",
            InteractionId = ShuraleInteractionId,
            DialogueId = ShuraleDialogueId,
            Prompt = ShuralePrompt,
            CollisionLayer = 4u,
            CollisionMask = 0u,
            Position = new Vector3(0f, 1.95f, 0f)
        };
        target.ConfigureRayOnly();
        target.PresentationGate = () =>
        {
            if (_forestFieldPrintDispatching || !IsShuraleInteractionGateOpen()) return false;
            if (_shuraleQuestionPending || !IsForestFieldPrintActionPending()) return true;
            // Only a cropped view of the speaker offers his answer again.
            // The empty snag remains a photo target, never a dialogue target.
            var framed = CanCaptureForestFieldPrint(target, out var cropped);
            target.Prompt = cropped ? ShuraleRepeatPrompt : ForestFieldPrintPrompt;
            return framed || cropped;
        };
        target.AfterDispatch = () => Task.FromResult(IsShuraleInteractionGateOpen());
        target.PresentationRepeatAvailable = CanRepeatShuraleResponse;
        target.PresentationRepeat = () =>
        {
            if (_forestFieldPrintDispatching || !CanRepeatShuraleResponse() || !IsShuraleInteractionGateOpen()) return;
            if (_bridge is not { } current) return;
            if (_shuraleQuestionPending || current.HasForestFieldPrint
                || (!CanCaptureForestFieldPrint(target, out var cropped) && cropped))
                GetShuraleDialogueUi()?.AskShuraleAboutPrint(current);
            else BeginForestFieldPrintCapture(target);
        };
        target.AddChild(new CollisionShape3D
        {
            Name = "W01Shurale_InteractionRayShape",
            // The player's interaction ray also sees the layer-2 body capsule.
            // Cover the visible upper torso and face, extending just beyond
            // that body's upper cross-section from every approach direction.
            Shape = new CapsuleShape3D { Radius = 0.36f, Height = 1.3f }
        });
        root.AddChild(target);
        target.SetPresentationEnabled(false);

        _shuraleRoot = root;
        _shuraleContact = contact;
        _shuraleTarget = target;
        _shuraleAnimation = animation;
        animation.AnimationFinished += OnShuraleAnimationFinished;
        SetShuraleWorkBranchVisible(false);
    }

    private void ProcessShuralePresentation(double delta)
    {
        if (_shuraleRoot is not { } root || !GodotObject.IsInstanceValid(root)
            || !root.Visible)
            return;

        var bridge = _bridge;
        var projection = bridge is { } currentBridge && GodotObject.IsInstanceValid(currentBridge)
            ? currentBridge.CurrentW01BranchProjection()
            : null;
        if (projection is not { ActiveSceneId: ForestSceneId } current
            || !ReferenceEquals(current.SessionIdentity, _shuraleSessionIdentity))
        {
            _shuraleLookSeconds = -1;
            EndShuraleView();
            ResetShuraleGaze();
            return;
        }

        ProcessShuraleDialogueAnimation();
        ProcessShuraleNoticeHold(delta);
        ProcessShuraleGaze(delta, root);
        if (_shuraleInstructionsHeard || _shuraleEncounterResolved)
            return;

        if (GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !GodotObject.IsInstanceValid(player)
            || GetTree().Paused || player.SessionTransitionActive || player.ModalOpen
            || player.VehicleControlled || player.IsClimbingLadder
            || _shuraleActiveDialogueId is not null || GetShuraleDialogueUi() is { IsOpen: true }
            || !player.IsOnFloor())
        {
            if (_shuraleLookSeconds > 0) _shuraleLookSeconds = 0;
            return;
        }

        var distance = new Vector2(
            player.GlobalPosition.X - root.GlobalPosition.X,
            player.GlobalPosition.Z - root.GlobalPosition.Z).Length();
        if (_shuraleApproachTriggered)
        {
            if (distance > ShuraleAttentionReleaseDistance)
            {
                _shuraleApproachTriggered = false;
                _shuraleNoticeHoldRemaining = 0;
                _shuraleLookSeconds = 0;
                SetShuraleRestPose(instructionsHeard: false, encounterResolved: false);
            }

            return;
        }

        if (distance > ShuraleNoticeDistance)
        {
            _shuraleLookSeconds = 0;
            return;
        }

        if (player.GetNodeOrNull<Camera3D>("Head/Camera3D") is not { Current: true } camera
            || camera != GetViewport().GetCamera3D() || ShuraleModalOpen()) return;
        var face = root.ToGlobal(new(0f, 2.08f, 0f));
        var eye = camera.GlobalPosition;
        if (-camera.GlobalBasis.Z.Dot((face - eye).Normalized()) < .82f
            || !camera.IsPositionInFrustum(face)
            || _shuraleWorkBranch is not MeshInstance3D branch
            || !camera.IsPositionInFrustum(branch.ToGlobal(branch.GetAabb().GetCenter())))
        {
            _shuraleLookSeconds = 0;
            return;
        }

        // A saved view already on his face is not a new approach. Wait for
        // a real step or a fresh look, and ignore a single long loading frame.
        if (_shuraleLookSeconds < 0 && new Vector2(player.Velocity.X, player.Velocity.Z).LengthSquared() < .04f) return;
        _shuraleLookSeconds = Math.Max(0, _shuraleLookSeconds) + Math.Clamp(delta, 0, .06);
        if (_shuraleLookSeconds < .16) return;
        _shuraleLookSeconds = 0;
        if (_shuraleContact is not { } body || FirstCollisionShape(body) is not { } shape) return;
        if (!_forestObservationRayExclusions.Contains(player.GetRid()))
        {
            _forestObservationRayExclusions.Clear();
            _forestObservationRayExclusions.Add(player.GetRid());
        }
        if (ForestLandmarkFramedAndVisible(camera, eye, face, shape, body, GetWorld3D().DirectSpaceState))
            BeginShuraleApproach();
    }

    private void ProcessShuraleDialogueAnimation()
    {
        var dialogueUi = GetShuraleDialogueUi();
        var dialogueId = dialogueUi?.CurrentDialogueId;
        if (dialogueId == ShuraleDialogueId || dialogueId == BagDialogueId)
        {
            _shuraleNoticeHoldRemaining = 0;
            if (dialogueId == ShuraleDialogueId) _shuraleApproachTriggered = _shuraleTwigReleased = true;
            var dialogueChanged = _shuraleActiveDialogueId != dialogueId;
            var nodeChanged = _shuraleActiveDialogueNodeId != dialogueUi?.CurrentNodeId;
            _shuraleActiveDialogueId = dialogueId;
            _shuraleActiveDialogueNodeId = dialogueUi?.CurrentNodeId;
            if (dialogueChanged || nodeChanged) FrameShuraleReply();
            // The live release already started the open-palm gesture. Let it
            // finish and hold through the first line without replaying it on a revisit.
            if (dialogueId == BagDialogueId && _shuraleActiveDialogueNodeId == "d07-01"
                && _shuraleCurrentAnimation == "yield" && !_accessibility.ReducedMotion)
                return;

            var staticPose = dialogueId == ShuraleDialogueId ? "gesture" : "yield";
            if (_accessibility.ReducedMotion || dialogueUi?.CurrentSpeakerRole != ShuraleSpeakerRole)
            {
                if (_shuraleCurrentAnimation != staticPose || _shuraleAnimationPhase != ShuraleAnimationPhase.Resting)
                    SetShuraleTerminalPose(staticPose);
            }
            else if (dialogueChanged || nodeChanged || _shuraleCurrentAnimation != "speak")
            {
                PlayShuraleClip("speak", ShuraleAnimationPhase.Speaking);
            }

            return;
        }

        if (_shuraleActiveDialogueId is { } endedDialogueId)
        {
            // Open() assigns the dialogue before its first node finishes loading.
            // Keep the current response pose until the UI can identify that node.
            if (dialogueUi is { IsOpen: true } && dialogueId is null) return;

            EndShuraleView();
            _shuraleActiveDialogueId = null;
            _shuraleActiveDialogueNodeId = null;
            if (endedDialogueId == ShuraleDialogueId)
            {
                SetShuraleTerminalPose("gesture");
                return;
            }

            if (endedDialogueId == BagDialogueId)
            {
                RefreshForestFieldPrintTarget();
                SetShuraleRestPose(_shuraleInstructionsHeard, _shuraleEncounterResolved);
                return;
            }
        }

        if (!_shuraleEncounterResolved) return;

        if (ShouldHoldShuraleYieldForD07())
        {
            if (_shuraleCurrentAnimation != "yield")
            {
                if (_accessibility.ReducedMotion) SetShuraleTerminalPose("yield");
                else PlayShuraleClip("yield", ShuraleAnimationPhase.Yielding);
            }

            return;
        }

        if (_shuraleCurrentAnimation != "work")
            SetShuraleRestPose(_shuraleInstructionsHeard, encounterResolved: true);
    }

    private void FrameShuraleReply()
    {
        if (_shuraleRoot is not { } root) return;
        if (_shuraleView is null)
        {
            if (GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
                || player.OpenReplyView(root, 2.4f) is not { } shot) return;
            _shuraleViewer = player;
            _shuraleView = shot;
        }

        // The gesture and the confession are cuts on the actual spoken lines.
        // No timer, input lock or change to the player's view transform.
        var view = _shuraleView;
        if (_shuraleActiveDialogueNodeId == "d06-03" && _bagSnagContact is { } snag)
        {
            view.Position = new(1.13f, 1.30f, .055f);
            view.Fov = 46;
            view.LookAt(snag.GlobalPosition + Vector3.Down * .07f);
        }
        else if (_shuraleActiveDialogueNodeId == "d07-03")
        {
            // Keep the left side clear for the three men in the family print.
            view.Position = new(-1.14f, 1.91f, -1.80f);
            view.Fov = 33;
            view.LookAt(root.ToGlobal(new(.42f, 1.89f, -.32f)));
        }
        else
        {
            var palm = _shuraleActiveDialogueNodeId == "d07-01" && _shuraleCurrentAnimation == "yield";
            view.Position = new(-1.35f, 1.91f, -1.34f);
            view.Fov = palm ? 46 : 44;
            view.LookAt(root.ToGlobal(new(-.10f, palm ? 1.74f : 1.78f, -.10f)));
        }
    }

    private void EndShuraleView()
    {
        if (_shuraleViewer is { } player && IsInstanceValid(player))
            player.CloseReplyView(_shuraleView);
        else if (IsInstanceValid(_shuraleView)) _shuraleView!.QueueFree();
        _shuraleView = null;
        _shuraleViewer = null;
    }

    private DialogueUi? GetShuraleDialogueUi() =>
        GetTree().GetFirstNodeInGroup("dialogue_ui") is DialogueUi dialogueUi
        && GodotObject.IsInstanceValid(dialogueUi)
            ? dialogueUi
            : null;

    private bool ShouldHoldShuraleYieldForD07()
    {
        var session = _shuraleSessionIdentity;
        if (session is not null
            && ((_bagActionPhase == BagActionPhase.Committing
                 && ReferenceEquals(_bagActionSession, session)
                 && _bagActionSceneId == ForestSceneId)
                || (_bagPendingDialogueSession is { } pendingSession
                    && ReferenceEquals(pendingSession, session)
                    && _bagPendingDialogueSceneId == ForestSceneId)))
            return true;

        var dialogueUi = GetShuraleDialogueUi();
        var dialogueId = dialogueUi?.CurrentDialogueId;
        return dialogueId == BagDialogueId
            || dialogueUi is { IsOpen: true } && dialogueId is null;
    }

    private void ApplyShuraleProjection()
    {
        if (_shuraleRoot is not { } root || !GodotObject.IsInstanceValid(root)
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge))
            return;

        var projection = bridge.CurrentW01BranchProjection();
        if (projection is null)
        {
            HideShuralePresentation();
            return;
        }

        if (!ReferenceEquals(_shuraleSessionIdentity, projection.SessionIdentity))
        {
            ResetShuraleSession(projection.SessionIdentity);
        }

        var inForest = projection.ActiveSceneId == ForestSceneId;
        if (!inForest)
        {
            _shuraleInstructionsHeard = bridge.PhotoWorldFactObserved(ShuraleInstructionsFactId);
            _shuraleEncounterResolved = bridge.PhotoWorldFactObserved(ShuraleEncounterFactId);
            _shuraleProjectionInitialized = true;
            HideShuralePresentation();
            return;
        }

        var instructionsHeard = bridge.PhotoWorldFactObserved(ShuraleInstructionsFactId);
        var encounterResolved = bridge.PhotoWorldFactObserved(ShuraleEncounterFactId);
        if (!_shuraleProjectionInitialized)
        {
            _shuraleInstructionsHeard = instructionsHeard;
            _shuraleEncounterResolved = encounterResolved;
            _shuraleProjectionInitialized = true;
            _shuraleApproachTriggered = instructionsHeard || encounterResolved;
            _shuraleLookSeconds = -1;
            SetShuraleRestPose(instructionsHeard, encounterResolved);
        }
        else if (!_shuraleWasVisible)
        {
            _shuraleInstructionsHeard = instructionsHeard;
            _shuraleEncounterResolved = encounterResolved;
            _shuraleApproachTriggered |= instructionsHeard || encounterResolved;
            _shuraleLookSeconds = -1;
            SetShuraleRestPose(instructionsHeard, encounterResolved);
        }
        else if (encounterResolved && !_shuraleEncounterResolved)
        {
            _shuraleEncounterResolved = true;
            // Only a live release earns this look. Loading a placed bag or
            // asking the question again must not replay the acknowledgement.
            _shuraleHelpGazeRemaining = _accessibility.ReducedMotion ? 0 : 2.45;
            _shuraleInstructionsHeard = instructionsHeard;
            _shuraleApproachTriggered = true;
            _shuraleLookSeconds = -1;
            _shuraleNoticeHoldRemaining = 0;
            SetShuraleRestPose(instructionsHeard, encounterResolved: true);
        }
        else if (instructionsHeard && !_shuraleInstructionsHeard)
        {
            _shuraleInstructionsHeard = true;
            _shuraleApproachTriggered = true;
            _shuraleLookSeconds = -1;
            _shuraleNoticeHoldRemaining = 0;
            if (GetShuraleDialogueUi()?.CurrentDialogueId != ShuraleDialogueId)
                SetShuraleTerminalPose("gesture");
        }

        root.Visible = true;
        SetShuraleWorkBranchVisible(true);
        _shuraleTarget!.SetPresentationEnabled(true);
        SetCollisionLayer(_shuraleContact, 2u);
        _shuraleWasVisible = true;
    }

    private void ApplyShuraleAccessibilitySettings(AccessibilitySettingsSnapshot settings, bool wasReducedMotion)
    {
        if (_shuraleRoot is not { Visible: true } root || !GodotObject.IsInstanceValid(root)) return;

        if (settings.ReducedMotion)
        {
            _shuraleNoticeHoldRemaining = 0;
            ResetShuraleGaze();
        }

        if (!settings.ReducedMotion)
        {
            if (!wasReducedMotion) return;
            // Resume only on the live on→off transition. An unrelated settings
            // refresh must not restart a response or replay a completed notice.
            _shuraleActiveDialogueId = null;
            _shuraleActiveDialogueNodeId = null;
            var activeDialogue = GetShuraleDialogueUi()?.CurrentDialogueId;
            if (activeDialogue == ShuraleDialogueId || activeDialogue == BagDialogueId)
                ProcessShuraleDialogueAnimation();
            else if (_shuraleApproachTriggered && !_shuraleInstructionsHeard && !_shuraleEncounterResolved)
                SetShuraleTerminalPose("gesture");
            else
                SetShuraleRestPose(_shuraleInstructionsHeard, _shuraleEncounterResolved);
            return;
        }

        var dialogueId = GetShuraleDialogueUi()?.CurrentDialogueId;
        if (dialogueId == ShuraleDialogueId)
            SetShuraleTerminalPose("gesture");
        else if (dialogueId == BagDialogueId)
            SetShuraleTerminalPose("yield");
        else if (_shuraleEncounterResolved)
            SetShuraleTerminalPose(ShouldHoldShuraleYieldForD07() ? "yield" : "work");
        else if (_shuraleInstructionsHeard || _shuraleAnimationPhase is
                 ShuraleAnimationPhase.Noticing or ShuraleAnimationPhase.Gesturing or ShuraleAnimationPhase.Speaking)
            SetShuraleTerminalPose("gesture");
    }

    private void ExitShuralePresentation()
    {
        EndShuraleView();
        CancelShuraleWorkAudio();
        _shuraleWorkAudioRandom.Dispose();
        if (_shuraleAnimation is { } animation && GodotObject.IsInstanceValid(animation))
        {
            animation.AnimationFinished -= OnShuraleAnimationFinished;
            animation.Stop();
        }

        ResetShuraleGaze();
        _shuraleRoot = null;
        _shuraleAnchor = null;
        _shuraleLod0 = null;
        _shuraleLod1 = null;
        _shuraleWorkBranch = null;
        _shuraleContact = null;
        _shuraleTarget = null;
        _shuraleAnimation = null;
        _shuraleGazeTarget = null;
        _shuraleHeadGaze = null;
        _shuraleNeckGaze = null;
        _shuraleSessionIdentity = null;
        _shuraleProjectionInitialized = false;
        _shuraleWasVisible = false;
        _shuraleInstructionsHeard = false;
        _shuraleEncounterResolved = false;
        _shuraleApproachTriggered = false;
        _shuraleLookSeconds = -1;
        _shuraleNoticeHoldRemaining = 0;
        _shuraleCurrentAnimation = null;
        _shuraleActiveDialogueId = null;
        _shuraleActiveDialogueNodeId = null;
        _shuraleAnimationPhase = ShuraleAnimationPhase.Resting;
    }

    private void ResetShuraleSession(object sessionIdentity)
    {
        EndShuraleView();
        StopShuraleClip();
        ResetShuraleGaze();
        _shuraleSessionIdentity = sessionIdentity;
        _shuraleBoughCuePlayed = false;
        _shuraleProjectionInitialized = false;
        _shuraleWasVisible = false;
        _shuraleInstructionsHeard = false;
        _shuraleEncounterResolved = false;
        _shuraleApproachTriggered = false;
        _shuraleLookSeconds = -1;
        _shuraleTwigReleased = false;
        _shuraleNoticeHoldRemaining = 0;
        _shuraleActiveDialogueId = null;
        _shuraleActiveDialogueNodeId = null;
    }

    private void HideShuralePresentation()
    {
        EndShuraleView();
        if (_shuraleRoot is { } root && GodotObject.IsInstanceValid(root)) root.Visible = false;
        ResetShuraleGaze();
        _shuraleTarget?.SetPresentationEnabled(false);
        SetCollisionLayer(_shuraleContact, 0u);
        StopShuraleClip();
        _shuraleWasVisible = false;
        _shuraleApproachTriggered = false;
        _shuraleLookSeconds = -1;
        _shuraleNoticeHoldRemaining = 0;
        _shuraleActiveDialogueId = null;
        _shuraleActiveDialogueNodeId = null;
        SetShuraleWorkBranchVisible(false);
    }

    private void SetShuraleRestPose(bool instructionsHeard, bool encounterResolved)
    {
        if (encounterResolved)
        {
            if (ShouldHoldShuraleYieldForD07())
            {
                if (_accessibility.ReducedMotion) SetShuraleTerminalPose("yield");
                else PlayShuraleClip("yield", ShuraleAnimationPhase.Yielding);
            }
            else if (_accessibility.ReducedMotion) SetShuraleTerminalPose("work");
            else PlayShuraleClip("work", ShuraleAnimationPhase.Resting);
        }
        else if (instructionsHeard)
        {
            SetShuraleTerminalPose("gesture");
        }
        else if (_accessibility.ReducedMotion)
        {
            SetShuraleTerminalPose("work");
        }
        else
        {
            PlayShuraleClip("work", ShuraleAnimationPhase.Resting);
        }
    }

    private void BeginShuraleApproach()
    {
        _shuraleApproachTriggered = true;
        _shuraleNoticeHoldRemaining = 0;
        var release = !_shuraleTwigReleased;
        _shuraleTwigReleased = true;
        if (_accessibility.ReducedMotion)
        {
            SetShuraleTerminalPose("gesture");
            return;
        }

        PlayShuraleClip("noticed", ShuraleAnimationPhase.Noticing);
        if (!release || _shuraleRoot is not { } root
            || _f14OldRootSupportVisual is not { Visible: true } fork) return;

        // Upper lip of the snowy fork where the rooted shoot joins the hands,
        // in F14_OldRootSupport_LOD0 space. Powder spills off its open side.
        var at = fork.ToGlobal(new(2.164f, 1.303f, .464f));
        if (_shuraleWorkFoley is null) PlayShuraleWoodSound(root, at, release: true);
        if (!VillageSeason.Winter) return;
        var powder = new CpuParticles3D
        {
            Name = "F14TwigPowder", ProcessMode = Node.ProcessModeEnum.Pausable,
            OneShot = true, Emitting = false, LocalCoords = false,
            Mesh = WinterParticleSurfaces.Snow(.085f, .84f), ColorRamp = WinterParticleSurfaces.Fade(),
            Amount = GraphicsQuality.Low ? 22 : 46, Lifetime = .72, LifetimeRandomness = .27f,
            Explosiveness = .76f, EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new(.069f, .021f, .036f),
            Direction = new Vector3(.13f, -.26f, -1f).Normalized(), Spread = 33f,
            InitialVelocityMin = .38f, InitialVelocityMax = 1.04f, Gravity = new(0, -5.3f, 0),
            ScaleAmountMin = .36f, ScaleAmountMax = 1.54f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(powder);
        powder.GlobalTransform = new(fork.GlobalBasis, at);
        powder.Finished += powder.QueueFree;
        _shuralePowder = powder;
        powder.Emitting = true;
    }

    private void ProcessShuraleNoticeHold(double delta)
    {
        if (_shuraleNoticeHoldRemaining <= 0
            || _accessibility.ReducedMotion
            || _shuraleCurrentAnimation != "noticed"
            || _shuraleAnimationPhase != ShuraleAnimationPhase.Resting
            || _shuraleActiveDialogueId is not null
            || GetShuraleDialogueUi() is { IsOpen: true }
            || ShuraleModalOpen())
            return;

        _shuraleNoticeHoldRemaining = Math.Max(0, _shuraleNoticeHoldRemaining - Math.Max(0, delta));
        if (_shuraleNoticeHoldRemaining == 0)
            PlayShuraleClip("gesture", ShuraleAnimationPhase.Gesturing);
    }

    private void PlayShuraleClip(string clip, ShuraleAnimationPhase phase)
    {
        if (_shuraleAnimation is not { } animation || !GodotObject.IsInstanceValid(animation)) return;
        // Let an existing stroke ring out once, even if he stops mid-stroke.
        if (phase != ShuraleAnimationPhase.Noticing) CancelShuraleWorkAudio();
        _shuralePreviousWorkAudioPhase = -1;
        _shuraleWorkCyclesUntilAudio = 0;
        animation.Play(clip, customBlend: 0.18);
        _shuraleCurrentAnimation = clip;
        _shuraleAnimationPhase = phase;
    }

    private void SetShuraleTerminalPose(string clip)
    {
        CancelShuraleWorkAudio();
        if (_shuraleAnimation is not { } animation || !GodotObject.IsInstanceValid(animation)) return;
        animation.Stop();
        animation.Play(clip, fromEnd: true);
        animation.Advance(0.0);
        animation.Pause();
        _shuraleCurrentAnimation = clip;
        _shuraleAnimationPhase = ShuraleAnimationPhase.Resting;
    }

    private void StopShuraleClip()
    {
        CancelShuraleWorkAudio();
        _shuralePreviousWorkAudioPhase = -1;
        _shuraleWorkCyclesUntilAudio = 0;
        if (_shuraleAnimation is { } animation && GodotObject.IsInstanceValid(animation)) animation.Stop();
        _shuraleCurrentAnimation = null;
        _shuraleAnimationPhase = ShuraleAnimationPhase.Resting;
    }

    private void ProcessShuraleWorkAudio()
    {
        if (_shuraleRoot is not { } root || !GodotObject.IsInstanceValid(root) || !root.IsVisibleInTree()
            || _shuraleWorkBranch is not MeshInstance3D { Mesh: not null } branch
            || !GodotObject.IsInstanceValid(branch) || !branch.IsVisibleInTree()
            || _shuraleAnimation is not { } animation || !GodotObject.IsInstanceValid(animation)
            || _shuraleCurrentAnimation is not ("work" or "noticed")
            || animation.CurrentAnimation != _shuraleCurrentAnimation || !animation.IsPlaying()
            || animation.CurrentAnimationLength <= 0
            || _accessibility.ReducedMotion || GetTree().Paused || ShuraleModalOpen()
            || _shuraleBridgeIsCurrent()?.CurrentW01BranchProjection() is not { ActiveSceneId: ForestSceneId } projection
            || !ReferenceEquals(projection.SessionIdentity, _shuraleSessionIdentity)
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController
                { SessionTransitionActive: false, VehicleControlled: false } player)
        {
            CancelShuraleWorkAudio();
            _shuralePreviousWorkAudioPhase = -1;
            return;
        }

        if (_shuraleCurrentAnimation == "noticed") return;
        var at = branch.ToGlobal(branch.GetAabb().GetCenter());
        if (_shuraleWorkFoley is { } foley)
        {
            if (!GodotObject.IsInstanceValid(foley) || foley.IsQueuedForDeletion()) _shuraleWorkFoley = null;
            else foley.GlobalPosition = at;
        }
        var phase = animation.CurrentAnimationPosition / animation.CurrentAnimationLength;
        var previous = _shuralePreviousWorkAudioPhase;
        _shuralePreviousWorkAudioPhase = phase;
        if (previous < 0) return;
        if (phase < previous)
        {
            if (_shuraleWorkCyclesUntilAudio > 0) _shuraleWorkCyclesUntilAudio--;
            return;
        }
        // A sparse accent on a real working stroke, not a looping forest bed.
        // Only completed work cycles advance the changing interval; no catch-up.
        if (_shuraleWorkCyclesUntilAudio > 0 || previous >= .5 || phase < .5
            || player.GlobalPosition.DistanceSquaredTo(at) > 8f * 8f || _shuraleWorkFoley is not null)
            return;
        _shuraleWorkCyclesUntilAudio = _shuraleWorkAudioRandom.RandiRange(12, 28);
        PlayShuraleWoodSound(root, at, release: false);
    }

    // Called only on the live crossing. The creak belongs to the branch,
    // including when reduced motion holds the hands still.
    private void PlayShuraleBoughCue()
    {
        if (_shuraleBoughCuePlayed || _shuraleInstructionsHeard || _shuraleEncounterResolved
            || GetTree().Paused || ShuraleModalOpen()
            || _shuraleBridgeIsCurrent() is not { ActiveSceneId: ForestSceneId }
            || _shuraleRoot is not { } root || !IsInstanceValid(root) || !root.IsVisibleInTree()
            || _shuraleWorkBranch is not MeshInstance3D branch || !IsInstanceValid(branch)
            || !branch.IsVisibleInTree() || branch.Mesh is null) return;
        PlayShuraleWoodSound(root, branch.ToGlobal(branch.GetAabb().GetCenter()), release: false, passage: true);
    }

    private void PlayShuraleWoodSound(Node3D root, Vector3 at, bool release, bool passage = false)
    {
        if (DisplayServer.GetName() == "headless"
            || ResourceLoader.Load<AudioStreamWav>(ShuraleWorkAudioPath) is not { } source) return;
        var stream = (AudioStreamWav)source.Duplicate();
        stream.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
        AudioSettingsService.EnsureBuses();
        var sound = new WorldFoleyPlayer
        {
            Name = "W01ShuraleWoodwork", Stream = stream, Bus = AudioSettingsService.SfxBus,
            StartOffsetSeconds = release ? .36f : 0f,
            VolumeDb = release ? -14f : -20f, MaxDistance = 8f, UnitSize = 1.5f
        };
        sound.SetMeta("audioProvenance", "Branch Crack by lukabea, CC0; forest_branch.wav credits.json. Provisional woodwork accent, not a branch-break event.");
        if (passage)
        {
            // F13 is 33 m away. Only this stroke carries across the clearing.
            _shuraleBoughCuePlayed = true;
            if (_accessibility.AudioDescriptions
                && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player
                && string.IsNullOrEmpty(player.CurrentRemark))
                player.ShowRemark(string.Empty, "[В конце тропы скрипит ветка]");
            sound.UnitSize = 24f;
            sound.MaxDistance = 68f;
            sound.VolumeDb = -7f;
            sound.MaxDb = -14f;
        }
        else _shuraleWorkFoley = sound;
        root.AddChild(sound);
        sound.GlobalPosition = at;
        sound.TreeExited += () => stream.Dispose();
        UiFoley.StartWorldPlayer(sound);
    }

    private void CancelShuraleWorkAudio()
    {
        if (_shuralePowder is { } powder && GodotObject.IsInstanceValid(powder) && !powder.IsQueuedForDeletion())
            powder.QueueFree();
        _shuralePowder = null;
        if (_shuraleWorkFoley is { } sound && GodotObject.IsInstanceValid(sound) && !sound.IsQueuedForDeletion())
        {
            sound.Cancel();
            sound.QueueFree();
        }
        _shuraleWorkFoley = null;
    }

    private void OnShuraleAnimationFinished(StringName animationName)
    {
        var clip = animationName.ToString();
        if (!string.Equals(clip, _shuraleCurrentAnimation, StringComparison.Ordinal)) return;
        if (_shuraleBridgeIsCurrent() is not { } bridge
            || bridge.CurrentW01BranchProjection() is not { ActiveSceneId: ForestSceneId } projection
            || !ReferenceEquals(projection.SessionIdentity, _shuraleSessionIdentity))
        {
            HideShuralePresentation();
            return;
        }

        if (_shuraleAnimationPhase == ShuraleAnimationPhase.Speaking && clip == "speak")
        {
            PauseShuraleCurrentPose();
            return;
        }

        if (_shuraleAnimationPhase == ShuraleAnimationPhase.Yielding && clip == "yield")
        {
            if (ShouldHoldShuraleYieldForD07())
                PauseShuraleCurrentPose();
            else if (_accessibility.ReducedMotion)
                SetShuraleTerminalPose("work");
            else
                PlayShuraleClip("work", ShuraleAnimationPhase.Resting);
            return;
        }

        if (_shuraleAnimationPhase == ShuraleAnimationPhase.Noticing && clip == "noticed")
        {
            if (bridge.PhotoWorldFactObserved(ShuraleInstructionsFactId))
            {
                _shuraleInstructionsHeard = true;
                SetShuraleTerminalPose("gesture");
            }
            else if (_shuraleEncounterResolved || bridge.PhotoWorldFactObserved(ShuraleEncounterFactId))
            {
                _shuraleEncounterResolved = true;
                SetShuraleRestPose(_shuraleInstructionsHeard, encounterResolved: true);
            }
            else
            {
                SetShuraleTerminalPose("noticed");
                _shuraleNoticeHoldRemaining = ShuraleNoticeHoldSeconds;
            }
            return;
        }

        if (_shuraleAnimationPhase == ShuraleAnimationPhase.Gesturing && clip == "gesture")
        {
            PauseShuraleCurrentPose();
        }
    }

    private RuntimeBridge? _shuraleBridgeIsCurrent()
    {
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.SessionIdentity is null || !ReferenceEquals(bridge.SessionIdentity, _shuraleSessionIdentity))
            return null;
        return bridge;
    }

    private void PauseShuraleCurrentPose()
    {
        if (_shuraleAnimation is { } animation && GodotObject.IsInstanceValid(animation)) animation.Pause();
        _shuraleAnimationPhase = ShuraleAnimationPhase.Resting;
    }

    private bool IsShuraleInteractionGateOpen()
    {
        var bridge = _bridge;
        var projection = bridge is { } currentBridge && GodotObject.IsInstanceValid(currentBridge)
            ? currentBridge.CurrentW01BranchProjection()
            : null;
        return _shuraleRoot is { Visible: true } root && GodotObject.IsInstanceValid(root)
            && projection is { ActiveSceneId: ForestSceneId } current
            && ReferenceEquals(current.SessionIdentity, _shuraleSessionIdentity)
            && !ShuraleModalOpen()
            && GetShuraleDialogueUi() is not { IsOpen: true }
            && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player
            && GodotObject.IsInstanceValid(player)
            && player.GlobalPosition.DistanceSquaredTo(root.GlobalPosition) <= 3.5f * 3.5f
            && !player.VehicleControlled && !player.IsClimbingLadder;
    }

    private bool CanRepeatShuraleResponse() =>
        _shuraleBridgeIsCurrent() is { } bridge
        && bridge.CurrentW01BranchProjection() is { ActiveSceneId: ForestSceneId } projection
        && ReferenceEquals(projection.SessionIdentity, _shuraleSessionIdentity)
        && bridge.PhotoWorldFactObserved(ShuraleEncounterFactId);

    private bool ShuraleModalOpen() =>
        MainMenuUi.AnyUndismissed(GetTree())
        || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
        || GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { ModalOpen: true };

    private void ProcessShuraleGaze(double delta, Node3D root)
    {
        if (_shuraleGazeTarget is not { } target || !GodotObject.IsInstanceValid(target)) return;
        var talking = _shuraleActiveDialogueId is ShuraleDialogueId or BagDialogueId;
        var player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        // Dialogue also makes the player modal. Keep listening through Aidar's
        // lines, but freeze both the pose and its clock behind other overlays.
        if (GetTree().Paused || GetTree().GetFirstNodeInGroup("pause_menu") is PauseMenuUi { IsOpen: true }
            || MainMenuUi.AnyUndismissed(GetTree()) || (!talking && player is { ModalOpen: true })) return;

        // Save his glance for when Aidar steps out from behind the fork.
        var afterHelp = _shuraleHelpGazeRemaining > 0 && !talking && _shuraleCurrentAnimation == "work";
        var attentiveIdle = _shuraleInstructionsHeard && !_shuraleEncounterResolved
            && _shuraleActiveDialogueId is null && _shuraleCurrentAnimation == "gesture"
            && _shuraleAnimationPhase == ShuraleAnimationPhase.Resting;
        var firstNoticeAttention = _shuraleApproachTriggered
            && !_shuraleInstructionsHeard && !_shuraleEncounterResolved
            && _shuraleActiveDialogueId is null;
        var direct = talking || afterHelp;
        var gazeState = direct || _shuraleCurrentAnimation == "noticed" || attentiveIdle || firstNoticeAttention;
        var offset = player is not null && GodotObject.IsInstanceValid(player)
            ? (player.GlobalPosition - root.GlobalPosition) with { Y = 0f } : Vector3.Zero;
        var range = firstNoticeAttention ? ShuraleAttentionReleaseDistance : ShuraleNoticeDistance;
        // A player can walk around the fork. Do not swivel across the rear blind spot.
        var gazeActive = !_accessibility.ReducedMotion && gazeState && offset.LengthSquared() <= range * range
            && offset.LengthSquared() > .01f && offset.Normalized().Dot(-root.GlobalBasis.Z) > -.45f;
        if (afterHelp && gazeActive)
            _shuraleHelpGazeRemaining = Math.Max(0, _shuraleHelpGazeRemaining - Math.Max(0, delta));
        var focus = gazeActive
            ? player!.GlobalPosition + Vector3.Up * 1.55f
            : root.GlobalPosition + Vector3.Up * 1.9f + root.GlobalBasis * Vector3.Forward * 2f;
        if (!_accessibility.ReducedMotion && talking && _shuraleView is { Current: true } view)
        {
            focus = view.GlobalPosition;
            gazeActive = true;
        }
        // Show Aidar the snag, then follow the bag until it settles.
        var prop = _bagActionPhase switch
        {
            BagActionPhase.Releasing => _bagSnagContact,
            BagActionPhase.MovingToBoardwalk or BagActionPhase.Committing => _bagRoot,
            _ when _shuraleActiveDialogueId == ShuraleDialogueId
                && _shuraleActiveDialogueNodeId == "d06-03" => _bagSnagContact,
            _ => null
        };
        if (!_accessibility.ReducedMotion && prop is not null
            && GodotObject.IsInstanceValid(prop) && prop.IsVisibleInTree())
        {
            focus = prop.GlobalPosition;
            direct = true;
            gazeActive = true;
        }
        target.GlobalPosition = target.GlobalPosition.Lerp(focus,
            1f - Mathf.Exp(-8f * Mathf.Max(0f, (float)delta)));

        var rate = Mathf.Max(0f, (float)delta) * (direct ? 2.25f : 3.5f);
        if (_shuraleHeadGaze is { } head && GodotObject.IsInstanceValid(head))
        {
            if (gazeActive) head.Active = true;
            head.Influence = Mathf.MoveToward(head.Influence,
                gazeActive ? (direct ? .9f : ShuraleHeadGazeInfluence) : 0f, rate);
            if (!gazeActive && head.Influence <= 0f) head.Active = false;
        }
        if (_shuraleNeckGaze is { } neck && GodotObject.IsInstanceValid(neck))
        {
            if (gazeActive) neck.Active = true;
            neck.Influence = Mathf.MoveToward(neck.Influence,
                gazeActive ? (direct ? .6f : ShuraleNeckGazeInfluence) : 0f, rate);
            if (!gazeActive && neck.Influence <= 0f) neck.Active = false;
        }
    }

    private void ResetShuraleGaze()
    {
        _shuraleHelpGazeRemaining = 0;
        if (_shuraleHeadGaze is { } head && GodotObject.IsInstanceValid(head))
        {
            head.Influence = 0f;
            head.Active = false;
        }
        if (_shuraleNeckGaze is { } neck && GodotObject.IsInstanceValid(neck))
        {
            neck.Influence = 0f;
            neck.Active = false;
        }
        if (_shuraleGazeTarget is { } target && GodotObject.IsInstanceValid(target)
            && target.IsInsideTree()
            && _shuraleRoot is { } root && GodotObject.IsInstanceValid(root) && root.IsInsideTree())
            target.GlobalPosition = root.GlobalPosition + Vector3.Up * 1.9f
                + root.GlobalBasis * Vector3.Forward * 2f;
    }

    private static int FindShuraleBone(Skeleton3D skeleton, string v6Name, string meshyName)
    {
        var index = skeleton.FindBone(v6Name);
        return index >= 0 ? index : skeleton.FindBone(meshyName);
    }

    private static LookAtModifier3D AddShuraleLookModifier(
        Node3D actorRoot, Skeleton3D skeleton, int bone, Node3D target,
        string name, float yawLimitDegrees, float pitchLimitDegrees)
    {
        var restBasis = (skeleton.GlobalBasis * skeleton.GetBoneGlobalRest(bone).Basis).Orthonormalized();
        var facing = (actorRoot.GlobalBasis * Vector3.Forward).Normalized();
        var axes = new[]
        {
            (SkeletonModifier3D.BoneAxis.PlusX, restBasis.X),
            (SkeletonModifier3D.BoneAxis.MinusX, -restBasis.X),
            (SkeletonModifier3D.BoneAxis.PlusY, restBasis.Y),
            (SkeletonModifier3D.BoneAxis.MinusY, -restBasis.Y),
            (SkeletonModifier3D.BoneAxis.PlusZ, restBasis.Z),
            (SkeletonModifier3D.BoneAxis.MinusZ, -restBasis.Z)
        };
        var forwardAxis = axes.MaxBy(axis => axis.Item2.Normalized().Dot(facing)).Item1;
        var forwardLocalAxis = forwardAxis switch
        {
            SkeletonModifier3D.BoneAxis.PlusX or SkeletonModifier3D.BoneAxis.MinusX => Vector3.Axis.X,
            SkeletonModifier3D.BoneAxis.PlusY or SkeletonModifier3D.BoneAxis.MinusY => Vector3.Axis.Y,
            _ => Vector3.Axis.Z
        };
        var actorUp = (actorRoot.GlobalBasis * Vector3.Up).Normalized();
        var primaryAxis = Vector3.Axis.X;
        var primaryAlignment = -1f;
        for (var axisIndex = 0; axisIndex < 3; axisIndex++)
        {
            var candidateAxis = (Vector3.Axis)axisIndex;
            if (candidateAxis == forwardLocalAxis) continue;
            var restAxis = candidateAxis switch
            {
                Vector3.Axis.X => restBasis.X,
                Vector3.Axis.Y => restBasis.Y,
                _ => restBasis.Z
            };
            var alignment = Mathf.Abs(restAxis.Normalized().Dot(actorUp));
            if (alignment <= primaryAlignment) continue;
            primaryAlignment = alignment;
            primaryAxis = candidateAxis;
        }
        var modifier = new LookAtModifier3D
        {
            Name = name,
            BoneName = skeleton.GetBoneName(bone).ToString(),
            ForwardAxis = forwardAxis,
            PrimaryRotationAxis = primaryAxis,
            UseSecondaryRotation = true,
            UseAngleLimitation = true,
            SymmetryLimitation = true,
            PrimaryLimitAngle = Mathf.DegToRad(yawLimitDegrees),
            SecondaryLimitAngle = Mathf.DegToRad(pitchLimitDegrees),
            Duration = .24f,
            TransitionType = Tween.TransitionType.Sine,
            EaseType = Tween.EaseType.InOut,
            Relative = true,
            Influence = 0f
        };
        modifier.Active = false;
        skeleton.AddChild(modifier);
        modifier.TargetNode = modifier.GetPathTo(target);
        return modifier;
    }

    private void SetShuraleWorkBranchVisible(bool visible)
    {
        if (_shuraleWorkBranch is { } branch && GodotObject.IsInstanceValid(branch))
            branch.Visible = visible;
    }
}
