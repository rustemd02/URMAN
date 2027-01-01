using System;
using System.Collections.Generic;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// Two bounded pressed-snow ruts left by the rear wheels of the drivable car.
///
/// Presentation only, session only: no collider, no navigation, no save state,
/// and no change to the vehicle's physics. This is a decal/ribbon system, not a
/// deformable one: the footsteps own the real snow displacement in
/// SnowTrampleField (one global 24 m mask, 512 stamps, refined terrain
/// vertices), and a second writer of that mask plus per-stamp terrain
/// subdivision at driving speed would not fit its budget. Instead each stamped
/// station emits one soft-edged quad of the existing trampled-snow vocabulary
/// just above the snow, distance-faded exactly like the footprint window fades
/// behind the player.
///
/// Hard budget (one instance for the Niva):
///   instances 512 quads (2 ruts x 256 x 0.42 m); transforms 512x48 B + colors
///             512x16 B ~ 33 KB, quad mesh 4 verts; no per-frame mesh rebuilds;
///   stamps    at most one per tracked wheel per physics frame, one per 0.42 m;
///   per tick  4 CollisionGround samples per stamp (pure maths, no physics
///             queries), a handful of struct writes; zero managed allocations;
///   per frame <=2 stamps (<=8 height samples) at any speed, 0 when parked, and
///             at most one short space-ray query per stamped wheel (VIS-016: the
///             rut may not be drawn through a fence, a wall or a stack);
///   eviction  ring buffer; distance fade has already hidden a quad long
///             before its slot is reused, so nothing ever pops.
///
/// VIS-050: the print centre is the midpoint of the segment the tracked tyre
/// itself travelled, and the print width is that tyre's own roadTyreWidth plus
/// the squeezed shoulder. Both come from the wheel node's metadata, so there is
/// no second number that can drift away from the vehicle. DescribeTracks() reports
/// the lateral error and the rear separation of prints against the rear tyres;
/// the budget, the sample count and the stamp rate are exactly what they were.
///
/// Exclusion contract: a stamp needs the wheel on the exterior terrain surface
/// (CollisionGround under the wheel hub within GroundTolerance and no ice/water
/// mesh at snow level), off the authored packed carriageway except for the
/// passenger Niva pulling clear of the main ruts at the gate, and outside every
/// interior (an interior floor is not the exterior height field, so the hub
/// check rejects it). Bridge decks are separate layer-2 bodies above the gorge
/// floor, so the hub check rejects them as well.
/// </summary>
public partial class VehicleSnowTracks : Node3D
{
    public const int QuadBudget = 512;
    internal const float ArrivalMetres = 3.8f;
    private const float StationSpacing = .42f;
    private const float MinimumSegment = .06f;
    // VIS-050: the pressed snow is the tyre plus what the shoulder squeezes out,
    // so the width is derived from each tracked wheel's own roadTyreWidth meta
    // instead of a second constant that the factory has to remember to keep in
    // step. .09 m is the squeezed shoulder on one side of a .19 m tyre, which is
    // what the previous fixed .28 m rut measured; the silhouette does not change.
    private const float SqueezedShoulder = .045f;
    private const float DefaultTyreWidth = .19f;
    // Above the snow microrelief (+-4 mm) and the trample ridge (+12 mm); low
    // enough not to read as a floating ribbon.
    private const float SurfaceOffset = .018f;
    // The kinematic car rests the hull 1 cm below the wheel contact line, so a
    // grounded wheel measures ~1 cm. Bridge decks sit .34 m and more above the
    // height field at their abutments, which this rejects.
    private const float GroundTolerance = .25f;
    private const float MinimumSpeed = .15f;
    private const float FadeNear = 32f;
    private const float FadeFar = 58f;
    private const float MaximumFrameTravel = 1.4f;
    private const float AabbRefreshDistance = 5f;
    private const string SnowTexturePath = "res://assets/textures/painterly/snow_trampled_v1_albedo.png";

    private static readonly Transform3D Hidden = Transform3D.Identity.Scaled(Vector3.Zero);

