using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private Node3D? _prologueTracks;
    private Node3D? _escapeTracks, _inboundTracks;
    private Node3D? _crossingTracks;
    private int _shelterSteps, _stepsToBranch;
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

    private void BuildPrologueTracks()
    {
        var trail = new Node3D { Name = "NightmareFootprints", Visible = false };
        _prologueTracks = trail;
        AddChild(trail);
        var soles = new List<Transform3D>();
        var heels = new List<Transform3D>();
        var left = true;
        void Stamp(Vector3 here, Vector3 next, float along, float grown)
        {
            var direction = new Vector3(next.X - here.X, 0, next.Z - here.Z).Normalized();
            if (direction == Vector3.Zero) return;
            var side = direction.Cross(Vector3.Up);
            var point = here + side * ((left ? -.12f : .12f) * grown + .1f * Mathf.Sin(along * .31f));
            point.Y = SnowSurface(point);
            var basis = new Basis(Vector3.Up, Mathf.Atan2(-direction.X, -direction.Z) + (left ? .11f : -.11f));
            soles.Add(new Transform3D(basis * Basis.FromScale(new Vector3(.85f * grown, 1f, 1.4f * grown)), point + basis * new Vector3(0, .028f, -.035f * grown)));
            heels.Add(new Transform3D(basis * Basis.FromScale(new Vector3(grown, 1f, grown)), point + basis * new Vector3(0, .029f, .065f * grown)));
            left = !left;
        }
        for (var t = 0f; t < 1f;)
        {
            var here = InboundPrint(t);
            var next = InboundPrint(Mathf.Min(t + .01f, 1f));
            var speed = here.DistanceTo(next);
            Stamp(here, next, t * 40, 1.08f);
            t += (.56f + .055f * Mathf.Sin(t * 37f)) * .01f / Mathf.Max(speed,.1f);
        }
        BuildTroddenTrail(trail);
        _inboundTracks = new Node3D { Name="ShelterToPorch" };
        trail.AddChild(_inboundTracks);
        AddBootPrints(_inboundTracks, soles, heels, false);
        soles.Clear();
        heels.Clear();

        // The same invisible walker that left the bench breaks away from the
        // old trail. His strides stop short of the handset, not at the road.
        _crossingTracks = new Node3D { Name="StepsToHandset", Visible=false };
        trail.AddChild(_crossingTracks);
        var from = HutTrailPoint(1f);
        var distanceToPhone = from.Slide(Vector3.Up).DistanceTo(LostPhonePoint.Slide(Vector3.Up));
        for (float d=.55f; d<distanceToPhone-.55f; d+=.87f)
            Stamp(from.Lerp(LostPhonePoint,d/distanceToPhone),LostPhonePoint,d,1.18f);
        AddBootPrints(_crossingTracks,soles,heels,true);
        soles.Clear();
        heels.Clear();

        // The return trail only appears after the encounter. Walk out of the doorway
        // before turning around the log ends, then join the cleared lane towards F01.
        var escape = _escapeTracks = new Node3D { Name = "FreshEscapeTracks", Visible = false };
        trail.AddChild(escape);
        var front = (HutPathStart - PrologueHutPosition).Slide(Vector3.Up).Normalized();
        var right = Vector3.Up.Cross(front);
        var porch = HutTrailPoint(1f);
        const float join = 46f;
        var bends = new[] { porch - front * .8f, porch + front * .46f,
            porch + right * 3.64f + front * .41f, porch + right * 4.4f - front * .62f,
            PrologueRoutePoint(join, 0f) };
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
        AddBootPrints(escape, soles, heels, true);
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
        if (_revealedBootCount >= 0)
        {
            var seconds = (float)(_nightmareElapsed - _loopSince);
            int nearby = visible ? _stepsToBranch : prints.InstanceCount;
            // A hesitant first pair at the door, then faster than a walking player.
            // The second departure is already at a run.
            float strides = visible ? seconds / .224f :
                seconds < .72f ? seconds / .36f : 2f + (seconds - .72f) / .25f;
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
            else if (!_accessibility.ReducedMotion) count = placed;
        }
        if (prints.VisibleInstanceCount == count) return;
        foreach (var child in trail.GetChildren())
            if (child is MultiMeshInstance3D layer) layer.Multimesh.VisibleInstanceCount = count;
    }

    private static void AddBootPrints(Node3D trail, List<Transform3D> soles, List<Transform3D> heels, bool fresh)
    {
        // With a drawn boot print in the texture slot, each step is that print
        // lying on the snow; without it, the two simple pressed shapes below.
        if (PrologueTextureSlot("footprint_decal", null) is { } printTexture)
        {
            var decal = new QuadMesh { Size = new Vector2(.15f, .34f), Orientation = PlaneMesh.OrientationEnum.Y };
            var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = decal, InstanceCount = heels.Count };
            for (var index = 0; index < heels.Count; index++)
                multi.SetInstanceTransform(index, new Transform3D(heels[index].Basis, heels[index].Origin + heels[index].Basis * new Vector3(0, .004f, -.06f)));
            trail.AddChild(new MultiMeshInstance3D
            {
                Name = "PrintDecals", Multimesh = multi,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoTexture = printTexture, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    Roughness = 1f, MetallicSpecular = 0f
                }
            });
            return;
        }
        PrologueDeepForest.AddPrintLayer(trail, "Soles", soles,
            new CylinderMesh { TopRadius = .064f, BottomRadius = .069f, Height = .004f, RadialSegments = 12 }, fresh ? "455774" : "788ba0");
        PrologueDeepForest.AddPrintLayer(trail, "Heels", heels,
            new CylinderMesh { TopRadius = .045f, BottomRadius = .05f, Height = .004f, RadialSegments = 10 }, fresh ? "394e66" : "6b7e95");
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
        // Reaching the end of the prints is enough: what waits there does not
        // need to be asked.
        if (Mathf.Abs(offset.Cross(direction)) < 5f && offset.Dot(direction) is > -4.5f and < 4f)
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
