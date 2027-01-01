using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private Node3D? _prologueTracks;
    private Node3D? _escapeTracks, _inboundTracks;
    private Node3D? _crossingTracks;
    private int _shelterSteps, _stepsToBranch;
    private float _escapeTurnAt;
    private void ShowArrivalSteps(int count)
    {
        if (_inboundTracks is not { } tracks || !GodotObject.IsInstanceValid(tracks)) return;
        foreach (var child in tracks.GetChildren())
            if (child is MultiMeshInstance3D layer) layer.Multimesh.VisibleInstanceCount = count;
    }

    // The walker stops when the door opens. As we turn, it passes our shoulder
    // and goes under the coach. Its remaining path is still hidden by the bus.
    private void TickShelterSteps(float seconds)
    {
        if (_shelterSteps >= 9 || _inboundTracks is not { } tracks) return;
        float next = _shelterSteps<3 ? 6.65f+.54f*_shelterSteps : WalkOffEnd-1.09f+.338f*(_shelterSteps-3);
        if (seconds < next) return;
        var prints=tracks.GetChild<MultiMeshInstance3D>(0).Multimesh;
        if (_shelterSteps >= prints.InstanceCount) return;
        var at=prints.GetInstanceTransform(_shelterSteps).Origin;
        var crunch=PlayNightmareSample($"res://assets/audio/act1/footsteps/step_snow_packed_0{_shelterSteps%3}.wav",
            tracks.ToGlobal(at),-8f,15f,5f);
        if (crunch is not null) crunch.MaxDb=-9;
        _shelterSteps++;
        ShowArrivalSteps(_shelterSteps==9 ? -1 : _shelterSteps);
    }
    private object? _prologueExitSession;
    private bool _prologueEndNoticed;
    private bool _prologueExitDispatching;

    // Start in the rider's line of sight. A single set of boots crosses the ruts,
    // drifts round the verge, then bends back into the existing porch clearing.
    private static Vector3 InboundPrint(float t)
    {
        var route = StopPoint(-1.35f, -3.98f).BezierInterpolate(
            StopPoint(7.4f, -4.14f), StopPoint(22f, -4.1f), HutTrailPoint(1f), t);
        route.Y = ForestGroundHeight(route.X, route.Z);
        return route;
    }

    private static float SnowSurface(Vector3 at)
    {
        var (along, _) = PrologueStopAxes();
        var u = new Vector2(at.X, at.Z).Dot(along);
        return ForestGroundHeight(at.X, at.Z) + (u is >= StopRoadNear and <= StopRoadFar ? .084f : 0f);
    }

    private static Transform3D BootPose(Vector3 point, Vector3 facing, float grown)
    {
        point.Y = SnowSurface(point);
        const float d = .11f;
        var normal = new Vector3(
            ForestGroundHeight(point.X-d,point.Z)-ForestGroundHeight(point.X+d,point.Z),2*d,
            ForestGroundHeight(point.X,point.Z-d)-ForestGroundHeight(point.X,point.Z+d)).Normalized();
        var basis = Basis.LookingAt(facing.Slide(normal).Normalized(),normal);
        return new Transform3D(basis.ScaledLocal(new Vector3(grown,1,grown)), point+Vector3.Up*.021f);
    }

    private void BuildPrologueTracks()
    {
        var trail = new Node3D { Name = "NightmareFootprints", Visible = false };
        _prologueTracks = trail;
        AddChild(trail);
        var soles = new List<Transform3D>();
        var left = true;
        void Stamp(Vector3 here, Vector3 next, float along, float grown)
        {
            var direction = new Vector3(next.X - here.X, 0, next.Z - here.Z).Normalized();
            if (direction == Vector3.Zero) return;
            var side = direction.Cross(Vector3.Up);
            // Uneven footing, but the same track after loading. The walker
            // still reaches each authored turn and the moving lamp uses these poses.
            var stance = .104f + .026f * Mathf.Sin(along * 2.37f);
            var point = here + side * ((left ? -stance : stance) * grown
                + .19f * Mathf.Sin(along * .31f) + .048f * Mathf.Sin(along * 1.18f));
            var facing = direction.Rotated(Vector3.Up, (left ? .11f : -.11f) + .084f*Mathf.Sin(along*3.74f));
            soles.Add(BootPose(point, facing, grown));
            left = !left;
        }
        for (var t = 0f; t < 1f;)
        {
            var here = InboundPrint(t);
            var next = InboundPrint(Mathf.Min(t + .01f, 1f));
            var speed = here.DistanceTo(next);
            Stamp(here, next, t * 40, 1.08f);
            t += (.56f + .067f * Mathf.Sin(t * 37f) + .047f * Mathf.Sin(t * 143f)) * .01f / Mathf.Max(speed,.1f);
        }
        _inboundTracks = new Node3D { Name="ShelterToPorch" };
        trail.AddChild(_inboundTracks);
        AddBootPrints(_inboundTracks, soles, false);
        BuildTroddenTrail(_inboundTracks);
        soles.Clear();

        // The same invisible walker that left the bench breaks away from the
        // old trail. His strides stop short of the handset, not at the road.
        _crossingTracks = new Node3D { Name="StepsToHandset", Visible=false };
        trail.AddChild(_crossingTracks);
        var from = HutTrailPoint(1f);
        var distanceToPhone = from.Slide(Vector3.Up).DistanceTo(LostPhonePoint.Slide(Vector3.Up));
        for (float d=0; d<distanceToPhone-.55f; d+=.87f)
            Stamp(HandsetTrailPoint(d), HandsetTrailPoint(d+.35f), d, 1.18f);
        AddBootPrints(_crossingTracks,soles,true);
        soles.Clear();

        // Start at the visitor's feet. Bow out into the snow visible through the
        // doorway before turning left past the window and joining the lane to F01.
        var escape = _escapeTracks = new Node3D { Name = "FreshEscapeTracks", Visible = false };
        trail.AddChild(escape);
        var front = (HutPathStart - PrologueHutPosition).Slide(Vector3.Up).Normalized();
        var right = Vector3.Up.Cross(front);
        var hut = PrologueHutPosition;
        Vector3 Outside(float x, float z) => hut + right * x + front * z;
        const float join = 44f;
        // Keep the outside of the bend in sight for the first few strides past the sill.
        var bends = new[] { Outside(-.94f, 2.92f), Outside(-.65f, 5.64f), Outside(.2f, 7.77f),
            Outside(1.95f, 8.27f), Outside(3.75f, 7.06f), PrologueRoutePoint(join, 0f) };
        var stride = 0f;
        for (var i = 1; i < bends.Length; i++)
        {
            var a = bends[i - 1];
            var b = bends[i];
            var distance = (b - a).Slide(Vector3.Up).Length();
            for (; stride < distance; stride += .81f)
                Stamp(a.Lerp(b, stride / distance), b, stride, 1.12f);
            stride -= distance;
        }
        var branchAt = PrologueRouteProgress(new Vector2(BranchF01.X,BranchF01.Z)).Progress;
        _stepsToBranch = soles.Count;
        for (var along = join + stride; along < PrologueRouteLength - 4f; along += .78f)
        {
            Stamp(PrologueRoutePoint(along, 0f), PrologueRoutePoint(along + .5f, 0f), along,
                Mathf.Lerp(1.05f, 1.38f, along / PrologueRouteLength));
            if (along <= branchAt) _stepsToBranch = soles.Count;
        }
        AddBootPrints(escape, soles, true);
    }

    // The light that went out at the knock returns through the empty
    // window. Hold the bend in the doorway until the player steps outside.
    private void SweepEscapeTracks(SpotLight3D beam, float seconds)
    {
        if (_escapeTracks is not { } trail || _stepsToBranch < 13) return;
        var prints = trail.GetChild<MultiMeshInstance3D>(0).Multimesh;
        var turn = _escapeTurnAt < 0 ? 0f : _accessibility.ReducedMotion || _revealedBootCount < 0
            ? 1f : Mathf.SmoothStep(0f, 1.65f, seconds - _escapeTurnAt);
        var at = Mathf.Lerp(5f, 11f, turn);
        var index = (int)at;
        var aim = prints.GetInstanceTransform(index).Origin.Lerp(
            prints.GetInstanceTransform(index + 1).Origin, at - index);
        beam.LookAt(trail.ToGlobal(aim));
        beam.LightEnergy = 9f * Mathf.SmoothStep(0f, .47f, seconds)
            * Mathf.SmoothStep(4f, 10f, _nearestCue);
    }

    private void TickEscapeTracks(bool visible)
    {
        if (_escapeTracks is { } tracks && tracks.Visible != visible) tracks.Visible = visible;
        if (_inboundTracks is { } inbound) inbound.Visible = !visible && _loop == Loop.Door;
        if (_crossingTracks is not { } crossing) return;
        crossing.Visible = !visible && _loop is Loop.Crossing or Loop.Receiver or Loop.Echo;
        var trail = visible ? _escapeTracks : crossing;
        if (trail is not { Visible: true }) return;
        // Sample the actual stamp transforms, including the turn around the
        // house. A restored trail is already complete and makes no new sounds.
        var prints = trail.GetChild<MultiMeshInstance3D>(0).Multimesh;
        var count = -1;
        var seconds = (float)(_nightmareElapsed - _loopSince);
        if (visible && (_revealedBootCount >= 0 || _escapeTurnAt < 0))
        {
            // Hold the turn for a listener still at the radio. Once a player
            // crosses the sill, stepping back cannot rewind the footsteps.
            if (_foresterHut is not { } hut || _prologueHudOwner is not { } walker)
                _revealedBootCount = -1;
            else
            {
                var at = hut.ToLocal(walker.GlobalPosition);
                if (_escapeTurnAt < 0 && (at.Z >= 1.15f || Mathf.Abs(at.X) > 2.1f || at.Z < -1.75f))
                    _escapeTurnAt = seconds;
                if (at.Z is < -1.75f or > 11.5f || at.X < -3.2f || at.X > 8f)
                    _revealedBootCount = -1;
            }
        }
        if (_revealedBootCount >= 0)
        {
            bool animate = !_accessibility.ReducedMotion
                && (!visible || _revealedBootCount == 0 || prints.VisibleInstanceCount >= 0);
            int nearby = visible ? _stepsToBranch : prints.InstanceCount;
            float strides = visible ? seconds / .224f :
                seconds < .72f ? seconds / .36f : 2f + (seconds - .72f) / .25f;
            if (visible)
                strides = Mathf.Min(strides, 3f + (_escapeTurnAt < 0 ? 0f : (seconds - _escapeTurnAt) / .224f));
            var placed = Mathf.Min(nearby, 1 + Mathf.FloorToInt(strides));
            if (placed > _revealedBootCount)
            {
                // A late frame emits only the most recent footfall.
                var at = prints.GetInstanceTransform(placed-1).Origin;
                var step = PlayNightmareSample($"res://assets/audio/act1/footsteps/step_snow_packed_0{(placed-1)%3}.wav",
                    trail.ToGlobal(at),visible ? -5 : -8,32,5);
                if (step is not null) step.MaxDb = -8f;
                _revealedBootCount = placed;
            }
            if (placed >= nearby) _revealedBootCount = -1;
            else if (animate) count = placed;
        }
        if (prints.VisibleInstanceCount == count) return;
        foreach (var child in trail.GetChildren())
            if (child is MultiMeshInstance3D layer) layer.Multimesh.VisibleInstanceCount = count;
    }

    // One surface per trail. The compressed snow, lugs and broken lip all
    // share the same instance count, including during the first unseen steps.
    private static void AddBootPrints(Node3D trail, List<Transform3D> soles, bool fresh)
    {
        var print = PrologueTextureSlot("footprint_decal", null);
        var quad = new QuadMesh { Size = print == null ? new(.21f,.38f) : new(.15f,.34f),
            Orientation = PlaneMesh.OrientationEnum.Y };
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = quad, InstanceCount = soles.Count };
        for (var i=0;i<soles.Count;i++) multi.SetInstanceTransform(i,soles[i]);
        Material material;
        if (print != null)
            material = new StandardMaterial3D { AlbedoTexture = print,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 1, MetallicSpecular = 0 };
        else
        {
            var snow = new ShaderMaterial { Shader = new Shader { Code = """
                shader_type spatial;
                render_mode depth_draw_never;
                uniform float age;
                varying vec2 boot;
                varying flat float seed;
                void vertex() {
                    boot = VERTEX.xz;
                    seed = float(INSTANCE_ID);
                    boot.x *= mod(seed,2.) < 1. ? 1. : -1.;
                }
                float rounded(vec2 p, vec2 half_size, float r) {
                    vec2 q=abs(p)-half_size+r;
                    return length(max(q,vec2(0.)))+min(max(q.x,q.y),0.)-r;
                }
                void fragment() {
                    vec2 p = boot;
                    float grain = sin(311.*p.x+seed)*sin(287.*p.y-2.*seed);
                    float crest = .0029*grain+.0032*sin(98.*p.y+seed*.74);
                    // A broad toe, a narrow arch and a separate heel block.
                    float toe = rounded(p-vec2(.004,-.061),vec2(.058,.090),.049);
                    float heel = rounded(p-vec2(-.004,.096),vec2(.049,.055),.026);
                    float arch = rounded(p-vec2(-.015,.028),vec2(.031,.051),.024);
                    float hollow = min(min(toe,heel),arch)+crest*.54;
                    float edge = clamp(fwidth(hollow),.001,.018);
                    float depth = 1.-smoothstep(-.012-edge,.002+edge,hollow);
                    float powder = smoothstep(-.012,-.003,hollow) * (1.-smoothstep(-.003,.010,hollow));
                    float band = p.y+abs(p.x)*.46;
                    float tread = smoothstep(.25,.55,cos(band*236.)) *
                        (1.-smoothstep(.004,.017,fwidth(band))) * step(.006,abs(p.x));
                    float impression = mix(.22,.15,tread)+age*.045+.014*grain;
                    if (min(toe,heel) > 0.) impression += .12;
                    vec3 compressed = vec3(.72,.78,.84) * impression;
                    vec3 snow = vec3(.77,.83,.88) * (.89+.09*sin(seed+boot.y*61.)+.05*grain);
                    vec3 albedo = mix(snow,compressed,depth);
                    albedo = mix(albedo,snow*1.025,powder*.34);

                    // A shallow signed height field gives the pressed centre
                    // a real scene-light response; the engine lights it once.
                    float relief = -depth*.004 + powder*.0012;
                    vec3 displaced = VERTEX + NORMAL*relief;
                    vec3 relief_normal = normalize(cross(dFdx(displaced),dFdy(displaced)));
                    if (dot(relief_normal,NORMAL) < 0.) relief_normal = -relief_normal;
                    NORMAL = normalize(mix(NORMAL,relief_normal,.72));
                    ALBEDO = albedo;
                    ROUGHNESS = 1.;
                    SPECULAR = 0.;
                    ALPHA = (1.-smoothstep(.001-edge,.016+edge,hollow+crest)) * mix(.56,.98,depth);
                }
                """ } };
            snow.SetShaderParameter("age",fresh ? 0f : 1f);
            material = snow;
        }
        trail.AddChild(new MultiMeshInstance3D
        {
            Name = "PrintDecals", Multimesh = multi, MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    /// <summary>
    /// The path itself: not a made road, just snow that many feet have pressed
    /// down. A ragged, slightly darker ribbon lying on the ground, uneven in
    /// width, with soft broken edges.
    /// </summary>
    private void BuildTroddenTrail(Node3D owner)
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var rng = new RandomNumberGenerator { Seed = 0x54524c31 };
        const float step = .45f;
        Vector3 previousLeft = default, previousRight = default, previousCentre = default;
        var previousShade = 0f;
        var first = true;
        const float distance = 40f;
        for (var along = 0f; along < distance; along += step)
        {
            var here = InboundPrint(along / distance);
            var next = InboundPrint(Mathf.Min(1f, (along + step) / distance));
            var direction = new Vector3(next.X - here.X, 0, next.Z - here.Z).Normalized();
            if (direction == Vector3.Zero) continue;
            var side = direction.Cross(Vector3.Up);
            var half = .27f + .075f * Mathf.Sin(along * .9f) + rng.RandfRange(-.07f, .07f);
            var drift = .08f * Mathf.Sin(along * .43f);
            Vector3 OnGround(Vector3 point) => new(point.X, SnowSurface(point) + .016f, point.Z);
            var centre = OnGround(here + side * drift);
            var leftEdge = OnGround(here + side * (drift - half - rng.RandfRange(.05f, .22f)));
            var rightEdge = OnGround(here + side * (drift + half + rng.RandfRange(.05f, .22f)));
            var shade = rng.RandfRange(.75f, 1f);
            if (!first)
            {
                void Vertex(Vector3 point, float alpha, float tone)
                {
                    surface.SetNormal(Vector3.Up);
                    surface.SetColor(new Color(.62f * tone, .68f * tone, .78f * tone, alpha * .4f));
                    surface.AddVertex(point);
                }
                Vertex(previousLeft, 0f, previousShade); Vertex(previousCentre, .8f, previousShade); Vertex(leftEdge, 0f, shade);
                Vertex(previousCentre, .8f, previousShade); Vertex(centre, .8f, shade); Vertex(leftEdge, 0f, shade);
                Vertex(previousCentre, .8f, previousShade); Vertex(previousRight, 0f, previousShade); Vertex(centre, .8f, shade);
                Vertex(previousRight, 0f, previousShade); Vertex(rightEdge, 0f, shade); Vertex(centre, .8f, shade);
            }
            first = false;
            previousLeft = leftEdge; previousRight = rightEdge; previousCentre = centre; previousShade = shade;
        }
        var material = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 1f,
            MetallicSpecular = 0f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        owner.AddChild(new MeshInstance3D
        {
            Name = "TroddenTrail",
            Mesh = surface.Commit(),
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private void ResetPrologueExitTracking(object? session)
    {
        if (_prologueExitSession is not null) PrologueVoice.StopSpatial(this);
        if (!ReferenceEquals(_nightmareSession, session)) ResetNightmare(session);
        _prologueExitSession = session;
        _prologueEndNoticed = false;
        _prologueExitDispatching = false;
        TickEscapeTracks(false);
    }

    private void ProcessPrologueExit()
    {
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.SessionIdentity is not { } session
            || bridge.CurrentW01BranchProjection() is not { ActiveSceneId: PrologueSceneId } projection
            || !ReferenceEquals(projection.SessionIdentity, session))
        {
            if (_prologueTracks is { } tracks) tracks.Hide();
            ResetPrologueExitTracking(null);
            return;
        }
        if (_prologueTracks is { } activeTracks) activeTracks.Show();
        if (!ReferenceEquals(_prologueExitSession, session)) ResetPrologueExitTracking(session);
        if (GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !GodotObject.IsInstanceValid(player)) return;
        if (!_coachChecked && !ProloguePresentationPaused() && !player.ModalOpen)
        {
            _coachChecked = true;
            var props = bridge.SelectWorldProps();
            if (!projection.Moved && !YardMechanism.Flag(props, PrologueHutKey, "knocked")
                && !YardMechanism.Flag(props, "prologue/coach", "arrived")
                && ToLocal(player.GlobalPosition).DistanceTo(PrologueTrailNodes[0]) < 5f)
                StartCoach(player);
        }
        if (TickCoach(GetProcessDeltaTime())) return;
        DevForestCaptureTick(player, GetProcessDeltaTime());
        if (_nightmareClimax && !ProloguePresentationPaused())
        {
            // The finale holds the walker while the torch and camera keep moving.
            TickDreadPresentation(player, 1f, _nightmareElapsed, (float)GetProcessDeltaTime());
            return;
        }
        if (ProloguePresentationPaused() || player.ModalOpen || player.VehicleControlled || player.IsClimbingLadder)
        {
            HideProloguePhone();
            return;
        }

        var delta = GetProcessDeltaTime();
        var local = ToLocal(player.GlobalPosition);
        var feet = new Vector2(local.X, local.Z);
        ProcessPrologueNightmare(player, feet, projection.Moved, delta);
        if (!player.IsOnFloor() || Mathf.Abs(local.Y - ForestGroundHeight(local.X, local.Z)) > .5f || !projection.Moved)
            return;

        var direction = new Vector2(PrologueF03.X - PrologueF02.X, PrologueF03.Z - PrologueF02.Z).Normalized();
        var offset = feet - new Vector2(PrologueF03.X, PrologueF03.Z);
        if (!_prologueEndNoticed && Mathf.Abs(offset.Cross(direction)) < 4f && offset.Dot(direction) is > -10f and < 3f)
        {
            _prologueEndNoticed = true;
        }
        // A player circling the beams can reach the car from behind without
        // crossing the end of the prints. Catch that approach before the body.
        if (Mathf.Abs(offset.Cross(direction)) < 5f && offset.Dot(direction) is > -4.5f and < 4f
            || _pursuitLights is { } car && feet.DistanceSquaredTo(new(car.Position.X, car.Position.Z)) < 3.2f * 3.2f)
            RunNightmareClimaxAsync(bridge, session, player);
    }

    private bool BeginPrologueEndInspection()
    {
        if (_nightmareClimax || _prologueExitDispatching || ProloguePresentationPaused()
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.SessionIdentity is not { } session
            || bridge.CurrentW01BranchProjection() is not { ActiveSceneId: PrologueSceneId, Moved: true }
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || player.ModalOpen || player.VehicleControlled || player.IsClimbingLadder || !player.IsOnFloor())
            return false;
        var local = ToLocal(player.GlobalPosition);
        var feet = new Vector2(local.X, local.Z);
        var direction = new Vector2(PrologueF03.X - PrologueF02.X, PrologueF03.Z - PrologueF02.Z).Normalized();
        var offset = feet - new Vector2(PrologueF03.X, PrologueF03.Z);
        if (Mathf.Abs(offset.Cross(direction)) > 4f || offset.Dot(direction) is < -8f or > 3f)
            return false;
        RunNightmareClimaxAsync(bridge, session, player);
        return false;
    }

    private double PlayPrologueForestVoice(Vector2 point, string clip, float volume, float range = 36f)
    {
        var source = ToGlobal(new Vector3(point.X, ForestGroundHeight(point.X, point.Y) + 1.4f, point.Y));
        return PrologueVoice.PlayAt(this, source, clip, volume, range);
    }
}