    private MultiMesh _multimesh = null!;
    private ShaderMaterial _material = null!;
    private VehicleController? _vehicle;
    private VehicleSnowTracks? _arrival;
    private NpcWalkSurface? _arrivalStreet;
    private Vector3[] _last = Array.Empty<Vector3>();
    private bool[] _hasLast = Array.Empty<bool>();
    private bool?[] _lastOffRoad = Array.Empty<bool?>();
    private bool _wasRolling;
    private Vector2[] _station = Array.Empty<Vector2>();
    private VehicleFleet.IceSurfaceIndex? _iceSurfaces;
    private int _cursor;
    private int _segments;
    private float _metres;
    private int _rejectedByObstruction;
    private Vector3 _aabbOrigin = new(float.NaN, 0f, 0f);
    private Vector3 _fadeOrigin = new(float.NaN, 0f, 0f);
    // VIS-050 measurement: one stamp centre per tracked wheel plus the tyre
    // geometry that produced it, so the rut-versus-wheel relationship is a number
    // the smoke and the capture receipt can read instead of an opinion.
    private float[] _radius = Array.Empty<float>();
    private float[] _rutWidth = Array.Empty<float>();
    private float[] _tyreWidth = Array.Empty<float>();
    private float[] _treadPhase = Array.Empty<float>();
    private Vector2[] _stampCentre = Array.Empty<Vector2>();
    private bool[] _hasStamp = Array.Empty<bool>();
    private int[] _stamps = Array.Empty<int>();

    /// <summary>Rear wheels whose ground contact leaves the two ruts; set by the factory.</summary>
    public Node3D[] TrackedWheels { get; set; } = Array.Empty<Node3D>();
    /// <summary>
    /// Fallback contact radius for a tracked wheel that carries no
    /// <c>roadTyreRadius</c> metadata. The wheel itself is the source of truth:
    /// a second constant here is what let the rut and the tyre drift apart.
    /// </summary>
    public float WheelRadius { get; set; } = .345f;
    /// <summary>Centre error the contract allows between a rut and its tyre.</summary>
    public const float CentreErrorLimitMetres = .02f;

