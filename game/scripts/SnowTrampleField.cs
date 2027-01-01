using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>Session-only snow presentation. Never changes colliders, player motion or saves.</summary>
public partial class SnowTrampleField : Node3D
{
    private const float WindowExtent = 24f;
    private const float FootLateralOffset = .09f;
    // VIS-016: the impression is scaled from the shoe, not from a raster constant. Aidar is
    // a 19–20-year-old town dweller in an EU 43 last: 0.28 m sole, 0.11 m wide. The snow
    // squeezed out around the sole adds 12 mm, which is the size the field has been drawing
    // at (half-length .15, half-width .07), so nothing changes on screen — only the source
    // of the number, which is what the card asks for.
    private const float FootLength = .28f;
    private const float FootWidth = .11f;
    private const float SnowSqueeze = .012f;
    private const float PrintHalfLength = FootLength * .5f + SnowSqueeze;
    private const float PrintHalfWidth = FootWidth * .5f + SnowSqueeze * 1.5f;
    /// <summary>Raster reach of one stamp: 1.45 half-lengths, the band the ridge and the
    /// feathered rim of the print need.</summary>
    private const float PrintReach = PrintHalfLength * 1.45f;
    /// <summary>A step counts as walking on the trodden domestic lane when it lies inside a
    /// published access corridor: the snow there is already compacted by the same gate, the
    /// same threshold and the same woodpile, so it packs instead of printing fresh.</summary>
    private const float PackedCorridorMargin = .15f;
    private const int HighResolution = 1024;
    private const int LowResolution = 512;
    /// <summary>Impressions held in the presentation window. Existing budget, unchanged by
    /// VIS-016 and only measured.</summary>
    private const int WindowStampLimit = 512;
    // A stamp refresh must never cost a dropped frame: huge terrain triangles
    // stop subdividing at this cell count; centimetre detail lives in the mask.
    private const int MaximumDivisions = 20;
    private const int RefineEveryStamps = 2;
    private Image _mask = null!;
    private ImageTexture _texture = null!;
    private readonly List<(Vector2 Position, float Rotation, float Pack, float Height, float Depth)> _stamps = new();
    private readonly List<MeshInstance3D> _water = new();
    private readonly List<GroundSurface> _ground = new();
    private Vector2 _windowCentre;
    private Vector2? _lastPosition;
    private ulong _lastStrideContact;
    private float _fallbackTravel;
    private int _footSide = 1;
    private int _transformRevision = -1;
    private int _totalStamps;
    private int _companionStamps;
    private (Vector2 Foot, float Support, float Rotation, ulong Frame)? _companionLanding;
    private int _pendingRefineStamps;
    private int _refinedStampTotal;
    private bool _enabled = true;
    private bool _surfacesBound;
    private bool _hasSupportReference;
    private float _referenceSupport;
    private int _rejectedByHeight;
    private int _rejectedByObstruction;
    private int _packedCorridorStamps;
    private int _windowStampPeak;
    private ulong _sceneIdentity;
    private CpuParticles3D? _puffs;
    private FirstPersonController? _player;

    public override void _Ready()
    {
        SetMeta("presentationOnly", true);
        SetMeta("visualOnly", true);
        SetMeta("collisionOwner", "none");
        SetMeta("navigationOwner", "none");
        SetMeta("interactionOwner", "none");
        SetMeta("runtimeStateOwnership", "RuntimeBridge");
        SetMeta("snowTramplePolicy", "session-only height/normal/compaction; never saved");
        var resolution = PainterlyMaterialLibrary.LowQualityMaterials ? LowResolution : HighResolution;
        // Signed metres in R/G, support-height times coverage in B, coverage in A.
        _mask = Image.CreateEmpty(resolution, resolution, false, Image.Format.Rgbah);
        _mask.Fill(new Color(0f, 0f, 0f, 0f));
        _texture = ImageTexture.CreateFromImage(_mask);
        _puffs = BuildPuffs();
        AddChild(_puffs);
        SetMeta("snowTrampleResolution", resolution);
        SetMeta("snowTrampleStampCount", 0);
        // The final connected-world job prepares sources; standalone scenes
        // bind on their first supported step. A deferred Ready callback could
        // capture terrain between jobs, before the occupied-room cuts.
    }

    public void SetEnabled(bool enabled)
    {
        if (_enabled != enabled) ResetStep();
        _enabled = enabled;
        if (_puffs is not null) _puffs.Emitting = false;
        // VIS-016: the field follows the state of the scene it is presented in. Indoors,
        // during a cutscene or wherever the winter surface is switched off, no print from
        // the yard may stay lit under the player when snow presentation comes back.
        if (!enabled) ClearImpressions();
    }

