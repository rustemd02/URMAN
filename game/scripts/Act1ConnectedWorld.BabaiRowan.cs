using System.Collections.Generic;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // One winter silhouette in the last stretch of pickets. Keep the service
    // opening, loose board, porch and the path back along the windows clear.
    private void PlantBabaiRowan(Node3D core)
    {
        if (!VillageSeason.Winter || _babaiYardSideFenceCollision is not { } fence) return;
        const float x = BabaiFenceX - .34f, z = BabaiServiceGapZ - 2.12f;
        var root = new Vector3(x, AgentBAct1HeightField.CollisionGround(x, z), z);
        var rowan = new MeshInstance3D
        {
            Name = "BabaiWinterRowan",
            Mesh = new RowanCrown().Grow(),
            VisibilityRangeEnd = 82f,
            VisibilityRangeEndMargin = 6f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        core.AddChild(rowan);
        rowan.GlobalPosition = root;
        rowan.SetMeta("babaiRelocated", true);
        AddBabaiFenceContact(fence, "RowanStem", root + new Vector3(-.043f, .97f, .05f),
            Basis.Identity, new(.24f, 2.04f, .22f));
    }

    // One indexed surface, including the snow ridges, twigs and fruit. No
    // per-branch nodes, transparent cutouts, lights or per-frame animation.
    private sealed class RowanCrown
    {
        private readonly List<Vector3> _points = new(8500);
        private readonly List<Vector3> _normals = new(8500);
        private readonly List<Color> _paint = new(8500);
        private readonly List<int> _indices = new(32000);
        private readonly System.Random _random = new(1749);
        private static readonly Color Bark = new Color("59413e").SrgbToLinear();
        private static readonly Color Twig = new Color("885343").SrgbToLinear();
        private static readonly Color Frost = new Color("f6f5f1").SrgbToLinear();
        private static readonly Color Rime = new Color("a4bfd1").SrgbToLinear();
        private static readonly Color Scarlet = new Color("ff5524").SrgbToLinear();
        private static readonly Color Crimson = new Color("b21520").SrgbToLinear();

        private float Rand(float lo, float hi) => Mathf.Lerp(lo, hi, (float)_random.NextDouble());

        private int Point(Vector3 at, Vector3 normal, Color colour)
        {
            _points.Add(at);
            _normals.Add(normal);
            _paint.Add(colour);
            return _points.Count - 1;
        }

        private void Tri(int a, int b, int c)
        {
            _indices.Add(a);
            _indices.Add(b);
            _indices.Add(c);
        }

        private void Limb(Vector3 from, Vector3 to, float baseRadius, float endRadius, bool snowy = true)
        {
            var axis = (to - from).Normalized();
            var high = Mathf.Abs(axis.Y) > .997f ? Vector3.Right : Vector3.Up;
            var u = high.Slide(axis).Normalized();
            var v = axis.Cross(u);
            int sides = baseRadius > .065f ? 14 : baseRadius > .016f ? 8 : 4;
            int first = _points.Count;
            var wood = Bark.Lerp(Twig, baseRadius < .025f ? Rand(.25f,.94f) : Rand(0,.23f));
            var cover = snowy ? Mathf.Clamp((1f - Mathf.Abs(axis.Y)) * 2.7f, 0, 1) : 0f;
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.Tau / sides;
                var n = u * Mathf.Cos(angle) + v * Mathf.Sin(angle);
                var snow = cover * Mathf.SmoothStep(-.16f, .64f, n.Y);
                var tint = wood.Lerp(Rime.Lerp(Frost, Mathf.Max(0, n.Y)), snow);
                var fluff = Vector3.Up * (snow * Mathf.Min(.045f, baseRadius * .85f));
                Point(from - axis * (baseRadius * .32f) + n * baseRadius + fluff, n, tint);
                Point(to + axis * (endRadius * .32f) + n * endRadius + fluff * .72f, n, tint);
                int a = first + i * 2, b = first + ((i + 1) % sides) * 2;
                Tri(a, a + 1, b + 1);
                Tri(a, b + 1, b);
            }
        }

        // A flattened hanging spray, dark below and dusted on its uppermost fruit.
        private void Bunch(Vector3 twig)
        {
            var knot = twig + new Vector3(Rand(-.04f,.04f), -.086f, Rand(-.04f,.04f));
            Limb(twig, knot, .006f, .004f, false);
            var centre = knot - Vector3.Up * .056f;
            for (int i = 0; i < 17; i++)
            {
                float angle = i * 2.39996f, spread = .0105f * Mathf.Sqrt(i);
                var at = centre + new Vector3(Mathf.Cos(angle) * spread, spread * .49f + Rand(-.012f,.012f),
                    Mathf.Sin(angle) * spread);
                Limb(knot, at, .0018f, .0009f, false);
                var colour = Crimson.Lerp(Scarlet, Rand(.18f,1f));
                float r = Rand(.005f,.0075f);
                int top = Point(at + Vector3.Up * r, Vector3.Up, i > 9 && i % 3 != 0 ? Frost : colour);
                int bottom = Point(at - Vector3.Up * r, Vector3.Down, Crimson);
                for (int j = 0; j < 5; j++)
                {
                    float a = angle + j * Mathf.Tau / 5;
                    var n = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    int edge = Point(at + n * r, n, colour);
                    int next = bottom + 1 + (j + 1) % 5;
                    Tri(top, edge, next);
                    Tri(bottom, next, edge);
                }
            }
        }

        public ArrayMesh Grow()
        {
            // The low fork leans towards the garden. Long arms grow outwards
            // before turning up into uneven fans, leaving sky between them.
            Vector3 foot = new(0, -.19f, 0), knee = new(-.07f, .78f, .018f);
            Vector3 fork = new(-.048f, 1.53f, .102f), high = new(-.26f, 2.52f, .32f);
            Vector3 leader = new(-.21f, 3.42f, .55f);
            Limb(foot, knee, .157f, .106f);
            Limb(knee, fork, .115f, .095f);
            Limb(fork, high, .085f, .067f);
            Limb(high, leader, .068f, .043f);
            Vector3[] tips = [
                new(-.56f, 2.98f, 1.80f), new(.21f, 3.11f, -1.35f),
                new(-1.32f, 3.48f, -.77f), new(.85f, 3.53f, .72f),
                new(-.94f, 3.95f, 1.21f), new(.38f, 4.12f, -.86f),
                new(-.78f, 4.34f, -.27f), new(-.11f, 4.61f, .92f)
            ];
            for (int i = 0; i < tips.Length; i++)
            {
                var start = i < 3 ? fork : i < 6 ? high : leader;
                var end = tips[i];
                var radial = (end - start).Slide(Vector3.Up).Normalized();
                var across = radial.Cross(Vector3.Up);
                var elbow = start.Lerp(end, .47f) + Vector3.Up * .18f + across * Rand(-.21f,.21f);
                var wrist = elbow.Lerp(end, .63f) - Vector3.Up * .13f;
                var bend = start.Lerp(elbow,.43f) + across*(i%2 == 0 ? .065f : -.046f) - Vector3.Up*.047f;
                var collar = i < 3 ? .062f : .042f;
                Limb(start, bend, collar, collar*.86f);
                Limb(bend, elbow, collar*.89f, .034f);
                Limb(elbow, wrist, .037f, .021f);
                Limb(wrist, end, .022f, .009f);
                for (int j = 0; j < 5; j++)
                {
                    var p = j < 3 ? elbow.Lerp(wrist, j * .36f) : wrist.Lerp(end, j - 3);
                    var outward = radial * Rand(.15f,.46f) + across * ((j % 2 == 0 ? 1 : -1) * Rand(.22f,.52f));
                    var joint = p + outward * .61f + Vector3.Up * Rand(.12f,.29f);
                    var bud = joint + outward * .39f + Vector3.Up * Rand(.09f,.34f);
                    Limb(p, joint, .016f, .009f);
                    Limb(joint, bud, .01f, .003f);
                    Limb(joint, joint + Vector3.Up * Rand(.14f,.38f) - across * .092f, .007f, .002f);
                    var fruit = joint + outward * .56f + Vector3.Up * Rand(-.08f,.13f);
                    Limb(joint, fruit, .008f, .004f);
                    if (j != i % 5) Bunch(fruit);
                    // Short fruiting spurs alternate along the new growth.
                    for (int k = 0; k < 4; k++)
                    {
                        var basePoint = joint.Lerp(bud,.18f+k*.197f);
                        var reach = .65f+.35f*Mathf.Sin(3.1f*i+1.24f*j+2.17f*k);
                        var spur = basePoint + reach*(Vector3.Up*.154f + radial*.065f
                            + across*(k%2==0 ? .106f : -.132f));
                        Limb(basePoint,spur,.0042f,.0016f,false);
                        Limb(spur,spur+Vector3.Up*.068f+radial*.036f,.0019f,.0009f,false);
                        Limb(basePoint.Lerp(spur,.64f),spur-radial*.058f,.002f,.0008f,false);
                    }
                }
            }
            using var data = new global::Godot.Collections.Array();
            data.Resize((int)Mesh.ArrayType.Max);
            data[(int)Mesh.ArrayType.Vertex] = _points.ToArray();
            data[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            data[(int)Mesh.ArrayType.Color] = _paint.ToArray();
            data[(int)Mesh.ArrayType.Index] = _indices.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, data);
            mesh.SurfaceSetMaterial(0, new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true, VertexColorIsSrgb = false, Roughness = .86f
            });
            return mesh;
        }
    }
}
