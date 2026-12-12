using Godot;
using Urman.Core.Persistence;
using SurfaceArrays = Godot.Collections.Array;

namespace Urman.Godot;

// Only the loose lower edge moves. The kit's one existing skeleton still
// skins the entire garment, including its folded facing and fasteners.
internal partial class VillageGarmentMotion : VisibleOnScreenNotifier3D, IAccessibilitySettingsTarget
{
    private readonly record struct Cut(float Edge, float Pin, float Travel, string[] Panels);
    private static readonly Dictionary<ArrayMesh, ArrayMesh> Garments = new();
    private static readonly Vector2[] Directions = [new(1, 0), new(-.5f, .8660254f), new(-.5f, -.8660254f)];
    private const float FadeEnd = 11.5f; // Before even the near margin of LOD1.
    private MeshInstance3D[] _panels = [];
    private Node3D _actor = null!;
    private Skeleton3D _rig = null!;
    private AgentBAct1ExteriorLayer? _weather;
    private Cut _cut;
    private int _hip;
    private Vector3 _attachment;
    private Vector3? _shelterAnchor;
    private bool _sheltered, _underCover, _reduced, _prepared, _sampling;
    private float _elapsed, _phase, _airSample;
    private Vector2 _anchor, _speed, _wind, _fairWind, _swing, _velocity;
    private Vector3 _weights;

    internal static void ClearCache() => Garments.Clear();

    internal static void Attach(Node3D actor, MeshInstance3D[] selected, string id, string prefix, bool sheltered)
    {
        if (id is "prologue-mansur" or "aidar-first-person" or "police-duty-officer") return;
        MeshInstance3D? Worn(string piece)
        {
            var name = $"{prefix}_{piece}_LOD0";
            return selected.FirstOrDefault(mesh => mesh.Visible && mesh.Name == name);
        }

        // Match the visible costume after VillageFabric.WearLayer. The shop
        // apron covers the knit, whereas the clinic tunic replaces it.
        // All measurements are metres in village_tailor.py's bind pose.
        Cut cut = prefix switch
        {
            "Resident" => new(.862f, 1.010f, .010f, ["WorkJacket"]),
            "Gulsina" => new(.411f, .690f, .023f, ["Coat", "Skirt"]),
            "Mansur" => new(.832f, .981f, .010f, ["Coat", "CoatSkirt"]),
            "Tamara" => new(.823f, .968f, .009f, ["Coat", "Skirt"]),
            "Rinat" => new(.905f, 1.066f, .011f, ["Coat", "CoatSkirt"]),
            "PhoneGuy" => new(.936f, 1.068f, .007f, ["Coat", "CoatSkirt"]),
            "Alsu" when VillageFabric.IsAlsu(id) => new(.944f, 1.105f, .004f, ["Coat"]),
            "Alsu" => new(.964f, 1.152f, .006f, ["Coat", "CoatSkirt", "Sash"]),
            "Naila" when Worn("Apron") is not null => new(.589f, .868f, .017f, ["Apron"]),
            "Naila" when Worn("Clinic") is not null => new(.787f, .952f, .009f, ["Clinic"]),
            "Naila" => new(.935f, 1.056f, .006f, ["Coat", "CoatSkirt", "Sash"]),
            "TimurHazrat" when Worn("CoatSkirt")?.Mesh is { } robe =>
                new(robe.GetAabb().Position.Y, .72f, .024f, ["CoatSkirt", "Sash"]),
            _ => default
        };
        if (cut.Panels is null) return;
        var panels = new MeshInstance3D[cut.Panels.Length];
        for (int i = 0; i < panels.Length; i++)
        {
            var part = Worn(cut.Panels[i]);
            if (part?.Mesh is not ArrayMesh mesh || part.Skin is null || mesh.GetBlendShapeCount() != 0) return;
            panels[i] = part;
        }
        // A changed wardrobe should remain intact until its seam is reviewed.
        if (Mathf.Abs(panels.Min(p => p.Mesh.GetAabb().Position.Y) - cut.Edge) > .015f
            || panels[0].GetNodeOrNull<Skeleton3D>(panels[0].Skeleton) is not { } rig) return;
        int hip = rig.FindBone("pelvis");
        if (hip < 0) return;
        actor.AddChild(new VillageGarmentMotion
        {
            Name = "GarmentMotion", Aabb = new(new(-.39f, .26f, -.39f), new(.78f, 1.13f, .78f)),
            _actor = actor, _rig = rig, _hip = hip, _cut = cut, _panels = panels, _sheltered = sheltered,
            _attachment = rig.GetBoneGlobalRest(hip).Basis.Inverse() * (Vector3.Back * .13f),
            _phase = (TimberHomeStyle.StableHash(id) % 628) * .01f
        });
    }