    public override void _Ready()
    {
        SetMeta("presentationOnly", true);
        SetMeta("visualOnly", true);
        SetMeta("collisionOwner", "none");
        SetMeta("navigationOwner", "none");
        SetMeta("interactionOwner", "none");
        SetMeta("savePolicy", "session-only ruts; never serialized");
        SetMeta("trackPolicy", "two rear-wheel ruts; skips packed lanes except winter arrival, ice/water, interiors and bridge decks; distance-faded");
        SetMeta("vehicleTrackSegments", 0);
        SetMeta("vehicleTrackBudget", QuadBudget);
        SetMeta("vehicleTrackMeters", 0f);
        SetMeta("vehicleTrackStationSpacingMetres", StationSpacing);
        SetMeta("vehicleTrackFadeMetres", $"{FadeNear}-{FadeFar}");
        SetMeta("vehicleTrackRejectedObstruction", 0);
        _last = new Vector3[TrackedWheels.Length];
        _hasLast = new bool[TrackedWheels.Length];
        _lastOffRoad = new bool?[TrackedWheels.Length];
        _station = new Vector2[TrackedWheels.Length];
        _radius = new float[TrackedWheels.Length];
        _rutWidth = new float[TrackedWheels.Length];
        _tyreWidth = new float[TrackedWheels.Length];
        _stampCentre = new Vector2[TrackedWheels.Length];
        _hasStamp = new bool[TrackedWheels.Length];
        _stamps = new int[TrackedWheels.Length];
        _treadPhase = new float[TrackedWheels.Length];
        // VIS-050 step 1: the geometry of the rut comes from the wheel that makes
        // it. A tracked wheel publishes its own tyre through the same metadata the
        // collision hull reads (VehicleController.WheelCollision), so the stamp can
        // no longer disagree with the tyre it is supposed to be the print of.
        for (var index = 0; index < TrackedWheels.Length; index++)
        {
            var wheel = TrackedWheels[index];
            _radius[index] = wheel is { } node && node.HasMeta("roadTyreRadius")
                ? node.GetMeta("roadTyreRadius").AsSingle() : WheelRadius;
            _tyreWidth[index] = wheel is { } typed && typed.HasMeta("roadTyreWidth")
                ? typed.GetMeta("roadTyreWidth").AsSingle() : DefaultTyreWidth;
            _rutWidth[index] = _tyreWidth[index] + 2f * SqueezedShoulder;
            SetMeta("vehicleTrackTyre" + index, FormattableString.Invariant(
                $"{wheel?.Name}:{_radius[index]:F4}:{_tyreWidth[index]:F4}:{_rutWidth[index]:F4}"));
        }
        SetMeta("vehicleTrackWidthSource", "tracked wheel roadTyreWidth metadata");
        SetMeta("vehicleTrackCentreErrorLimitMetres", CentreErrorLimitMetres);
        var quad = new PlaneMesh { Size = Vector2.One, Orientation = PlaneMesh.OrientationEnum.Y };
        _material = new ShaderMaterial { Shader = new Shader { Code = RutShader } };
        if (!VillageSeason.Winter)
            _material.SetShaderParameter("snow_tint", new Color(VillageSeason.Autumn ? "52412f" : "736244"));
        _material.SetShaderParameter("fade_near", FadeNear);
        _material.SetShaderParameter("fade_far", FadeFar);
        if (!PainterlyMaterialLibrary.SuppressTextureLoadsForHeadlessTests
            && ResourceLoader.Exists(SnowTexturePath)
            && ResourceLoader.Load<Texture2D>(SnowTexturePath) is { } texture)
            _material.SetShaderParameter("snow_texture", texture);
        _multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = quad,
            InstanceCount = QuadBudget
        };
        for (var index = 0; index < QuadBudget; index++) _multimesh.SetInstanceTransform(index, Hidden);
        var extent = FadeFar + 12f;
        _multimesh.CustomAabb = new Aabb(new Vector3(-extent, -40f, -extent), new Vector3(extent * 2f, 80f, extent * 2f));
        // TopLevel keeps the decal in world space while it is still freed with
        // the vehicle and hidden with it.
        AddChild(new MultiMeshInstance3D { Name = "VehicleSnowRuts", Multimesh = _multimesh, MaterialOverride = _material, TopLevel = true });
        // The soft footprint is local to the chassis, independent of the
        // persistent rut stamps. A shallow projection follows uneven snow
        // and leaves the road entirely when the chassis lifts clear.
        if (TrackedWheels.Length == 2 && PainterlyMaterialLibrary.SnowContactTexture() is { } shade)
        {
            AddChild(new Decal {
                Name = "ChassisShade", TextureAlbedo = shade, Size = new(2.52f,.45f,5.08f),
                Position = new(0,.01f,0), DistanceFadeEnabled = true, DistanceFadeBegin = 22f, DistanceFadeLength = 12f
            });
        }
        GD.Print($"vehicle-snow-tracks: segments=0 budget={QuadBudget}");
    }

    // Keep the prints in the parked car's world-space batch when the passenger
    // duplicate goes away. Only its moving hubs supply the actual contact path.
    internal void FollowArrival(Node3D ride)
    {
        if (_segments != 0 || _arrival is not null || NpcWalkSurface.For(this) is not { } street
            || ride.GetNodeOrNull<VehicleSnowTracks>("VehicleSnowTracks") is not { } source
            || source.TrackedWheels.Length != TrackedWheels.Length) return;
        _arrival = source;
        _arrivalStreet = street;
        Array.Clear(_hasLast);
        Array.Clear(_lastOffRoad);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (TrackedWheels.Length == 0) return;
        var dt = Mathf.Min((float)delta, .05f);
        if (dt <= 0f) return;
        _vehicle ??= FindVehicle();
        if (_vehicle is null || !GodotObject.IsInstanceValid(_vehicle) || !_vehicle.IsInsideTree()) return;
        var speed = _vehicle.Speed;
        var hubs = TrackedWheels;
        if (_arrival is { } source)
        {
            if (!VillageSeason.Winter || _vehicle.Visible || !IsInstanceValid(source) || !source.IsInsideTree())
            {
                _arrival = null;
                _arrivalStreet = null;
                _wasRolling = false;
                Array.Clear(_hasLast);
            }
            else
            {
                var gap = source.GlobalPosition - _vehicle.GlobalPosition;
                // Close the last chord under the wheels that will remain after exit.
                if (gap.X * gap.X + gap.Z * gap.Z > .0004f) hubs = source.TrackedWheels;
            }
        }
        var rolling = hubs != TrackedWheels || Mathf.Abs(speed) >= MinimumSpeed;
        var stopping = _wasRolling && !rolling;
        _wasRolling = rolling;
        var wheels = Mathf.Min(TrackedWheels.Length, _last.Length);
        var moved = false;
        for (var index = 0; index < wheels; index++)
        {
            var wheel = hubs[index];
            if (wheel is null || !GodotObject.IsInstanceValid(wheel)) continue;
            var position = wheel.GlobalPosition;
            var here = new Vector2(position.X, position.Z);
            var previousHub = _last[index];
            _last[index] = position;
            if (!_hasLast[index]) { _station[index] = here; _hasLast[index] = true; continue; }
            var previous = new Vector2(previousHub.X, previousHub.Z);
            var movement = here - previous;
            var distance = movement.Length();
            if (distance < .0001f && !stopping) continue;
            moved = true;
            // A passenger skip can still cut to the gate during braking.
            if (_arrival is not null && distance > StationSpacing)
            {
                _station[index] = here;
                _lastOffRoad[index] = null;
                continue;
            }
            // Session boundaries and debug spawns teleport the car; the previous
            // session's ruts are dropped exactly like the footprint window resets.
            if (distance > Mathf.Max(MaximumFrameTravel, Mathf.Abs(speed) * dt * 2f + .2f)) { ClearRuts(); return; }
            // The previous physics frame only guards teleports. Draw the
            // entire chord since the last station, including slow frames.
            var start = _station[index];
            var chord = here - start;
            if (!rolling)
            {
                // Finish a short parking manoeuvre once, including a stop
                // with no movement on the final physics tick.
                var tail = chord.Length();
                if (stopping && tail >= MinimumSegment)
                    TryStamp(index, position, start, here, tail, chord / tail);
                _station[index] = here;
                _lastOffRoad[index] = null;
                continue;
            }
            // A reversal between ticks can skip the stopped state entirely.
            // Finish at the previous contact before accumulating the return.
            var pending = previous - start;
            if (pending.Dot(movement) < 0f)
            {
                var tail = pending.Length();
                if (tail >= MinimumSegment)
                    TryStamp(index, previousHub, start, previous, tail, pending / tail);
                else _lastOffRoad[index] = null;
                _station[index] = start = previous;
                chord = movement;
            }
            if (chord.LengthSquared() < StationSpacing * StationSpacing) continue;
            _station[index] = here;
            var span = chord.Length();
            TryStamp(index, position, start, here, span, chord / span);
        }
        // Keep fading the old prints while travelling over packed roads or ice.
        if (moved && _segments > 0) UpdateWindow();
        if (hubs == TrackedWheels && _arrival is not null)
        {
            _arrival = null;
            _arrivalStreet = null;
        }
    }

    private VehicleController? FindVehicle()
    {
        for (var node = GetParent(); node is not null; node = node.GetParent())
            if (node is VehicleController controller) return controller;
        return null;
    }

    private bool TryStamp(int index, Vector3 wheelWorld, Vector2 previous, Vector2 here, float length, Vector2 direction)
    {
        var startOffRoad = _lastOffRoad[index];
        _lastOffRoad[index] = null;
        if (length < MinimumSegment || length > MaximumFrameTravel) return false;
        if (!WithinTerrain(here) || !WithinTerrain(previous)) return false;
        var hubHeight = wheelWorld.Y - _radius[index];
        float Surface(Vector2 p) => _arrivalStreet?.Height(new(p.X, 0f, p.Y))
            ?? AgentBAct1HeightField.CollisionGround(p.X, p.Y);
        var support = Surface(here);
        if (Mathf.Abs(hubHeight - support) > GroundTolerance) return false;
        var previousSupport = Surface(previous);
        if (Mathf.Abs(hubHeight - previousSupport) > GroundTolerance + .08f) return false;
        // The narrow footpath can be nearer than the centre of the wider road.
        bool OffRoad(Vector2 point) => _arrival is null ? OutsideLane(point)
            : !AgentBAct1HeightField.IsVillageRoadAt(point.X, point.Y, .05f);
        var offRoad = OffRoad(here);
        // Only the witnessed pull-over prints on packed snow. It never
        // crosses the verge; normal driving keeps the existing edge clipping.
        _lastOffRoad[index] = offRoad;
        var fromSnow = startOffRoad ?? OffRoad(previous);
        if (_arrival is not null ? offRoad || fromSnow : !offRoad && !fromSnow) return false;
        if (offRoad != fromSnow)
        {
            // Only crossing chords pay for refinement. Keep the snow-side
            // endpoint of the bracket, leaving < 3 cm on a standard chord.
            var snow = offRoad ? here : previous;
            var lane = offRoad ? previous : here;
            for (var step = 0; step < 4; step++)
            {
                var middle = (snow + lane) * .5f;
                if (OutsideLane(middle)) snow = middle;
                else lane = middle;
            }
            var edgeHeight = (float)AgentBAct1HeightField.CollisionGround(snow.X, snow.Y);
            if (Mathf.Abs(hubHeight - edgeHeight) > GroundTolerance) return false;
            if (offRoad) { previous = snow; previousSupport = edgeHeight; }
            else { here = snow; support = edgeHeight; }
            length = previous.DistanceTo(here);
            if (length < MinimumSegment) return false;
        }
        _iceSurfaces ??= (_vehicle?.GetParent() as VehicleFleet)?.IceSurfaces ?? new VehicleFleet.IceSurfaceIndex();
        if (_iceSurfaces.Contains(this, new(here.X, support, here.Y), rut: true)
            || _iceSurfaces.Contains(this, new(previous.X, previousSupport, previous.Y), rut: true)) return false;
        // VIS-016: the pressed pair is only drawn where the wheel actually travelled. The
        // straight segment between two wheel stations can cut the corner of a fence, a wall
        // or a stack; a rut that crosses one of those claims a drive that never happened, so
        // the stamp is dropped and the chain restarts on the next station.
        if (_vehicle is null || SnowTrackObstruction.CrossesSolid(GetWorld3D(), previous, here, hubHeight,
                _vehicle.GetRid(), _arrival is null ? null : _vehicle.GetNodeOrNull<InteractionTarget>("PhotoWorldNivaStop")))
        {
            _rejectedByObstruction++;
            SetMeta("vehicleTrackRejectedObstruction", _rejectedByObstruction);
            return false;
        }
        // VIS-050: the stamp is placed at the tyre's own contact line, and its
        // width is that tyre plus the squeezed shoulder. `rutWidth` comes from the
        // wheel metadata bound in _Ready, never from a second constant.
        var rutWidth = _rutWidth[index];
        var side = new Vector2(-direction.Y, direction.X) * (rutWidth * .5f);
        var rise = Surface(here - side) - Surface(here + side);
        // The parking apron changes crossfall within one tread segment.
        // Match both wheel stations so the downhill edge stays above the snow.
        if (_arrival is not null)
            rise = .5f * (rise + Surface(previous - side) - Surface(previous + side));
        var along = Mathf.Atan2(support - previousSupport, length);
        var roll = Mathf.Atan2(rise, rutWidth);
        var basis = new Basis(Vector3.Up, Mathf.Atan2(direction.X, direction.Y));
        basis = basis.Rotated(basis.X, -along);
        basis = basis.Rotated(basis.Z, roll);
        var midpoint = (previous + here) * .5f;
        // Scale along the tyre axes. World scaling swaps width and length
        // on east-west runs and shears diagonal tracks. Include the rise.
        var slopeLength = new Vector2(length, support - previousSupport).Length();
        var stamp = new Basis(basis.X * rutWidth, basis.Y, basis.Z * slopeLength);
        var transform = new Transform3D(stamp,
            new Vector3(midpoint.X, (support + previousSupport) * .5f + SurfaceOffset, midpoint.Y));
        var slot = _cursor;
        _cursor = (_cursor + 1) % QuadBudget;
        _multimesh.SetInstanceTransform(slot, transform);
        // The road wheel has 32 transverse blocks per revolution. Carry a
        // bounded phase per wheel across chords, unwinding it on reverse.
        // PlaneMesh lies in XZ; local -Z is the start of this chord.
        var pitch = Mathf.Tau * Mathf.Max(.1f, _radius[index]) / 32f;
        var tread = VehicleWheelGeometry.TreadSize(_tyreWidth[index]);
        var cycles = slopeLength / pitch;
        if (_vehicle is { } car && basis.Z.Dot(car.GlobalBasis.Z) > 0f) cycles = -cycles;
        var phase = _treadPhase[index];
        _multimesh.SetInstanceCustomData(slot, new Color(phase, cycles,
            tread.X / rutWidth, VillageSeason.Winter ? Mathf.Min(.42f, tread.Z / (2f * pitch)) : 0f));
        _treadPhase[index] = phase + cycles - Mathf.Floor(phase + cycles);
        var tint = .97f + .03f * Mathf.Sin(_metres * 2.3f + index);
        var opacity = 1f;
        if (_arrival is not null)
        {
            var hub = TrackedWheels[index].GlobalPosition;
            opacity = Mathf.Clamp((ArrivalMetres - previous.DistanceTo(new Vector2(hub.X, hub.Z))) / 1.4f, 0f, .95f);
            tint *= .60f;
        }
        _multimesh.SetInstanceColor(slot, new Color(tint, tint, tint, opacity));
        // VIS-050: keep the centre of the last print of every tracked wheel. The
        // rut is stamped at the midpoint of the segment the tyre itself travelled,
        // so this is the pair of numbers the contract is actually about: the print
        // centre and the contact centre must not drift apart laterally.
        _stampCentre[index] = midpoint;
        _hasStamp[index] = true;
        _stamps[index]++;
        _segments = Math.Min(_segments + 1, QuadBudget);
        _metres += length;
        SetMeta("vehicleTrackSegments", _segments);
        SetMeta("vehicleTrackMeters", _metres);
        return true;
    }

    /// <summary>
    /// VIS-050 measurement of the rut-versus-tyre relationship in the live scene:
    /// where each tracked wheel's contact is, where its last pressed print is, the
    /// lateral error between the two, and the rear track read both ways. Straight
    /// and turning drives use the same numbers, so the historical 1.43/2.21 m
    /// mismatch claim can be confirmed or dismissed from the runtime instead of
    /// from the report. Read-only; it queries nothing and allocates only the record
    /// a diagnostics caller asked for.
    /// </summary>
    public global::Godot.Collections.Dictionary DescribeTracks()
    {
        var wheels = new global::Godot.Collections.Array();
        Vector2? first = null;
        Vector2? second = null;
        for (var index = 0; index < TrackedWheels.Length; index++)
        {
            if (TrackedWheels[index] is not { } wheel || !GodotObject.IsInstanceValid(wheel)) continue;
            var contact = wheel.GlobalPosition;
            var here = new Vector2(contact.X, contact.Z);
            var row = new global::Godot.Collections.Dictionary
            {
                ["name"] = wheel.Name.ToString(),
                ["tyreRadiusMetres"] = _radius.Length > index ? _radius[index] : WheelRadius,
                ["tyreWidthMetres"] = _tyreWidth.Length > index ? _tyreWidth[index] : DefaultTyreWidth,
                ["rutWidthMetres"] = _rutWidth.Length > index ? _rutWidth[index] : DefaultTyreWidth + 2 * SqueezedShoulder,
                ["contact"] = new Vector3(here.X, contact.Y, here.Y).ToString(),
                ["stamps"] = _stamps.Length > index ? _stamps[index] : 0
            };
            if (_hasStamp.Length > index && _hasStamp[index])
            {
                var stamp = _stampCentre[index];
                row["lastPrintCentre"] = new Vector3(stamp.X, contact.Y, stamp.Y).ToString();
                // Perpendicular to the vehicle's own side axis: the lag along the
                // path is a station property, the lateral part is the defect.
                var side = _vehicle?.GlobalBasis.X ?? Vector3.Right;
                var delta = new Vector2(stamp.X - here.X, stamp.Y - here.Y);
                row["lateralErrorMetres"] = Mathf.Abs(delta.X * side.X + delta.Y * side.Z);
                row["alongErrorMetres"] = Mathf.Abs(delta.X * -(_vehicle?.GlobalBasis.Z.X ?? 0f)
                    + delta.Y * -(_vehicle?.GlobalBasis.Z.Z ?? 0f));
                if (first is null) first = stamp; else if (second is null) second = stamp;
            }
            wheels.Add(row);
        }
        var result = new global::Godot.Collections.Dictionary
        {
            ["schema"] = "urman.vehicle_snow_tracks.v1",
            ["budgetQuads"] = QuadBudget,
            ["stationSpacingMetres"] = StationSpacing,
            ["segments"] = _segments,
            ["metres"] = _metres,
            ["rejectedByObstruction"] = _rejectedByObstruction,
            ["centreErrorLimitMetres"] = CentreErrorLimitMetres,
            ["widthSource"] = "tracked wheel roadTyreWidth metadata",
            ["wheels"] = wheels
        };
        if (first is { } left && second is { } right)
        {
            result["rearPrintSeparationMetres"] = left.DistanceTo(right);
            if (TrackedWheels.Length >= 2
                && TrackedWheels[0] is { } a && TrackedWheels[1] is { } b
                && GodotObject.IsInstanceValid(a) && GodotObject.IsInstanceValid(b))
            {
                var pa = a.GlobalPosition; var pb = b.GlobalPosition;
                var separation = new Vector2(pa.X - pb.X, pa.Z - pb.Z).Length();
                result["rearTyreSeparationMetres"] = separation;
                result["separationErrorMetres"] = Mathf.Abs(separation - left.DistanceTo(right));
            }
        }
        return result;
    }

    private void UpdateWindow()
    {
        if (_vehicle is null) return;
        var origin = _vehicle.GlobalPosition;
        if (float.IsNaN(_fadeOrigin.X) || _fadeOrigin.DistanceTo(origin) > 1f)
        {
            _fadeOrigin = origin;
            _material.SetShaderParameter("fade_origin", origin);
        }
        if (float.IsNaN(_aabbOrigin.X)
            || new Vector2(_aabbOrigin.X - origin.X, _aabbOrigin.Z - origin.Z).Length() > AabbRefreshDistance)
        {
            _aabbOrigin = origin;
            var extent = FadeFar + 12f;
            _multimesh.CustomAabb = new Aabb(new Vector3(origin.X - extent, origin.Y - 40f, origin.Z - extent),
                new Vector3(extent * 2f, 80f, extent * 2f));
        }
    }

    internal void ResetForSession()
    {
        _arrival = null;
        _arrivalStreet = null;
        _fadeOrigin = _aabbOrigin = new Vector3(float.NaN, 0f, 0f);
        _rejectedByObstruction = 0;
        SetMeta("vehicleTrackRejectedObstruction", 0);
        ClearRuts();
    }

    private void ClearRuts()
    {
        for (var index = 0; index < _hasLast.Length; index++)
        { _hasLast[index] = false; _lastOffRoad[index] = null; }
        _wasRolling = false;
        Array.Clear(_treadPhase);
        for (var index = 0; index < _hasStamp.Length; index++)
        { _hasStamp[index] = false; _stampCentre[index] = Vector2.Zero; _stamps[index] = 0; }
        // Slots fill from zero until the ring is full.
        for (var index = 0; index < _segments; index++) _multimesh.SetInstanceTransform(index, Hidden);
        _cursor = 0;
        _segments = 0;
        _metres = 0f;
        SetMeta("vehicleTrackSegments", 0);
        SetMeta("vehicleTrackMeters", 0f);
    }

    private static bool OutsideLane(Vector2 point)
    {
        var road = AgentBAct1HeightField.RoadInfo(point.X, point.Y);
        return road.Distance > road.HalfWidth + .05f;
    }

    private static bool WithinTerrain(Vector2 point) =>
        point.X > AgentBAct1HeightField.MinX + 3f && point.X < AgentBAct1HeightField.MaxX - 3f
        && point.Y > AgentBAct1HeightField.MinZ + 3f && point.Y < AgentBAct1HeightField.MaxZ - 3f;

    // One material, one texture fetch: the trampled-snow albedo painted with
    // the same 0.90 + 0.12 * detail balance as PainterlyMaterialLibrary's snow
    // family. Soft edge alpha and a 32-58 m distance fade replace a per-stamp
    // mask write; nothing else is added to the low-spec frame.
    private const string RutShader = """
        shader_type spatial;
        render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_burley, specular_schlick_ggx;
        uniform sampler2D snow_texture : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform vec4 snow_tint : source_color = vec4(0.91, 0.93, 0.94, 1.0);
        uniform float snow_texture_scale = 1.6;
        uniform vec3 fade_origin = vec3(0.0);
        uniform float fade_near = 32.0;
        uniform float fade_far = 58.0;
        varying vec3 rut_world;
        varying vec4 rut_instance;
        varying vec4 tread;
        varying vec3 across_view;
        void vertex() {
            tread = vec4(INSTANCE_CUSTOM.x + (VERTEX.z + 0.5) * INSTANCE_CUSTOM.y,
                INSTANCE_CUSTOM.zw, VERTEX.x * 2.0);
            rut_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            vec3 axis = MODELVIEW_MATRIX[0].xyz;
            across_view = axis / max(length(axis), 0.001); // Unused slots have zero scale.
            rut_instance = COLOR;
            if (COLOR.a < 0.99) {
                float travel = (VERTEX.z + 0.5) * length(MODEL_MATRIX[2].xyz);
                rut_instance.a = smoothstep(0.0, 0.95, COLOR.a + travel / 1.4);
            }
        }
        void fragment() {
            vec3 detail = texture(snow_texture, rut_world.xz * snow_texture_scale).rgb;
            // Only winter arrivals have both a tread width in phase space
            // and the darker instance tint. Sample the same snow across joints.
            float fresh = step(0.001, tread.z) * (1.0 - step(0.8, rut_instance.r));
            float grain = smoothstep(0.44, 0.50, detail.r);
            float across = abs(tread.w) + fresh * (grain - 0.5) * 0.11;
            float edge = 1.0 - smoothstep(0.55, 1.0, across);
            float press = 1.0 - smoothstep(0.30, 0.72, across);
            ALBEDO = snow_tint.rgb * (vec3(0.90) + detail * 0.12)
                * mix(vec3(1.0), rut_instance.rgb, 0.35) * mix(1.0, 0.93, press);
            float rim = smoothstep(0.42, 0.63, across) * (1.0 - smoothstep(0.65, 0.88, across));
            ALBEDO *= 1.0 + 0.10 * rim * (1.0 - fresh) - 0.055 * press;
            ROUGHNESS = 0.84 + 0.10 * rim - 0.23 * press;
            // Fade fine grooves before their pitch falls below a few pixels.
            // The original snow sample breaks up the pressed edges.
            float footprint = fwidth(tread.x);
            float resolved = 1.0 - smoothstep(0.14, 0.44, footprint);
            float aa = clamp(footprint * 0.5, 0.025 + 0.045 * fresh, 0.22);
            float band = abs(fract(tread.x + 0.5) - 0.5);
            float block = 1.0 - smoothstep(tread.z - aa, tread.z + aa, band);
            float shoulder = 1.0 - smoothstep(tread.y - 0.08, tread.y + 0.04, across);
            float imprint = block * shoulder * resolved * step(0.001, tread.z);
            ALBEDO *= 1.0 - imprint * mix(0.045 + 0.035 * detail.r, 0.16 - 0.13 * grain, fresh);
            ROUGHNESS -= 0.11 * imprint;
            SPECULAR = 0.25;
            METALLIC = 0.0;
            float fade = 1.0 - smoothstep(fade_near, fade_far, distance(rut_world.xz, fade_origin.xz));
            ALPHA = edge * fade * rut_instance.a;
            if (fresh > 0.5) {
                // Let the packed road show through the hollow. The inner and
                // outer faces of each snow lip catch light from opposite sides.
                ALBEDO *= mix(vec3(0.87, 0.92, 0.98), vec3(0.75, 0.82, 0.92), press);
                ALPHA *= 0.51 + 0.13 * press + 0.12 * (0.5 - grain);
                float inner = smoothstep(0.34, 0.68, across);
                float outer = smoothstep(0.68, 0.94, across);
                float slope = 0.96 * inner * (1.0 - inner) - 0.60 * outer * (1.0 - outer);
                NORMAL = normalize(NORMAL - across_view * sign(tread.w) * slope * (0.7 + 0.45 * grain));
            }
        }
        """;
}
