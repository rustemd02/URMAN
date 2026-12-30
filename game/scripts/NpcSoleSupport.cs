using System.Runtime.CompilerServices;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

// The street mesh is a few centimetres above the collision triangles and has
// raised shoulders. Keep a local index of the actual rendered lanes, per world.
internal sealed class NpcWalkSurface
{
    private readonly record struct Face(Vector3 A, Vector2 U, Vector2 V, float RiseB, float RiseC, string? Path);
    private readonly Dictionary<Vector2I, List<Face>> _cells = new();
    private readonly Dictionary<string, HashSet<Vector2I>> _pathCells = new();

    internal static NpcWalkSurface? For(Node node)
    {
        for (Node? current = node; current != null; current = current.GetParent())
            if (current is Act1ConnectedWorld world) return world.NpcStreets;
        return null;
    }

    private static Vector2I Cell(Vector3 p) => new(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Z));

    // Address approaches can be replaced while the village stays loaded.
    // Retire only that path, retaining other ribbons sharing the same cells.
    internal void RemovePath(string id)
    {
        if (!_pathCells.Remove(id, out var cells)) return;
        foreach (var cell in cells)
        {
            var faces = _cells[cell];
            faces.RemoveAll(face => face.Path == id);
            if (faces.Count == 0) _cells.Remove(cell);
        }
    }

    internal readonly List<MeshInstance3D> PendingPaving = [];

    internal void Add(MeshInstance3D lane, string? path = null, IReadOnlyList<Vector3>? vertices = null)
    {
        HashSet<Vector2I>? touched = null;
        if (path != null) _pathCells[path] = touched = new HashSet<Vector2I>();
        var transform = lane.GlobalTransform;
        vertices ??= lane.Mesh.GetFaces();
        for (var i = 0; i < vertices.Count; i += 3)
        {
            var a = transform * vertices[i];
            var b = transform * vertices[i + 1];
            var c = transform * vertices[i + 2];
            AddFace(a, b, c, path, touched);
        }
    }

    // Consume the same CPU buffers that were just uploaded to the renderer.
    internal void AddIndexed(Transform3D transform, List<Vector3> positions, List<int> indices, string? path = null)
    {
        HashSet<Vector2I>? touched = null;
        if (path != null) _pathCells[path] = touched = new HashSet<Vector2I>();
        for (int i = 0; i < indices.Count; i += 3)
            AddFace(transform * positions[indices[i]], transform * positions[indices[i+1]],
                transform * positions[indices[i+2]], path, touched);
    }

    private void AddFace(Vector3 a, Vector3 b, Vector3 c, string? path, HashSet<Vector2I>? touched)
    {
        var ab = b - a;
        var ac = c - a;
        var det = ab.X * ac.Z - ab.Z * ac.X;
        if (Mathf.Abs(det) < .000001f) return;
        var face = new Face(a, new Vector2(ac.Z, -ac.X) / det, new Vector2(-ab.Z, ab.X) / det, ab.Y, ac.Y, path);
        var min = Cell(a.Min(b).Min(c));
        var max = Cell(a.Max(b).Max(c));
        for (var z = min.Y; z <= max.Y; z++)
        for (var x = min.X; x <= max.X; x++)
        {
            var cell = new Vector2I(x, z);
            if (!_cells.TryGetValue(cell, out var faces)) _cells[cell] = faces = [];
            faces.Add(face);
            touched?.Add(cell);
        }
    }

    internal float Height(Vector3 p)
    {
        var y = AgentBAct1HeightField.CollisionGround(p.X, p.Z);
        if (!_cells.TryGetValue(Cell(p), out var faces)) return y;
        foreach (var face in faces)
        {
            var offset = new Vector2(p.X - face.A.X, p.Z - face.A.Z);
            var u = offset.Dot(face.U);
            var v = offset.Dot(face.V);
            if (u >= -.00001f && v >= -.00001f && u + v <= 1.00001f)
                y = Mathf.Max(y, face.A.Y + u * face.RiseB + v * face.RiseC);
        }
        return y;
    }
}