    public override void _Ready()
    {
        SetProcess(false);
        AddToGroup(AccessibilityPresentation.TargetGroup);
        _reduced = GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { ReducedMotion: true };
        ScreenEntered += Activate;
        ScreenExited += Suspend;
    }

    private void Activate()
    {
        if (_reduced) return;
        _elapsed = _airSample = 0;
        SetProcess(true);
    }

    private void Suspend()
    {
        SetProcess(false);
        Rest();
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _reduced = settings.ReducedMotion;
        if (_reduced) Suspend();
        else if (IsOnScreen()) Activate();
    }

    private void Rest()
    {
        _sampling = false;
        _shelterAnchor = null;
        _swing = _speed = _velocity = Vector2.Zero;
        ApplyWeights(Vector3.Zero);
    }

    public override void _Process(double delta)
    {
        _elapsed += (float)delta;
        if (_elapsed < 1f / 30f) return;
        float dt = _elapsed;
        _elapsed = 0;
        var camera = GetViewport().GetCamera3D();
        var position = _actor.GlobalPosition;
        float distance = camera?.GlobalPosition.DistanceTo(position) ?? float.PositiveInfinity;
        if (distance >= FadeEnd || !_panels[0].IsVisibleInTree())
        {
            Rest();
            _elapsed = -.24f;
            return;
        }
        if (!_prepared && !PreparePanels())
        {
            QueueFree();
            return;
        }

        // Track the belt in the animated pose, including a turn on the spot.
        // Rebase after staging, a long pause or walking back into camera range.
        var belt = _rig.GlobalTransform * (_rig.GetBoneGlobalPose(_hip) * _attachment);
        var point = new Vector2(belt.X, belt.Z);
        var step = point - _anchor;
        _anchor = point;
        if (!_sampling || dt > .15f || step.LengthSquared() > .36f)
        {
            Rest();
            _sampling = true;
            _airSample = 0;
            return;
        }

        _phase += dt;
        _airSample -= dt;
        if (!_sheltered && _airSample <= 0)
        {
            _airSample = .42f;
            _wind = SampleWind(position, belt);
        }
        var speed = _speed.Lerp(step / dt, 1f - Mathf.Exp(-dt * 13f));
        var acceleration = (speed - _speed) / dt;
        _speed = speed;
        float gust = .69f + .21f * Mathf.Sin(_phase * 2.4f) + .10f * Mathf.Sin(_phase * 5.7f);
        var target = (_wind * gust - speed * .27f - acceleration * .052f).LimitLength(1f);
        // Damped oscillator with implicit velocity integration. The longer
        // folds of a dress take more time to settle than a short jacket.
        float frequency = _cut.Pin - _cut.Edge > .20f ? 12f : 17f;
        float stiffness = frequency * frequency;
        _velocity = (_velocity + (target - _swing) * (dt * stiffness))
            / (1f + dt * (1.22f * frequency + dt * stiffness));
        _swing = (_swing + _velocity * dt).LimitLength(1f);
        var local = _actor.GlobalBasis.Orthonormalized().Transposed() * new Vector3(_swing.X, 0, _swing.Y);
        var drift = new Vector2(local.X, local.Z) * (1f - Mathf.SmoothStep(7f, FadeEnd, distance));
        // Three directions 120 degrees apart cover the entire horizontal
        // plane. Subtract the smallest weight so their sum stays at most one.
        var w = new Vector3(drift.Dot(Directions[0]), drift.Dot(Directions[1]), drift.Dot(Directions[2]));
        w -= Vector3.One * Mathf.Min(w.X, Mathf.Min(w.Y, w.Z));
        ApplyWeights(w / Mathf.Max(3f, w.X + w.Y + w.Z));
    }

    private Vector2 SampleWind(Vector3 position, Vector3 belt)
    {
        if (_weather is null || !IsInstanceValid(_weather))
        {
            _shelterAnchor = null;
            if (GetTree().GetFirstNodeInGroup("act1_connected_world") is not Act1ConnectedWorld { IsBuilt: true } world)
                return Vector2.Zero;
            _weather = world.GetNodeOrNull<AgentBAct1ExteriorLayer>("Act1CoreWorldGreybox/AgentBExteriorWorld");
            // Warm seasons have an atmosphere profile but no snow emitter.
            if (_weather is not null && !VillageSeason.Winter)
            {
                var climate = VillageSeason.Exterior(false);
                _fairWind = climate.WindDirection * (climate.WindSpeed / (AtmosphereProfiles.AuthoredWindSpeed * 2.4f));
            }
        }
        if (_weather is null) return Vector2.Zero;
        // Shelter volumes are fixed after world construction. A breathing
        // animation moves the belt even on a stationary actor. Only walking
        // moves the root, while the wind itself can change at any time.
        if (_shelterAnchor is not { } last || last.DistanceSquaredTo(position) >= .01f)
        {
            _shelterAnchor = position;
            _underCover = _weather.IsPrecipitationSheltered(belt);
        }
        if (_underCover) return Vector2.Zero;
        if (!VillageSeason.Winter) return _fairWind;
        var air = _weather.ExteriorWindVector;
        return new Vector2(air.X, air.Z) / (AtmosphereProfiles.AuthoredWindSpeed * 1.6f);
    }

