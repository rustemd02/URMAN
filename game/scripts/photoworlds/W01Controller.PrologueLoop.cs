using System;
using System.Text.Json.Nodes;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    // One physical clearing. Only change the roof when the whole hut is behind the viewer.
    private enum Loop { Door = 0, Crossing = 1, Receiver = 4, Echo = 5, Escape = 6 }
    private Loop _loop;
    private bool _coachChecked;
    private double _loopSince;
    private int _echoBeat;
    private SpotLight3D? _doorSpill;
    private double _shadowSeenAt;
    private Node3D? _paneShadow;
    private double _paneRiseAt = -1;
    private double _nextForestCue;
    private double _nextPassageTry;
    private double _phoneReachedAt = -1;
    private float _nearestCue;
    private int _revealedBootCount = -1;

    // A silhouette on the lit face of the glass, behind the actual crossbars.
    // The wrist stays below the sill. One finger reaches the top pane by itself.
    private void BuildPaneShadow(Node3D roof)
    {
        var hand = _paneShadow = new Node3D { Name = "BehindTheGlass", Visible = false };
        roof.AddChild(hand);
        var dark = new StandardMaterial3D { AlbedoColor = new Color("261710"),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        var shape = new SphereMesh { Radius = .5f, Height = 1, RadialSegments = 12, Rings = 6 };
        void Part(float x, float y, float width, float length, float angle)
        {
            hand.AddChild(new MeshInstance3D { Mesh = shape, MaterialOverride = dark,
                Position = new(x,y,0), Scale = new(width,length,.009f),
                RotationDegrees = new(0,0,angle), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        Part(.025f,.055f,.104f,.26f,10);
        Part(0,.204f,.17f,.228f,-6);
        Part(-.089f,.218f,.047f,.144f,35);
        Part(-.048f,.387f,.038f,.241f,7);
        Part(-.064f,.557f,.032f,.151f,-3);
        Part(-.053f,.674f,.024f,.103f,-10);
        Part(.003f,.348f,.04f,.179f,-3);
        Part(.049f,.328f,.037f,.166f,-13);
        Part(.087f,.288f,.031f,.134f,-21);
    }

    private void TickPaneShadow(float gap, Camera3D camera)
    {
        if (_paneShadow is not { } hand || _foresterHut is not { } hut) return;
        if (_accessibility.ReducedMotion) { hand.Hide(); return; }
        if (_paneRiseAt < 0)
        {
            if (gap > 12 || hut.ToLocal(camera.GlobalPosition).Z < 2f
                || !camera.IsPositionInFrustum(hut.ToGlobal(new(.91f,1.48f,1.74f)))) return;
            _paneRiseAt = _nightmareElapsed;
        }
        // A single gesture. Pausing or backpedalling cannot rewind it.
        var elapsed = (float)(_nightmareElapsed - _paneRiseAt);
        if (elapsed >= 2.85f) { hand.Hide(); return; }
        float reach = Mathf.SmoothStep(0,.9f,elapsed);
        float slip = Mathf.SmoothStep(2.28f,2.85f,elapsed);
        hand.Position = new(.94f-.065f*reach+.095f*slip,.26f+.855f*reach-.87f*slip,1.747f);
        hand.RotationDegrees = new(0,0,Mathf.Lerp(-7f,4f,reach)-12f*slip);
        hand.Visible = true;
    }
    private Node3D? _bearing;
    private WorldFoleyPlayer? _hutRadioNoise;
    private static Vector3 LoopCrossing => PrologueRoutePoint(27, 2.1f, 1);

    private void PlayHutRadioNoise(float volumeDb, float range, float unitSize)
    {
        StopHutRadioNoise();
        _hutRadioNoise = UiFoley.PlayWorld(this, ToGlobal(HutRadioPoint), "forest/radio_evp",
            volumeDb, range, unitSize) as WorldFoleyPlayer;
        _hutRadioNoise?.AddToGroup(PrologueSampleGroup);
    }

    private void StopHutRadioNoise()
    {
        var noise = _hutRadioNoise;
        _hutRadioNoise = null;
        if (noise is null || !GodotObject.IsInstanceValid(noise) || noise.IsQueuedForDeletion()) return;
        noise.Cancel();
        noise.QueueFree();
    }

    private void SetLoop(Loop phase, bool save = true)
    {
        if (phase != Loop.Echo) StopHutRadioNoise();
        ClearThresholdVisitor();
        _paneShadow?.Hide();
        _paneRiseAt = -1;
        _nextForestCue = phase == Loop.Door ? 7.6 : 6.5;
        _nearestCue = float.MaxValue;
        _nextPassageTry = 0;
        _phoneReachedAt = -1;
        _revealedBootCount = -1;
        _escapeTurnAt = -1;
        _loop = phase;
        _loopSince = _nightmareElapsed;
        _echoBeat = 0;
        _shadowSeenAt = -1;
        if (_bearing is null)
        {
            _bearing = new Marker3D { Name = "PrologueBearing" };
            AddChild(_bearing);
        }
        _bearing.Position = phase switch
        {
            Loop.Crossing => LostPhonePoint,
            Loop.Receiver or Loop.Echo => HutRadioPoint,
            Loop.Escape => BranchF01,
            _ => HutTrailPoint(1f) + Vector3.Up
        };
        if (phase == Loop.Crossing) RingInForest(LostPhonePoint);
        else StopForestRing();
        if (save && phase != Loop.Echo) SaveLoop(phase);
    }

    private async void SaveLoop(Loop phase)
    {
        if (_bridge is not { ActiveSceneId: PrologueSceneId } bridge) return;
        try
        {
            if (!await bridge.DispatchWorldPropsAsync(new JsonArray(new JsonObject
                { ["propId"] = "prologue/coach", ["arrived"] = true, ["trail"] = (int)phase,
                    ["answered"] = _forestCallAnswered,
                    ["roofPending"] = phase >= Loop.Receiver && _hutRoof is { Visible: true } })))
                GD.PushWarning("Could not save prologue trail position.");
        }
        catch (Exception e) { GD.PushWarning($"Prologue trail: {e.Message}"); }
    }

    private void RestoreForestLoop(bool moved)
    {
        if (_bridge is not { } bridge) return;
        var props = bridge.SelectWorldProps();
        _forestCallAnswered = YardMechanism.Flag(props, "prologue/coach", "answered");
        var arrived = YardMechanism.Flag(props, "prologue/coach", "arrived");
        var knocked = YardMechanism.Flag(props, PrologueHutKey, "knocked");
        var phase = moved ? Loop.Escape : knocked ? Loop.Crossing : Loop.Door;
        if (arrived && knocked && !moved && props.GetProperty("prologue/coach").TryGetProperty("trail", out var value)
            && value.TryGetInt32(out var step) && step >= (int)Loop.Crossing && step <= (int)Loop.Escape)
            // The two extra walks to the window and shoulder used to occupy slots 2 and 3.
            phase = step switch { 2 or 3 => Loop.Crossing, (int)Loop.Echo => Loop.Receiver, _ => (Loop)step };
        if (phase >= Loop.Receiver)
            RevealHutRuin(keepRoof: !moved && YardMechanism.Flag(props, "prologue/coach", "roofPending"), restoring: true);
        else if (phase != Loop.Door) RestoreHutKnock();
        SetLoop(phase, !arrived && !DevForestCaptureActive);
    }

    private void BeginForestLoop()
    {
        SetLoop(Loop.Crossing);
        _revealedBootCount = 0;
    }

    // Through the doorway, a strip of warm light crosses the radio first.
    // The visitor stays planted until the player turns or passes the jamb.
    private bool TickThresholdVisitor(Camera3D camera, double age)
    {
        if (_foresterHut is not { } hut) return true;
        var eye = camera.GlobalPosition;
        var local = hut.ToLocal(eye);
        // The radio trigger itself reaches z=1.44. A slow step *into* the
        // room must not count as walking back through the door.
        bool leaving = local.Z > 1.74f || Math.Abs(local.X) > 2.1f;
        // The dial dies in front of us before the first footfall behind us.
        if (_hutRadioNoise is { } noise && GodotObject.IsInstanceValid(noise) && !noise.IsQueuedForDeletion())
            noise.MaxDb = Mathf.Lerp(-3f, -60f, Mathf.SmoothStep(.47f, .75f, (float)age));
        if (age < .75 && !leaving) return false;
        if (_echoBeat == 0)
        {
            _echoBeat = 1;
            StopHutRadioNoise();
            if (!leaving)
                UiFoley.PlayWorld(this, ToGlobal(HutRadioPoint), "switch", -10, 7, 2)?.AddToGroup(PrologueSampleGroup);
            var gust = UiFoley.PlayWorld(this, hut.ToGlobal(new(-.95f,1.6f,2.8f)), "forest/wind_gust", -7, 18, 5);
            if (gust is not null)
            {
                gust.AddToGroup(PrologueSampleGroup);
                gust.MaxDb = -8f;
            }
            if (leaving) return true;
            _doorSpill = new SpotLight3D
            {
                Name = "LightThroughBrokenDoor", Position = new(-.95f,1.55f,5.7f),
                LightColor = new("ffd39d"), LightEnergy = 0, LightSpecular = .05f,
                SpotAngle = 18, SpotAngleAttenuation = .84f, SpotRange = 10f,
                ShadowEnabled = true, ShadowBias = .023f, ShadowBlur = 1.25f
            };
            hut.AddChild(_doorSpill);
            _doorSpill.LookAt(hut.ToGlobal(RadioCabinetPosition),Vector3.Up);
        }
        if (_doorSpill is not { } spill) return true;
        var at = new Vector3(-.94f,0,2.92f);
        var shoulder = hut.ToGlobal(at+Vector3.Up*1.42f);
        if (_echoBeat == 1 && age >= 1.32)
        {
            if (leaving) return true;
            _echoBeat = 2;
            if (_bearing is not null) _bearing.Position = HutTrailPoint(1f) + Vector3.Up;
            PlayNightmareSample("res://assets/audio/act1/footsteps/step_snow_packed_02.wav",
                hut.ToGlobal(at),-4,14,4);
            if (!_accessibility.ReducedMotion)
                ShowWatchFigure(ToLocal(hut.ToGlobal(at)),hut.ToGlobal(RadioCabinetPosition),false);
        }
        if (leaving) return true;
        // A glance through the opening counts. A glance at the wall beside
        // the opening does not, even from the far corner of the room.
        float plane = (1.7f-local.Z)/(at.Z-local.Z);
        float x = Mathf.Lerp(local.X,at.X,plane);
        if (_shadowSeenAt < 0 && age >= 1.52 && x is > -1.40f and < -.50f
            && camera.IsPositionInFrustum(shoulder))
        {
            // A whole figure can already be in the frame well outside a narrow aim cone.
            var frame = camera.UnprojectPosition(shoulder) / camera.GetViewport().GetVisibleRect().Size;
            if (frame.X is > .1f and < .9f && frame.Y is > .1f and < .9f)
                _shadowSeenAt = age;
        }
        // Reading the note on the radio can take longer than the old eight
        // second timeout. Keep the silhouette until a glance or a physical exit.
        // Without a figure the light and footsteps still play on their own.
        float reaction = _shadowSeenAt >= 0 ? (float)(age - _shadowSeenAt)
            : !_accessibility.ReducedMotion && _watchFigure is { Visible: true } ? 0f : (float)(age - 6.8);
        const float turnAway = 1.04f;
        float retreat = Mathf.SmoothStep(turnAway,turnAway + .49f,reaction);
        spill.LightEnergy = 6.2f*Mathf.SmoothStep(.76f,1.29f,(float)age)*(1-retreat);
        if (_echoBeat >= 2 && _watchFigure is { Visible:true } actor)
        {
            actor.GlobalPosition = hut.ToGlobal(at+new Vector3(1.36f*retreat,-.09f,.24f*retreat));
            // The first bend moves the shadow over the print even if the
            // player is still facing the radio. The hand follows their glance.
            float stoop = Mathf.SmoothStep(1.38f, 2.26f, (float)age);
            PoseWatchFigure(Mathf.Max(0,reaction)+.12f,stoop);
            float density = Mathf.SmoothStep(1.32f,1.58f,(float)age)*(1-retreat);
            _watchShade!.SetShaderParameter("density",density);
            _footShade!.AlbedoColor = new Color(.002f,.005f,.012f,.52f*density);
        }
        if (_echoBeat == 2 && reaction >= turnAway)
        {
            _echoBeat = 3;
            UiFoley.PlayWorld(this,hut.ToGlobal(at+Vector3.Right*1.4f),"forest/brush_rustle",-6,16,4);
        }
        return reaction >= turnAway + .55f;
    }

    private void ClearThresholdVisitor()
    {
        if (_doorSpill == null) return;
        if (GodotObject.IsInstanceValid(_doorSpill)) _doorSpill.QueueFree();
        _doorSpill = null;
        if (_watchFigure is { } actor && GodotObject.IsInstanceValid(actor)) actor.Hide();
    }

    private void TickForestLoop(Vector2 feet, bool moved)
    {
        if (_bearing is null || GetViewport().GetCamera3D() is not { } camera) return;
        var age = _nightmareElapsed - _loopSince;
        TickHutReveal(camera);
        TickBranchMist(moved,age);
        TickEscapeTracks(_loop == Loop.Escape || moved);
        if (_loop == Loop.Escape && _prologueHutPathLight is { } beam)
        {
            if (moved) beam.LightEnergy = 0;
            else SweepEscapeTracks(beam, (float)age);
        }
        TickBeacons(_loop == Loop.Crossing, age);
        if (_radioGlow is { } radio && GodotObject.IsInstanceValid(radio))
        {
            float pulse = _accessibility.ReducedMotion ? 0 : .095f*Mathf.Sin((float)age*7);
            // Let the player take a step inside. One pool of light dies just
            // as the other starts to stretch across the floor from behind.
            float on = _loop == Loop.Receiver ? 1f
                : _loop == Loop.Echo ? 1f - Mathf.SmoothStep(.47f, .87f, (float)age) : 0f;
            radio.LightEnergy = Mathf.Lerp(.045f, .82f + pulse, on);
            if (_radioDialGlow is { } dial) dial.EmissionEnergyMultiplier = Mathf.Lerp(.06f, .62f + pulse * .55f, on);
        }
        if (moved) return;

        var target = _bearing.Position;
        var gap = feet.DistanceTo(new Vector2(target.X,target.Z));
        var inside = _foresterHut is { } house && house.ToLocal(camera.GlobalPosition)
            is { X: > -1.99f and < 1.99f, Z: > -1.72f and < 1.71f };
        // Reward movement with silence. Repeat only for a lost or stationary listener.
        if (gap < _nearestCue - 2f)
        {
            _nearestCue = gap;
            if (age > 1 && _loop != Loop.Door) _nextForestCue = Math.Max(_nextForestCue, age + 5.5);
        }
        if (age >= _nextForestCue && !PhoneVisible && _loop != Loop.Echo)
        {
            _nextForestCue = age + 11.5;
            if (_loop == Loop.Receiver && (!inside || gap >= 2.05f))
                PlayHutRadioNoise(-5, 50, 16);
            else if (_loop == Loop.Escape)
            {
                // Back towards the stop, call from the actual print just past
                // the turn outside the window (nine 81 cm strides from the sill).
                const int turnStep = 9;
                if (gap > 24f && feet.Dot(PrologueStopAxes().Along) < 30f
                    && _escapeTracks is { } tracks && _stepsToBranch > turnStep)
                {
                    var prints = tracks.GetChild<MultiMeshInstance3D>(0).Multimesh;
                    var turn = tracks.ToGlobal(prints.GetInstanceTransform(turnStep).Origin);
                    var steps = PlayNightmareSample(NightmareStepsStream, turn, -4, 68, 24);
                    if (steps is not null) steps.MaxDb = -8f;
                }
                else PlayNightmareSample(NightmareStepsStream, ToGlobal(target), -4, 55, 14);
            }
        }
        if (_loop == Loop.Door && !_prologueHutExtinguished) TickPaneShadow(gap,camera);
        switch (_loop)
        {
            case Loop.Crossing:
                var lamp = LoopCrossing;
                // The ringing has moved behind a player still facing the
                // closed hut. Give them the same clue with the sound off.
                if (age >= 1.4 && _phoneReachedAt < 0 && _foresterHut is { } hut
                    && hut.ToLocal(camera.GlobalPosition) is { Z: > 1.6f and < 5f, X: > -2.5f and < 2.5f }
                    && camera.GlobalBasis.Z.Dot(camera.GlobalPosition.DirectionTo(ToGlobal(target))) > .3f
                    && _prologueHudOwner is { } player && string.IsNullOrEmpty(player.CurrentRemark) && Fire(4, true))
                    player.ShowRemark(string.Empty, "[За спиной звонит телефон]");
                // Looking along the last few steps is enough. Walking over
                // the tiny screen or putting it under a crosshair is optional.
                var phoneRay = camera.GlobalPosition.DirectionTo(ToGlobal(LostPhonePoint));
                var looking = gap < 4.4f && (-camera.GlobalBasis.Z).Dot(phoneRay) > (gap < 2.35f ? .88f : .94f);
                if (_phoneReachedAt < 0 && (looking || gap < 2.65f || feet.DistanceTo(new(lamp.X,lamp.Z)) < 2.1f))
                    _phoneReachedAt = age;
                if (_phoneReachedAt < 0) break;
                // A missed call still lets the listener hear the radio and
                // return to the hut. Neither aiming nor a timed press is required.
                if (!_forestCallAnswered && age - _phoneReachedAt < 7 && gap < 7f) break;
                _forestCallEndedAt = _nightmareElapsed;
                // Do not make the player guess that they must look away.
                // A watched door swings inward. Only the roof waits for a blind spot.
                RevealHutRuin(keepRoof: HutInView(camera));
                SetLoop(Loop.Receiver);
                PlayHutRadioNoise(-10, 46, 15);
                PlayPrologueForestVoice(new Vector2(HutRadioPoint.X, HutRadioPoint.Z), "forest-name-call", -1, 45);
                _prologueHudOwner?.ShowRemark(string.Empty, HutRadioCaption);
                break;
            case Loop.Receiver when gap < 2.05f && inside:
                SetLoop(Loop.Echo);
                break;
            case Loop.Escape:
                var (progress,lateral) = PrologueRouteProgress(feet);
                // Keep the old checkpoint for existing saves. Crossing the trail
                // is the action now, with no prop animation or extra button.
                if (!inside && !_branchCommitPending && age >= _nextPassageTry
                    && _bridge is { ActiveSceneId: PrologueSceneId, SessionIdentity: { } session } bridge
                    && (gap < 3.2f || (progress >= PrologueTrailNodes[0].Slide(Vector3.Up).DistanceTo(BranchF01.Slide(Vector3.Up)) && Math.Abs(lateral) < 8)))
                {
                    _nextPassageTry = age + 1.5;
                    CommitF01PassageAsync(bridge, session, PrologueBranchInteractionId, PrologueSceneId);
                }
                break;
            case Loop.Echo:
                if (TickThresholdVisitor(camera, age))
                {
                    SetLoop(Loop.Escape);
                    UiFoley.PlayWorld(this, ToGlobal(BranchF01), "forest/branch_crack", -3, 35, 7);
                    _revealedBootCount = 0;
                }
                break;
        }
    }
}