    /// <summary>Session reset: every impression, its counters and the mask go back to empty.
    /// No persistent system is introduced — the field stays session-only by contract.</summary>
    private void ClearImpressions()
    {
        if (_stamps.Count == 0) { ResetStep(); return; }
        if (_mask is null || _texture is null) { _stamps.Clear(); ResetStep(); return; }
        _stamps.Clear();
        _pendingRefineStamps = 0;
        _refinedStampTotal = _totalStamps;
        foreach (var ground in _ground)
        {
            if (ground.Refined.Count == 0 || !IsInstanceValid(ground.Node)
                || ground.Node.Mesh != ground.Published) continue;
            ground.RestoreOriginal();
        }
        _hasSupportReference = false;
        ResetStep();
        Redraw(true);
        SetMeta("snowTrampleStampCount", _totalStamps - _companionStamps);
        SetMeta("snowTrampleWindowStamps", 0);
    }

    private bool _sliding;

    private void ResetStep()
    {
        _companionLanding = null;
        _sliding = false;
        _lastPosition = null;
        _fallbackTravel = 0f;
    }

    public override void _ExitTree()
    {
        if (_texture is not null) PainterlyMaterialLibrary.ReleaseSnowTrample(_texture);
        _texture?.Dispose();
        _mask?.Dispose();
    }

    internal void RecordCompanionLanding(Vector3 centre, Vector3 sole, float yaw, Rid body)
    {
        if (!_enabled || !_surfacesBound || !IsVisibleInTree() || !CanProcess() || IsQueuedForDeletion()
            || _player is null || !IsInstanceValid(_player) || _lastPosition is null
            || _player.SessionTransitionActive || _transformRevision != _player.PresentationTransformRevision)
            return;
        var foot = new Vector2(sole.X, sole.Z);
        var origin = new Vector2(centre.X, centre.Z);
        if (!TrySnowSupport(foot, out var support, sole.Y, body)
            || Mathf.Abs(support - sole.Y) > .01f
            || !SnowTrackObstruction.SupportMatches(support, centre.Y)
            || SnowTrackObstruction.CrossesSolid(GetWorld3D(), origin, foot, centre.Y, body)) return;
        // The rig faces local +Z, while the mask measures angles from +X in XZ.
        _companionLanding = (foot, support, Mathf.Pi * .5f - yaw, Engine.GetPhysicsFrames());
    }

    public override void _PhysicsProcess(double delta)
    {
        var before = _totalStamps;
        CollectLandings(delta);
        // Share a single mask upload and terrain refinement even on a joint step.
        if (_totalStamps != before) PublishLandings(_totalStamps - before);
    }