    private void ApplyWeights(Vector3 weights)
    {
        if (weights.IsEqualApprox(_weights)) return;
        _weights = weights;
        foreach (var panel in _panels)
            for (var i = 0; i < 3; i++)
                panel.SetBlendShapeValue(i, weights[i]);
    }

    private bool PreparePanels()
    {
        // Defer all geometry work until this actor is actually seen nearby.
        // Every instance of the same cut shares its immutable shape arrays.
        float centre = _panels[0].Mesh.GetAabb().GetCenter().X;
        // Prepare the entire set before changing any seam. The binding lives
        // on the instance; the original bone and weight arrays stay intact.
        foreach (var panel in _panels)
        {
            if (panel.Mesh is not ArrayMesh source || source.GetBlendShapeCount() != 0) return false;
            if (Garments.ContainsKey(source)) continue;
            var garment = BuildPanels(source, centre, _cut);
            if (garment is null) return false;
            Garments.Add(source, garment);
        }
        foreach (var panel in _panels)
        {
            var source = (ArrayMesh)panel.Mesh;
            var materials = new Material[source.GetSurfaceCount()];
            for (int i = 0; i < materials.Length; i++) materials[i] = panel.GetSurfaceOverrideMaterial(i);
            panel.Mesh = Garments[source];
            for (int i = 0; i < materials.Length; i++) panel.SetSurfaceOverrideMaterial(i, materials[i]);
        }
        return _prepared = true;
    }

    private static ArrayMesh? BuildPanels(ArrayMesh source, float centre, Cut cut)
    {
        var result = new ArrayMesh { BlendShapeMode = Mesh.BlendShapeMode.Normalized };
        result.AddBlendShape("HemSide");
        result.AddBlendShape("HemBack");
        result.AddBlendShape("HemFront");
        for (var s = 0; s < source.GetSurfaceCount(); s++)
        {
            using var arrays = source.SurfaceGetArrays(s);
            if (source.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles)
            {
                result.Dispose();
                return null;
            }
            var surface = new ClothBlendSurface(arrays);
            var points = surface.Points;
            using var side = Bend(Directions[0]);
            using var back = Bend(Directions[1]);
            using var front = Bend(Directions[2]);
            var shapes = new global::Godot.Collections.Array<SurfaceArrays> { side, back, front };
            using var shapesOwner = (global::Godot.Collections.Array)shapes;
            using var lods = Act1ConnectedWorld.MosqueSockSurfaceLods(source, s);
            var flags = source.SurfaceGetFormat(s) & Mesh.ArrayFormat.FlagUse8BoneWeights;
            result.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, shapes, lods, flags);
            if (result.GetSurfaceCount() != s + 1)
            {
                result.Dispose();
                return null;
            }
            result.SurfaceSetMaterial(s, source.SurfaceGetMaterial(s));
            result.SurfaceSetName(s, source.SurfaceGetName(s));

            SurfaceArrays Bend(Vector2 direction)
            {
                var vertices = new Vector3[points.Length];
                for (int i = 0; i < points.Length; i++)
                {
                    var p = points[i];
                    // The knit lining is tucked into the trousers 4 mm below
                    // the outer welt. Its next ring is above the pin line.
                    // Allow 1 mm for rounding on the actual stitched edge.
                    if (p.Y < cut.Edge - .001f || p.Y >= cut.Pin)
                    {
                        vertices[i] = p;
                        continue;
                    }
                    float x = p.X - centre;
                    float loose = (1f - Mathf.SmoothStep(cut.Edge, cut.Pin, p.Y))
                        * (1f - Mathf.SmoothStep(.275f, .32f, Mathf.Abs(x)));
                    // Same position field on every surface, including seam
                    // duplicates. Limit inward swing against the wearer's legs.
                    float facing = new Vector2(x / .21f, (p.Z + .03f) / .16f).LimitLength(1).Dot(direction);
                    float travel = 2f * cut.Travel * loose * (.72f + .28f * facing);
                    vertices[i] = p + new Vector3(direction.X, .085f, direction.Y) * travel;
                }
                return surface.Fold(vertices);
            }
        }
        return result;
    }
}