// Apply one temporary root translation after clip blending and any physical
// foot IK. Skeleton3D restores the pose after skinning. The actor, capsule,
// conversation target, route and stored physical landing all stay unchanged.
internal partial class NpcSoleSupport : SkeletonModifier3D
{
    private readonly record struct SoleWeight(int Joint, Vector3 Local, float Weight);
    private readonly record struct Tap(SoleWeight[] Weights, bool FrontHalf);
    private sealed record Boot(int[] Bones, Tap[] Samples);
    private readonly record struct Contact(Vector3 Centre, Vector3 Along, float Lift);
    private static readonly ConditionalWeakTable<Mesh, Boot> Boots = new();
    private Node3D _actor = null!;
    private Boot[] _soles = [];
    private int _root;
    private bool _exterior;
    private NpcWalkSurface? _streets;
    private Decal[]? _shades;

    internal static void Attach(Node3D actor)
    {
        var shoes = actor.FindChildren("*_Boot*_LOD0", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().Where(mesh => mesh.Visible).ToArray();
        if (shoes.Length != 2 || shoes[0].GetNodeOrNull<Skeleton3D>(shoes[0].Skeleton) is not { } rig) return;
        var root = rig.FindBone("root");
        if (root < 0 || rig.GetBoneParent(root) >= 0) return;
        var support = new NpcSoleSupport
        {
            Name = "NpcSoleSupport", _actor = actor, _root = root,
            _exterior = !actor.GetMeta("sheltered").AsBool(),
            _soles = shoes.Select(shoe => Boots.GetValue(shoe.Mesh, _ => ReadBoot(shoe, rig))).ToArray()
        };
        rig.AddChild(support);
        var id = actor.GetMeta("characterId").AsString();
        var castContact = support._exterior
            ? id is "rinat" or "alsu"
            : id is ("gulsina" or "mansur") && actor.GetParent()?.GetParent() is
                StyleBenchmarkZone { ZoneKind: StyleBenchmarkZone.BenchmarkKind.HouseOldPc };
        if (!castContact || PainterlyMaterialLibrary.SnowContactTexture() is not { } texture) return;
        support._shades = new Decal[2];
        for (var i = 0; i < support._shades.Length; i++)
        {
            var shade = new Decal
            {
                Name = $"BootShade{i}", TextureAlbedo = texture, Visible = false,
                Size = id == "gulsina" ? new(.245f, .09f, .39f) : new(.31f, .09f, .49f), NormalFade = .72f,
                DistanceFadeEnabled = true, DistanceFadeBegin = 8f, DistanceFadeLength = 4f
            };
            actor.AddChild(shade);
            support._shades[i] = shade;
        }
    }

    public override void _EnterTree() => _streets = _exterior ? NpcWalkSurface.For(_actor) : null;

    // At import the boots are skinned across the ankle, toe and calf. Sample
    // the lowest real vertex in each half-width / quarter-length patch once
    // per shared shoe. Keep its exact joint weights, including on the toe.
    private static Boot ReadBoot(MeshInstance3D shoe, Skeleton3D rig)
    {
        var skin = shoe.GetSkinReference()?.GetSkin() ?? shoe.Skin;
        var bones = new List<int>();
        var taps = new List<Tap>();
        var bounds = shoe.Mesh.GetAabb();
        for (var surface = 0; surface < shoe.Mesh.GetSurfaceCount(); surface++)
        {
            using var arrays = shoe.Mesh.SurfaceGetArrays(surface);
            var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var binds = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
            var weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
            if (positions.Length == 0 || binds.Length == 0) continue;
            var stride = binds.Length / positions.Length;
            var indices = new int[8];
            Array.Fill(indices, -1);
            for (var i = 0; i < positions.Length; i++)
            {
                var local = positions[i] - bounds.Position;
                if (local.Y > .019f) continue;
                var patch = Mathf.Clamp((int)(local.Z * 4f / bounds.Size.Z), 0, 3)
                    + (local.X >= bounds.Size.X * .5f ? 4 : 0);
                if (indices[patch] < 0 || positions[i].Y < positions[indices[patch]].Y) indices[patch] = i;
            }
            for (var patch = 0; patch < indices.Length; patch++)
            {
                var i = indices[patch];
                if (i < 0) continue;
                var tap = new List<SoleWeight>();
                for (var k = i * stride; k < (i + 1) * stride; k++)
                {
                    if (weights[k] <= 0f) continue;
                    var bind = binds[k];
                    var name = skin.GetBindName(bind).ToString();
                    var bone = name.Length == 0 ? skin.GetBindBone(bind) : rig.FindBone(name);
                    if (bone < 0) continue;
                    var joint = bones.IndexOf(bone);
                    if (joint < 0) { joint = bones.Count; bones.Add(bone); }
                    tap.Add(new(joint, skin.GetBindPose(bind) * positions[i], weights[k]));
                }
                if (tap.Count > 0) taps.Add(new(tap.ToArray(), patch % 4 >= 2));
            }
        }
        return new(bones.ToArray(), taps.ToArray());
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (!_actor.IsVisibleInTree() || GetViewport().GetCamera3D() is not { } camera) return;
        var anchor = _actor.GlobalPosition;
        var distance = camera.GlobalPosition.DistanceSquaredTo(anchor);
        if (distance > 22f * 22f) return;
        var rig = GetSkeleton();
        var frame = rig.GlobalTransform;
        // A floor, carpet or platform has its own authored datum. Only actors
        // seated on terrain should follow its grade and the street overlay.
        var terrain = _streets != null
            && Mathf.Abs(anchor.Y - AgentBAct1HeightField.CollisionGround(anchor.X, anchor.Z)) < .045f;
        var lift = float.NegativeInfinity;
        Span<Contact> contacts = stackalloc Contact[2];
        var shadeNear = _shades != null && (terrain || !_exterior) && distance < 12f * 12f;
        for (var i = 0; i < _soles.Length; i++)
        {
            contacts[i] = Support(_soles[i], rig, frame, anchor.Y, terrain ? _streets : null, shadeNear);
            lift = Mathf.Max(lift, contacts[i].Lift);
        }
        // Only indexed road overlays can bridge the carriageway recess
        // (17 cm) plus the thickness of the crown and kerb.
        var maxLift = terrain ? (float)AgentBAct1HeightField.LaneDepthCarriageway + .16f : .16f;
        var supported = float.IsFinite(lift) && lift >= -.16f && lift <= maxLift;
        if (_shades != null)
            for (var i = 0; i < _shades.Length; i++)
            {
                var contact = contacts[i];
                var shade = _shades[i];
                var gap = lift - contact.Lift;
                var planted = shadeNear && supported && gap < .055f &&
                    contact.Along.Slide(Vector3.Up).LengthSquared() > .001f;
                if (shade.Visible != planted) shade.Visible = planted;
                if (!planted) continue;
                // Follow the weighted sole, including the gait and any IK.
                // The short projection fades out on the lifted foot.
                var weight = 1f - Mathf.SmoothStep(.008f, .055f, gap);
                shade.Modulate = _exterior ? new Color(1f, 1f, 1f, .67f * weight)
                    : new Color(1f, .76f, .55f, .46f * weight);
                shade.GlobalTransform = new Transform3D(Basis.LookingAt(contact.Along, Vector3.Up),
                    contact.Centre + Vector3.Up * contact.Lift);
            }
        if (!supported) return;
        lift *= 1f - Mathf.SmoothStep(16f * 16f, 22f * 22f, distance);
        rig.SetBonePosePosition(_root, rig.GetBonePosePosition(_root) + frame.Basis.Inverse() * (Vector3.Up * lift));
    }

    private static Contact Support(Boot boot, Skeleton3D rig, Transform3D frame, float floor,
        NpcWalkSurface? streets, bool shade)
    {
        Span<Transform3D> poses = stackalloc Transform3D[boot.Bones.Length];
        for (var i = 0; i < poses.Length; i++) poses[i] = rig.GetBoneGlobalPose(boot.Bones[i]);
        var lift = float.NegativeInfinity;
        var front = Vector3.Zero;
        var back = Vector3.Zero;
        var frontCount = 0;
        foreach (var tap in boot.Samples)
        {
            var point = Vector3.Zero;
            foreach (var influence in tap.Weights) point += (poses[influence.Joint] * influence.Local) * influence.Weight;
            point = frame * point;
            lift = Mathf.Max(lift, (streets?.Height(point) ?? floor) - point.Y);
            if (shade)
            {
                // Alsu's curved sole has only seven occupied patches. Average
                // each end separately so an absent corner cannot skew the axis.
                if (tap.FrontHalf) { front += point; frontCount++; }
                else back += point;
            }
        }
        var backCount = boot.Samples.Length - frontCount;
        if (frontCount == 0 || backCount == 0) return new(default, default, lift);
        front /= frontCount;
        back /= backCount;
        return new((front + back) * .5f, front - back, lift);
    }
}