    private void CollectLandings(double delta)
    {
        if (!_enabled) return;
        if (_player is null || !IsInstanceValid(_player))
        {
            ResetStep();
            _hasSupportReference = false;
            _player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
            if (_player is null) return;
        }
        if (_transformRevision != _player.PresentationTransformRevision)
        {
            _transformRevision = _player.PresentationTransformRevision;
            _hasSupportReference = false;
            ResetStep();
        }
        var position = new Vector2(_player.GlobalPosition.X, _player.GlobalPosition.Z);
        if (!_player.IsOnFloor() || _player.ModalOpen || _player.VehicleControlled
            || _player.SessionTransitionActive || _player.IsClimbingLadder) { ResetStep(); return; }
        // VIS-016: a scene swap is a scene reset. The prints belong to the yard the player
        // walked, not to whatever is presented after a cutscene or a zone rebuild.
        var sceneIdentity = GetTree().CurrentScene?.GetInstanceId() ?? 0UL;
        if (sceneIdentity != _sceneIdentity) { _sceneIdentity = sceneIdentity; ClearImpressions(); }
        // Consume contacts even on rejected terrain. A step on a wooden porch
        // must never appear later on the first patch of snow.
        var contacts = _player.StrideContactCount;
        var landed = contacts > _lastStrideContact;
        _lastStrideContact = contacts;
        if (_lastPosition is not Vector2 previous) { _lastPosition = position; return; }
        _lastPosition = position;
        var movement = position - previous;
        var distance = movement.Length();
        var slideStart = _player.IsSliding && !_sliding;
        _sliding = _player.IsSliding;
        // Also reject direct debug teleports that bypass the shared spawn/load method.
        if (distance > Mathf.Max(.5f, _player.Velocity.Length() * (float)delta * 2f + .1f)) { ResetStep(); return; }
        // The actor may process just before or just after the field. Consume
        // the contact once, even when the player is standing still.
        if (_companionLanding is { } landing)
        {
            _companionLanding = null;
            if (Engine.GetPhysicsFrames() - landing.Frame <= 1 && VillageSeason.Winter && !GetTree().Paused)
            {
                AddStamp(landing.Foot, landing.Support, landing.Rotation);
                SetMeta("snowTrampleCompanionStamps", ++_companionStamps);
            }
        }
        if (distance < .0001f) return;
        if (_sliding)
        {
            _fallbackTravel = 0f;
            _hasSupportReference = false;
            if (slideStart && _puffs is not null && !_player.ReducedMotion
                && TrySnowSupport(position, out var snowY))
            {
                var lane = AgentBAct1HeightField.RoadInfo(position.X, position.Y);
                var powder = lane.Distance < lane.HalfWidth || SnowReliefStandard.InsideCorridor(position, PackedCorridorMargin)
                    ? .18f : LooseSnowAt(position, snowY);
                EmitPowder(position, snowY, -movement / distance, powder);
            }
            return;
        }
        // Body-less scenes don't advance the gait clock. Only those scenes
        // need a distance fallback; normal play shares the audio cadence.
        if (_player.BodyGroundTravelMeters == 0 && contacts == 0)
        {
            _fallbackTravel += distance;
            if (_fallbackTravel < _player.StrideStepMeters) return;
            _fallbackTravel %= _player.StrideStepMeters;
        }
        else if (!landed) return;
        var direction = movement / distance;
        var foot = position + new Vector2(-direction.Y, direction.X) * (_footSide * FootLateralOffset);
        if (!TrySnowSupport(foot, out var support)) { ResetStep(); return; }
        // VIS-016, height: K02 already refuses to read a trample field from a surface more
        // than 0.12 m away, so a print written there would only flicker or float. The step is
        // dropped and the reference re-based, which lets a real stair or porch change level
        // without inventing an impression on the way up.
        if (_hasSupportReference && !SnowTrackObstruction.SupportMatches(support, _referenceSupport))
        {
            _rejectedByHeight++;
            SetMeta("snowTrampleRejectedHeight", _rejectedByHeight);
            _referenceSupport = support;
            return;
        }
        _referenceSupport = support;
        _hasSupportReference = true;
        // VIS-016, obstruction: the foot and the previous foot can straddle the corner of a
        // fence, a wall or a stack between two frames. Nothing is drawn through an object.
        if (SnowTrackObstruction.CrossesSolid(GetWorld3D(), previous, foot, _player.GlobalPosition.Y,
                _player.GetRid()))
        {
            _rejectedByObstruction++;
            SetMeta("snowTrampleRejectedObstruction", _rejectedByObstruction);
            return;
        }
        _footSide = -_footSide;
        var rotation = Mathf.Atan2(direction.Y, direction.X);
        var loose = AddStamp(foot, support, rotation);
        SetMeta("snowTrampleLastFootSide", -_footSide);
        SetMeta("snowTrampleLastPosition", foot);
        SetMeta("snowTrampleLastRotation", rotation);
        if (_puffs is not null && !_player.ReducedMotion)
        {
            var pace = distance / Mathf.Max(.0001f, (float)delta * _player.WalkSpeed);
            var kick = Mathf.SmoothStep(.15f, 1.65f, pace);
            var lift = loose * (.45f + .55f * kick);
            // Eject behind the moving boot and a little outwards. The side
            // was advanced above, so the planted foot is the opposite one.
            var trail = -direction * (.25f + kick * .58f)
                - new Vector2(-direction.Y, direction.X) * (_footSide * .28f);
            EmitPowder(foot, support, trail, lift);
        }
    }

    private float AddStamp(Vector2 foot, float support, float rotation)
    {
        if (!_surfacesBound) BindSurfaces();
        var road = AgentBAct1HeightField.RoadInfo(foot.X, foot.Y);
        var packed = road.Distance < road.HalfWidth
            || SnowReliefStandard.InsideCorridor(foot, PackedCorridorMargin);
        if (packed) _packedCorridorStamps++;
        // Read the old CPU mask before stamping or moving its window. The same
        // heel strike lifts less powder on the return trip through a yard.
        var loose = packed ? .18f : LooseSnowAt(foot, support);
        var strength = .85f + .08f * Mathf.Sin(_totalStamps * 1.71f);
        _stamps.Add((foot, rotation, strength, support, packed ? .010f : .035f));
        _totalStamps++;
        return loose;
    }

    private void PublishLandings(int added)
    {
        var playerPosition = _player!.GlobalPosition;
        var position = new Vector2(playerPosition.X, playerPosition.Z);
        var rebuild = _stamps.Count == added || position.DistanceTo(_windowCentre) > WindowExtent * .2f;
        if (rebuild)
        {
            var pixel = WindowExtent / _mask.GetWidth();
            _windowCentre = (position / pixel).Floor() * pixel;
        }
        var half = WindowExtent * .5f - .4f;
        rebuild |= _stamps.RemoveAll(stamp => Mathf.Abs(stamp.Position.X - _windowCentre.X) > half
            || Mathf.Abs(stamp.Position.Y - _windowCentre.Y) > half) > 0;
        // ponytail: at most 512 recent impressions in the 24 m presentation window.
        // VIS-016 measures that limit instead of raising it: the peak is what the window
        // really holds while the player walks, and the budget never grows silently.
        Vector2? expired = null;
        if (_stamps.Count > WindowStampLimit)
        {
            if (!rebuild && _stamps.Count == WindowStampLimit + 1)
                expired = _stamps[0].Position;
            else
                rebuild = true;
            _stamps.RemoveRange(0, _stamps.Count - WindowStampLimit);
        }
        if (_stamps.Count > _windowStampPeak)
        {
            _windowStampPeak = _stamps.Count;
            SetMeta("snowTrampleWindowStampPeak", _windowStampPeak);
        }
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        Redraw(rebuild, expired, added);
        var redrawn = System.Diagnostics.Stopwatch.GetTimestamp();
        _pendingRefineStamps += added;
        if (rebuild || expired.HasValue || _pendingRefineStamps >= RefineEveryStamps)
        {
            RefineGround(rebuild || expired.HasValue);
            _pendingRefineStamps = 0;
        }
        SetMeta("snowTrampleRedrawMs", System.Diagnostics.Stopwatch.GetElapsedTime(started, redrawn).TotalMilliseconds);
        SetMeta("snowTrampleMeshMs", System.Diagnostics.Stopwatch.GetElapsedTime(redrawn).TotalMilliseconds);
        SetMeta("snowTrampleUpdateMs", System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        SetMeta("snowTrampleWindowCentre", _windowCentre);
        // This count and the last boot diagnostics follow the player's stride.
        SetMeta("snowTrampleStampCount", _totalStamps - _companionStamps);
        SetMeta("snowTrampleWindowStamps", _stamps.Count);
        SetMeta("snowTramplePackedCorridorStamps", _packedCorridorStamps);
    }

    private void EmitPowder(Vector2 foot, float support, Vector2 trail, float lift)
    {
        if (_puffs is not null)
        {
            _puffs.Direction = new Vector3(trail.X, 1f, trail.Y).Normalized();
            _puffs.InitialVelocityMin = .09f + lift * .26f;
            _puffs.InitialVelocityMax = .24f + lift * .66f;
            _puffs.ScaleAmountMin = .12f + lift * .38f;
            _puffs.ScaleAmountMax = .29f + lift * .91f;
            _puffs.Lifetime = .17 + lift * .38;
            _puffs.GlobalPosition = new Vector3(foot.X, support + .025f, foot.Y);
            _puffs.Restart();
            _puffs.Emitting = true;
        }
    }

    private bool TrySnowSupport(Vector2 point, out float height, float? soleY = null, Rid? walker = null)
    {
        height = 0;
        var origin = new Vector3(point.X, (soleY ?? _player!.GlobalPosition.Y) + .25f, point.Y);
        // Caller-owned copies only: Create(), the exclude Array and
        // IntersectRay() each hand out fresh ref-counted values, and the query
        // already consumed the list, so releasing them changes no hit value.
        using var ray = PhysicsRayQueryParameters3D.Create(origin, origin - Vector3.Up * .65f, 1u);
        var exclude = new global::Godot.Collections.Array<Rid> { _player!.GetRid() };
        if (walker is { } bodyRid) exclude.Add(bodyRid);
        using var excludeOwner = (global::Godot.Collections.Array)exclude;
        ray.Exclude = exclude;
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
        if (hit.Count == 0 || hit["collider"].AsGodotObject() is not Node body
            || body.GetMeta("collisionOwner", "").AsString() != "act1-exterior-terrain"
            || hit["normal"].AsVector3().Y < .7f) return false;
        height = hit["position"].AsVector3().Y;
        if (!_surfacesBound) BindSurfaces();
        foreach (var water in _water)
        {
            if (!water.IsVisibleInTree()) continue;
            var box = water.GlobalTransform * water.GetAabb();
            if (point.X >= box.Position.X && point.X <= box.End.X && point.Y >= box.Position.Z
                && point.Y <= box.End.Z && box.End.Y >= height - .03f && box.Position.Y < height + .4f) return false;
        }
        return true;
    }

    private float LooseSnowAt(Vector2 foot, float support)
    {
        if (_stamps.Count == 0) return 1f;
        var size = _mask.GetWidth();
        var uv = (foot - _windowCentre) / WindowExtent + Vector2.One * .5f;
        if (uv.X < 0 || uv.Y < 0 || uv.X >= 1 || uv.Y >= 1) return 1f;
        var old = _mask.GetPixel((int)(uv.X * size), (int)(uv.Y * size));
        if (old.A < .01f || !SnowTrackObstruction.SupportMatches(support, old.B / old.A)) return 1f;
        return Mathf.Lerp(1f, .18f, Mathf.Clamp(old.A, 0f, 1f));
    }

    private void Redraw(bool rebuild, Vector2? expired = null, int added = 1)
    {
        if (rebuild) _mask.Fill(new Color(0f, 0f, 0f, 0f));
        var size = _mask.GetWidth();
        var pixel = WindowExtent / size;
        var origin = _windowCentre - Vector2.One * (WindowExtent * .5f);
        var minimum = rebuild ? 0f : GetMeta("snowTrampleMinHeight", 0f).AsSingle();
        var maximum = rebuild ? 0f : GetMeta("snowTrampleMaxHeight", 0f).AsSingle();
        var radius = Mathf.CeilToInt(PrintReach / pixel);
        var window = new Rect2I(0, 0, size, size);
        Rect2I Bounds(Vector2 point) => new((int)point.X - radius, (int)point.Y - radius,
            radius * 2 + 1, radius * 2 + 1);
        // Compaction depends on earlier prints at the same pixel only. Replay
        // survivors in order inside the expired footprint, then add the new
        // print once across its entire area. Keep conservative height bounds
        // until the window moves, as for other incremental updates.
        var replay = window;
        if (!rebuild && expired is { } position)
        {
            replay = Bounds((position - origin) / pixel).Intersection(window);
            _mask.FillRect(replay, new Color(0f, 0f, 0f, 0f));
        }
        var firstNew = _stamps.Count - added;
        for (var index = rebuild || expired.HasValue ? 0 : firstNew; index < _stamps.Count; index++)
        {
            var stamp = _stamps[index];
            var centre = (stamp.Position - origin) / pixel;
            var area = Bounds(centre).Intersection(index >= firstNew ? window : replay);
            if (!area.HasArea()) continue;
            var cosine = Mathf.Cos(stamp.Rotation);
            var sine = Mathf.Sin(stamp.Rotation);
            for (var y = area.Position.Y; y < area.End.Y; y++)
            for (var x = area.Position.X; x < area.End.X; x++)
            {
                var offset = (new Vector2(x + .5f, y + .5f) - centre) * pixel;
                var along = (offset.X * cosine + offset.Y * sine) / PrintHalfLength;
                var across = (-offset.X * sine + offset.Y * cosine) / PrintHalfWidth;
                var along2 = along * along;
                var across2 = across * across;
                var distance4 = along2 * along2 + across2 * across2;
                if (distance4 >= 1.35f * 1.35f * 1.35f * 1.35f) continue;
                var edge = Mathf.Sqrt(Mathf.Sqrt(distance4));
                var sole = 1f - Mathf.SmoothStep(.7f, 1f, edge);
                var ridge = Mathf.Sin(Mathf.Clamp((edge - 1f) / .35f, 0, 1) * Mathf.Pi);
                var old = _mask.GetPixel(x, y);
                var coverage = Mathf.Clamp(old.A + Mathf.Max(sole, ridge) * stamp.Pack, 0, 1);
                var depression = Mathf.Min(old.R, -stamp.Depth * Mathf.Clamp(old.A + sole * stamp.Pack, 0, 1) * sole);
                var raised = sole > .05f ? 0 : Mathf.Max(old.G, ridge * .012f * stamp.Pack);
                if (depression < -.05f || depression > 0f || raised < 0f || raised > .02f)
                    throw new InvalidOperationException("Snow presentation height exceeds its centimetre bounds.");
                minimum = Mathf.Min(minimum, depression); maximum = Mathf.Max(maximum, raised);
                _mask.SetPixel(x, y, new Color(depression, raised, stamp.Height * coverage, coverage));
            }
        }
        SetMeta("snowTrampleMinHeight", minimum);
        SetMeta("snowTrampleMaxHeight", maximum);
        _texture.Update(_mask);
        PainterlyMaterialLibrary.SetSnowTrample(_texture, origin, WindowExtent);
    }

    private static IEnumerable<MeshInstance3D> Meshes(Node node)
    {
        var count = node.GetChildCount();
        for (var index = 0; index < count; index++)
        {
            var child = node.GetChild(index);
            if (child is MeshInstance3D mesh) yield return mesh;
            foreach (var nested in Meshes(child)) yield return nested;
        }
    }

    private void BindSurfaces() => PrepareSurfaces(GetTree().Root);

    // The connected-world builder knows when all terrain owners are final and
    // supplies its own root. Standalone scenes retain the first-step fallback.
    internal void PrepareSurfaces(Node scope)
    {
        if (_surfacesBound) return;
        foreach (var mesh in Meshes(scope))
        {
            if (mesh.Mesh is not ArrayMesh original || !mesh.IsVisibleInTree()) continue;
            for (var s = 0; s < original.GetSurfaceCount(); s++)
            {
                if (mesh.GetActiveMaterial(s)?.GetMeta("snowTrampleBlocked", false).AsBool() == true) _water.Add(mesh);
            }
            var name = mesh.Name.ToString();
            if ((name == "Terrain_Main" || name.StartsWith("Road_", StringComparison.Ordinal))
                && mesh.GetMeta("supportOwner", "").AsString() == "AgentB_TerrainCollision")
                _ground.Add(new GroundSurface(mesh, original));
        }
        PainterlyMaterialLibrary.PrepareTrampleMaterials();
        _surfacesBound = true;
    }

    // Subdivide the existing mesh only where the field needs vertices. The
    // collider is never touched; untouched triangles retain their original data.
    // Reused serially across surfaces. Neither scratch collection is published.
    private readonly HashSet<(int Surface, int Triangle)> _selectionScratch = new();
    private readonly List<(int Start, int Divisions)> _splitScratch = new();
    private const int BoundsBlockSize = 64;

    private sealed class GroundSurface
    {
        public readonly MeshInstance3D Node;
        public readonly ArrayMesh Original;
        public ArrayMesh Published;
        public readonly List<(Vector3[] Vertices, Vector3[] Normals, Vector2[] Uv, Color[] Colors, int[] Indices)> Surfaces = new();
        public readonly List<(Vector3 Min, Vector3 Max)[]> Bounds = new();
        public readonly List<(Vector3 Min, Vector3 Max)[]> Blocks = new();
        public readonly List<(int Surface, int Triangle)> InWindow = new();
        public Vector2? Window;
        public readonly HashSet<(int Surface, int Triangle)> Refined = new();
        private Transform3D _boundsTransform;
        public GroundSurface(MeshInstance3D node, ArrayMesh original)
        {
            Node = node; Original = Published = original;
            for (var s = 0; s < original.GetSurfaceCount(); s++)
            {
                // SurfaceGetArrays builds a new Array on every call, and each
                // As*Array() below already copied its Variant out of it, so the
                // wrapper is ours to release. Surface values are unchanged.
                using var a = original.SurfaceGetArrays(s);
                var v = a[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var indices = a[(int)Mesh.ArrayType.Index].AsInt32Array();
                if (indices.Length == 0) indices = Enumerable.Range(0, v.Length).ToArray();
                Surfaces.Add((v, a[(int)Mesh.ArrayType.Normal].AsVector3Array(),
                    a[(int)Mesh.ArrayType.TexUV].AsVector2Array(), a[(int)Mesh.ArrayType.Color].AsColorArray(), indices));
            }
            RefreshBounds();
        }

        public void RestoreOriginal()
        {
            var previous = Published;
            Node.Mesh = Published = Original;
            Refined.Clear();
            if (previous != Original) previous.Dispose();
        }

        public bool RefreshBounds()
        {
            var transform = Node.GlobalTransform;
            if (Bounds.Count == Surfaces.Count && transform == _boundsTransform) return false;
            _boundsTransform = transform;
            Window = null;
            Bounds.Clear();
            Blocks.Clear();
            foreach (var data in Surfaces)
            {
                var bounds = new (Vector3 Min, Vector3 Max)[data.Indices.Length / 3];
                for (var t = 0; t < data.Indices.Length; t += 3)
                {
                    var a = transform * data.Vertices[data.Indices[t]];
                    var b = transform * data.Vertices[data.Indices[t + 1]];
                    var c = transform * data.Vertices[data.Indices[t + 2]];
                    bounds[t / 3] = (a.Min(b).Min(c), a.Max(b).Max(c));
                }
                Bounds.Add(bounds);
                // Preserve index order and include the whole triangle, even if
                // its vertices span a road or several terrain tiles.
                var blocks = new (Vector3 Min, Vector3 Max)[(bounds.Length + BoundsBlockSize - 1) / BoundsBlockSize];
                for (var block = 0; block < blocks.Length; block++)
                {
                    var first = block * BoundsBlockSize;
                    var end = Math.Min(first + BoundsBlockSize, bounds.Length);
                    var (lo, hi) = bounds[first];
                    for (var i = first + 1; i < end; i++)
                    {
                        lo = lo.Min(bounds[i].Min);
                        hi = hi.Max(bounds[i].Max);
                    }
                    blocks[block] = (lo, hi);
                }
                Blocks.Add(blocks);
            }
            return true;
        }
    }

    private void RefineGround(bool rebuild)
    {
        var triangleCount = 0;
        // Both diagnostics below describe a rebuild. RefineGround is called every
        // physics tick while the player moves, so the list is created only when a
        // ground is actually rebuilt and the two metadata writes - each a native
        // SetMeta call - happen only then as well. The capture test that prints
        // snowTrampleGeometry therefore keeps the last rebuild's value instead of
        // seeing it cleared on the next non-rebuilding tick.
        List<string>? counts = null;
        for (var groundIndex = 0; groundIndex < _ground.Count; groundIndex++)
        {
            var ground = _ground[groundIndex];
            if (!GodotObject.IsInstanceValid(ground.Node) || !ground.Node.IsInsideTree()
                || ground.Node.Mesh is not ArrayMesh current) continue;
            var sourceChanged = current != ground.Published;
            if (sourceChanged)
            {
                // An authoritative cut/regrade replaced our previous output.
                // Keep that entire new surface, including every earlier cut,
                // instead of rebuilding the pre-cut cached terrain over it.
                ground = new GroundSurface(ground.Node, current);
                _ground[groundIndex] = ground;
            }
            var reselect = sourceChanged || ground.RefreshBounds() || rebuild;
            // Only refresh the broad phase when terrain or the 24 m window moves.
            if (ground.Window != _windowCentre)
            {
                ground.Window = _windowCentre;
                ground.InWindow.Clear();
                var half = WindowExtent * .5f;
                var minX = _windowCentre.X - half;
                var maxX = _windowCentre.X + half;
                var minZ = _windowCentre.Y - half;
                var maxZ = _windowCentre.Y + half;
                for (var s = 0; s < ground.Bounds.Count; s++)
                {
                    var bounds = ground.Bounds[s];
                    var blocks = ground.Blocks[s];
                    for (var block = 0; block < blocks.Length; block++)
                    {
                        var (lo, hi) = blocks[block];
                        if (lo.X > maxX || hi.X < minX || lo.Z > maxZ || hi.Z < minZ) continue;
                        var first = block * BoundsBlockSize;
                        var end = Math.Min(first + BoundsBlockSize, bounds.Length);
                        for (var i = first; i < end; i++)
                        {
                            var (a, b) = bounds[i];
                            if (a.X > maxX || b.X < minX || a.Z > maxZ || b.Z < minZ) continue;
                            ground.InWindow.Add((s, i * 3));
                        }
                    }
                }
            }
            var selected = reselect ? _selectionScratch : ground.Refined;
            if (reselect) selected.Clear();
            var priorCount = ground.Refined.Count;
            var pending = Math.Min(_stamps.Count, _totalStamps - _refinedStampTotal);
            var stampStart = reselect ? 0 : _stamps.Count - pending;
            var transform = ground.Node.GlobalTransform;
            foreach (var (s, t) in ground.InWindow)
            {
                if (!reselect && selected.Contains((s, t))) continue;
                var (min, max) = ground.Bounds[s][t / 3];
                for (var stampIndex = stampStart; stampIndex < _stamps.Count; stampIndex++)
                {
                    var stamp = _stamps[stampIndex];
                    if (stamp.Position.X < min.X - .27f || stamp.Position.X > max.X + .27f
                        || stamp.Position.Y < min.Z - .27f || stamp.Position.Y > max.Z + .27f) continue;
                    selected.Add((s, t));
                    break;
                }
            }
            if (reselect)
            {
                if (selected.SetEquals(ground.Refined)) continue;
                ground.Refined.Clear();
                ground.Refined.UnionWith(selected);
            }
            else if (priorCount == selected.Count) continue;
            if (selected.Count == 0)
            {
                // The last imprint left this surface. Restore the authoritative
                // mesh (including any later terrain cut) without copying it.
                ground.RestoreOriginal();
                continue;
            }
            var previousCount = triangleCount;
            var rebuilt = new ArrayMesh();
            for (var s = 0; s < ground.Surfaces.Count; s++)
            {
                var data = ground.Surfaces[s];
                // Count just the touched faces before allocating. A full terrain
                // copy followed by List growth and ToArray used to triple the
                // largest buffers on the same physics tick as the footprint.
                var splits = _splitScratch;
                splits.Clear();
                var vertexCount = data.Vertices.Length;
                var indexCount = data.Indices.Length;
                foreach (var (surface, t) in selected)
                {
                    if (surface != s) continue;
                    var a = data.Vertices[data.Indices[t]];
                    var b = data.Vertices[data.Indices[t + 1]];
                    var c = data.Vertices[data.Indices[t + 2]];
                    var edge = Mathf.Max((transform.Basis * (a - b)).Length(),
                        Mathf.Max((transform.Basis * (b - c)).Length(), (transform.Basis * (c - a)).Length()));
                    var n = Math.Clamp(Mathf.CeilToInt(edge / .06f), 1, MaximumDivisions);
                    splits.Add((t, n));
                    vertexCount += (n + 1) * (n + 2) / 2;
                    indexCount += 3 * (n * n - 1);
                }
                splits.Sort(static (a, b) => a.Start.CompareTo(b.Start));
                var vertices = new Vector3[vertexCount];
                var normals = new Vector3[vertexCount];
                var uv = data.Uv.Length == 0 ? Array.Empty<Vector2>() : new Vector2[vertexCount];
                var colors = data.Colors.Length == 0 ? Array.Empty<Color>() : new Color[vertexCount];
                var indices = new int[indexCount];
                data.Vertices.CopyTo(vertices, 0);
                if (data.Normals.Length == 0) Array.Fill(normals, Vector3.Up, 0, data.Vertices.Length);
                else data.Normals.CopyTo(normals, 0);
                data.Uv.CopyTo(uv, 0);
                data.Colors.CopyTo(colors, 0);
                var vertex = data.Vertices.Length;
                var read = 0;
                var write = 0;
                foreach (var (t, divisions) in splits)
                {
                    // Untouched runs retain the source indices and face order.
                    Array.Copy(data.Indices, read, indices, write, t - read);
                    write += t - read;
                    read = t + 3;
                    var i0 = data.Indices[t]; var i1 = data.Indices[t + 1]; var i2 = data.Indices[t + 2];
                    var a = data.Vertices[i0]; var b = data.Vertices[i1]; var c = data.Vertices[i2];
                    var first = vertex;
                    int Index(int u, int v) => first + u * (divisions + 1) - u * (u - 1) / 2 + v;
                    for (var u = 0; u <= divisions; u++)
                    for (var v = 0; v <= divisions - u; v++)
                    {
                        var wb = (float)u / divisions; var wc = (float)v / divisions; var wa = 1f - wb - wc;
                        vertices[vertex] = a * wa + b * wb + c * wc;
                        normals[vertex] = (normals[i0] * wa + normals[i1] * wb + normals[i2] * wc).Normalized();
                        if (uv.Length > 0) uv[vertex] = uv[i0] * wa + uv[i1] * wb + uv[i2] * wc;
                        if (colors.Length > 0) colors[vertex] = colors[i0] * wa + colors[i1] * wb + colors[i2] * wc;
                        vertex++;
                    }
                    for (var u = 0; u < divisions; u++)
                    for (var v = 0; v < divisions - u; v++)
                    {
                        indices[write++] = Index(u, v);
                        indices[write++] = Index(u + 1, v);
                        indices[write++] = Index(u, v + 1);
                        if (u + v < divisions - 1)
                        {
                            indices[write++] = Index(u + 1, v);
                            indices[write++] = Index(u + 1, v + 1);
                            indices[write++] = Index(u, v + 1);
                        }
                    }
                }
                Array.Copy(data.Indices, read, indices, write, data.Indices.Length - read);
                triangleCount += indexCount / 3;
                // Locally built arrays: AddSurfaceFromArrays copies every entry
                // into the mesh's own buffers (surface_get_arrays rebuilds the
                // Array from that data), so releasing this changes no mesh value.
                using var arrays = new global::Godot.Collections.Array();
                arrays.Resize((int)Mesh.ArrayType.Max);
                arrays[(int)Mesh.ArrayType.Vertex] = vertices;
                arrays[(int)Mesh.ArrayType.Normal] = normals;
                arrays[(int)Mesh.ArrayType.Index] = indices;
                if (uv.Length > 0) arrays[(int)Mesh.ArrayType.TexUV] = uv;
                if (colors.Length > 0) arrays[(int)Mesh.ArrayType.Color] = colors;
                rebuilt.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                rebuilt.SurfaceSetMaterial(s, ground.Original.SurfaceGetMaterial(s));
            }
            var previous = ground.Node.Mesh;
            ground.Node.Mesh = rebuilt;
            ground.Published = rebuilt;
            if (previous != ground.Original) previous?.Dispose();
            ground.Node.ExtraCullMargin = .06f;
            counts ??= [];
            counts.Add($"{ground.Node.Name}:{triangleCount - previousCount}");
        }
        if (counts is not null)
        {
            SetMeta("snowTrampleRebuiltTriangles", triangleCount);
            SetMeta("snowTrampleGeometry", string.Join(",", counts));
        }
        _refinedStampTotal = _totalStamps;
    }

    private static CpuParticles3D BuildPuffs()
    {
        var quad = WinterParticleSurfaces.Snow(.09f, .44f);
        return new CpuParticles3D
        {
            Name = "SnowStepPuffs",
            ColorRamp = WinterParticleSurfaces.Fade(),
            Amount = 10,
            OneShot = true,
            Explosiveness = 0.96f,
            Lifetime = 0.55,
            LocalCoords = false,
            Mesh = quad,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = .023f,
            Direction = new Vector3(0f, 1f, 0f),
            Spread = 55f,
            Gravity = new Vector3(0f, -1.6f, 0f),
            InitialVelocityMin = 0.35f,
            InitialVelocityMax = 0.9f,
            ScaleAmountMin = 0.5f,
            ScaleAmountMax = 1.2f,
            Emitting = false
        };
    }
}
