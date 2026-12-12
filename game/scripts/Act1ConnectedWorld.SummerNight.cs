using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private sealed record SummerFacade(Vector3 Belt, Vector3 Right, Vector3 Front, float Half, Node3D Owner);
    private readonly Dictionary<string, SummerFacade> _summerWalls = new(StringComparer.Ordinal);
    private Node3D? _summerNight, _summerStreetLights;

    private void UpdateSummerNight(bool storyNight)
    {
        var lit = VillageSeason.Summer && VillageSeason.IsNight(storyNight);
        if (_summerNight != null) _summerNight.Visible = lit;
        if (_summerStreetLights != null) _summerStreetLights.Visible = lit || VillageSeason.Cozy;
    }

    // The branch position is measured once from the planted mesh. This keeps
    // the clips attached on leaning trunks and asymmetrically pruned crowns.
    private static Vector3 BranchClip(Mesh tree, Transform3D pose, float height)
    {
        var best = float.MaxValue;
        var clip = Vector3.Zero;
        for (int i = 0; i < tree.GetSurfaceCount(); i++)
        {
            using var arrays = tree.SurfaceGetArrays(i);
            foreach (var vertex in arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array())
            {
                var p = pose.Basis * vertex;
                var cost = Mathf.Abs(p.Y - height) + .47f * new Vector2(p.X, p.Z).Length();
                if (cost >= best) continue;
                best = cost;
                clip = p;
            }
        }
        return pose.Origin + clip;
    }

    private static Vector3 NightGround(Vector3 p) =>
        new(p.X, AgentBAct1HeightField.CollisionGround(p.X, p.Z), p.Z);

    private void BuildSummerNight(Node3D garden)
    {
        var night = _summerNight = new Node3D { Name = "SummerNight" };
        garden.AddChild(night);
        UpdateSummerNight(ActiveZoneId == "kara_urman_night");
        var cells = new Dictionary<Vector2I, NightCell>();
        NightCell Cell(Vector3 p)
        {
            var key = new Vector2I(Mathf.FloorToInt(p.X / 30), Mathf.FloorToInt(p.Z / 30));
            if (!cells.TryGetValue(key, out var item)) cells.Add(key, item = new NightCell());
            return item;
        }

        if (_summerStreetLights != null)
            foreach (var lamp in _summerStreetLights.GetChildren().OfType<OmniLight3D>())
                Cell(lamp.GlobalPosition).Lamp(lamp.GlobalPosition, 1.64f);
        foreach (var lamp in garden.FindChildren("TeaLight", "OmniLight3D", true, false).OfType<OmniLight3D>())
        {
            var centre = lamp.GetParent<Node3D>().ToGlobal(TeaLamp + Vector3.Up * .1f);
            Cell(centre).Lamp(centre, .89f);
        }

        var trees = new List<(Mesh Tree, Transform3D Pose)>();
        foreach (var batch in garden.GetChildren().OfType<MultiMeshInstance3D>())
        {
            if (!batch.Name.ToString().StartsWith("FruitTrees_", StringComparison.Ordinal)) continue;
            var multi = batch.Multimesh;
            for (int i = 0; i < multi.InstanceCount; i++)
            {
                var pose = batch.GlobalTransform * multi.GetInstanceTransform(i);
                var height = pose.Basis.Y.Length() * multi.Mesh.GetAabb().Size.Y;
                if (height > 2.95f) trees.Add((multi.Mesh, pose));
                if ((height < .95f || height > 2.95f) && VegetationHash(pose.Origin, 43) < .33f)
                    Cell(pose.Origin).Swarm(pose.Origin, height > 2.95f ? 4 : 3, 1.27f);
            }
        }
        var glasshouse = GreenhouseMesh();
        foreach (var lot in _builtYardLots ?? [])
        {
            if (lot.Kind != "parcel" || lot.GatePoint is not { } gate || !_summerWalls.TryGetValue(lot.Id, out var wall)) continue;
            var seed = TimberHomeStyle.StableHash(lot.Id);
            var gatePoint = NightGround(new(gate.X, 0, gate.Y));
            var cell = Cell(gatePoint);
            if (seed % 5 == 1)
            {
                var verge = NightGround(gatePoint + wall.Front * .52f - wall.Right * 2.12f);
                cell.Swarm(verge, 4, 1.52f);
            }
            if (seed % 3 == 0 || lot.Id == "ADR-H049")
            {
                var start = wall.Belt + wall.Right * (wall.Half - .18f);
                foreach (var (mesh, t) in trees)
                {
                    if (!InGarden(lot, t.Origin, .25f)) continue;
                    var end = BranchClip(mesh, t, 2.49f);
                    if (end.Y - t.Origin.Y >= 2.12f && end.DistanceTo(start) < 8f)
                        cell.StringLights(start, end, lot.Id is "ADR-H049" or "ADR-H032" ? night : null);
                    break;
                }
            }
            if ((lot.Id == "ADR-H032" || seed % 7 == 2) && lot.Size.Y >= 17)
                AddGreenhouse(night, glasshouse, wall, lot, gatePoint);
            if ((lot.Id == "ADR-H049" || seed % 9 == 2) && (gatePoint - wall.Belt).Dot(wall.Front) > 5.2f)
            {
                var grill = NightGround(wall.Belt + wall.Front * 3.12f - wall.Right * .78f);
                if (InGarden(lot, grill, 1.28f) && Mathf.Abs((grill - gatePoint).Dot(wall.Right)) > 1.93f
                    && trees.All(t => t.Pose.Origin.DistanceTo(grill) > 1.6f))
                    cell.Brazier(night, grill, wall.Right, wall.Front);
            }
        }
        _summerWalls.Clear();

        if (_babaiNewExterior is { } shell)
        {
            var cell = Cell(shell.GlobalPosition);
            Vector3 Yard(float x, float y, float z) => shell.ToGlobal(new(x, y, z));
            var porch = Yard(StyleBenchmarkInteriorFactory.DoorX + 1.04f, 2.38f, 4.82f);
            var trunkClips = new List<(float X, Vector3 Clip)>();
            foreach (var group in new[] { "BranchSkeletonLOD2", "Winter*_LOD2" })
            foreach (var tree in garden.GetParent().FindChildren(group, "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            {
                var local = shell.ToLocal(tree.GlobalPosition);
                if (local.X < 3.8f || local.X > 10f || local.Z < 4.35f || local.Z > 8.9f
                    || !tree.IsVisibleInTree() || tree.Mesh == null || tree.GlobalBasis.Y.Length() * tree.GetAabb().Size.Y < 3.5f) continue;
                var tip = BranchClip(tree.Mesh, tree.GlobalTransform, 2.98f);
                if (tip.Y - tree.GlobalPosition.Y > 2.36f) trunkClips.Add((local.X, tip));
            }
            // From the turned porch post out over the tea table, then between
            // the two trees. With no suitable tree, hang from the carved belt.
            var previous = porch;
            foreach (var (_, tip) in trunkClips.OrderBy(c => c.X))
            {
                if (previous.DistanceTo(tip) < 1.7f) continue;
                cell.StringLights(previous, tip, previous == porch ? night : null);
                previous = tip;
            }
            if (previous == porch) cell.StringLights(porch, Yard(5.96f, 2.81f, BabaiHousePlan.WallFront + .17f), night);
            cell.Lamp(Yard(StyleBenchmarkInteriorFactory.DoorX + .89f, 1.725f, BabaiHousePlan.WallFront + .418f), 1.2f);
            cell.Swarm(NightGround(Yard(5.32f, 0, 5.04f)), 5, 1.57f);
            cell.Swarm(NightGround(Yard(-4.64f, 0, 5.1f)), 3, 1.24f);
            cell.Mist(NightGround(Yard(6.11f, 0, 6.14f)), 6.5f);
        }

        // Put pools of colder air at the low verges and the dark forest
        // approach. Leave the cemetery road and the square undisturbed.
        foreach (var axis in new[] { AgentBAct1Layout.MainRoadAxis, AgentBAct1Layout.KaraRoadAxis })
        for (int s = 1; s < axis.Length; s++)
        {
            var a = axis[s-1];
            var b = axis[s];
            var count = Math.Max(1, Mathf.RoundToInt(a.DistanceTo(b) / 8.8f));
            for (int i = 0; i < count; i++)
            {
                var xz = a.Lerp(b, (i + .47f) / count);
                var offset = a.DirectionTo(b).Orthogonal() * ((i + s) % 2 == 0 ? 1f : -1f);
                var width = (float)AgentBAct1HeightField.RoadInfo(xz.X, xz.Y).HalfWidth;
                var ditch = xz + offset * (width + .36f);
                var p = NightGround(new(ditch.X, 0, ditch.Y));
                var cell = Cell(p);
                cell.Swarm(p, 6, 1.94f);
                cell.Mist(p, 11f + VegetationHash(p, 9f) * 5f);
            }
        }
        // Share the shader resources across cells. Motion, pulsing and
        // distance fades run entirely on the GPU; there are no per-fly nodes.
        ShaderMaterial Material(string code) => new() { Shader = new Shader { Code = code } };
        var iron = new BoxMesh { Material = Material(NightHardwareShader) };
        var glass = new SphereMesh { Radius = .5f, Height = 1f, RadialSegments = 10, Rings = 5,
            Material = Material(NightGlassShader) };
        var sparks = new QuadMesh { Material = Material(NightSpecksShader) };
        var fog = new QuadMesh { Material = Material(NightMistShader) };
        foreach (var (key, cell) in cells)
        {
            var tag = $"_{key.X}_{key.Y}";
            var batch = cell.Hardware;
            batch.Publish(night, iron, batch.Parts, "Wires" + tag);
            batch.Publish(night, glass, cell.Bulbs, "Globes" + tag);
            batch.Publish(night, sparks, cell.Specks, "SummerAir" + tag, 54f, 1.8f);
            batch.Publish(night, fog, cell.Fog, "Mist" + tag, 72f, 6f);
        }
    }

    private static bool InGarden(YardLot lot, Vector3 p, float margin)
    {
        var point = new Vector2(p.X, p.Z);
        for (var i = 0; i < lot.Corners.Length; i++)
        {
            var a = lot.Corners[i];
            var b = lot.Corners[(i + 1) % lot.Corners.Length];
            if (a.DirectionTo(b).Cross(point - a) > -margin) return false;
        }
        return true;
    }

    // The rear strip next to the garden fence, away from both the front
    // approach and the rear wicket. Reject sloping lots and occupied corners.
    private static void AddGreenhouse(Node3D root, Mesh mesh, SummerFacade wall, YardLot lot, Vector3 gate)
    {
        var backLeft = lot.Corners[3];
        var edge = backLeft.DirectionTo(lot.Corners[2]);
        var x = new Vector3(edge.X, 0, edge.Y);
        var z = x.Cross(Vector3.Up);
        var p = NightGround(new Vector3(backLeft.X, 0, backLeft.Y) + x * 2.26f + z * 2.25f);
        if (Mathf.Abs((p - gate).Dot(x)) < 2.43f) return;
        var t = new Transform3D(new Basis(x, Vector3.Up, z), p);
        var volume = t * new Aabb(new(-1.25f, -.3f, -1.65f), new(2.5f, 2.55f, 3.3f));
        foreach (var roof in wall.Owner.FindChildren("*Roof_LOD0", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            var roofBounds = roof.GlobalTransform * roof.GetAabb();
            roofBounds.Position = new Vector3(roofBounds.Position.X, p.Y, roofBounds.Position.Z);
            if (volume.Intersects(roofBounds)) return;
        }
        foreach (var dx in new[] { -1.06f, 1.06f })
        foreach (var dz in new[] { -1.44f, 1.44f })
        {
            var foot = t * new Vector3(dx, 0, dz);
            if (!InGarden(lot, foot, .36f) || Mathf.Abs(NightGround(foot).Y - p.Y) > .21f) return;
        }
        var greenhouse = new MeshInstance3D { Name = $"KitchenGarden_{lot.Id}", Transform = t, Mesh = mesh,
            VisibilityRangeEnd = 53f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        root.AddChild(greenhouse);
        greenhouse.AddChild(new OmniLight3D
        {
            Name = "GrowLight", Position = new(.04f, .86f, 1.54f), LightColor = new("ffc778"),
            LightEnergy = .57f, OmniRange = 2.86f, ShadowEnabled = false,
            DistanceFadeEnabled = true, DistanceFadeBegin = 14f, DistanceFadeLength = 8f
        });
    }

    private static ArrayMesh GreenhouseMesh()
    {
        // Bent hoops, narrow corrugations and a timber sill. The silhouette
        // of plants shows through the milky panels in a single opaque pass.
        var mesh = new FrontageMesh();
        var frame = new Color(.073f,.082f,.064f,0f);
        var panel = new Color(1f,.64f,.28f,1f);
        var wood = new Color(.155f,.099f,.059f,0f);
        const float span = 1.06f, depth = 1.44f, spring = .86f;
        void Box(Vector3 p, Vector3 size, Color tint) => mesh.Box(p,
            Vector3.Right * size.X * .5f, Vector3.Up * size.Y * .5f, Vector3.Back * size.Z * .5f, tint, true);
        // A barrel vault with an upright lower wall. Each seam is supported
        // by a metal hoop, including the end walls.
        var ring = new List<Vector3> { new(-span,.09f,0) };
        for (int i = 0; i <= 16; i++)
        {
            var angle = i * Mathf.Pi / 16;
            ring.Add(new(-span * Mathf.Cos(angle), spring + 1.18f * Mathf.Sin(angle), 0));
        }
        ring.Add(new(span,.09f,0));
        var front = Vector3.Back * depth;
        for (int i = 1; i < ring.Count; i++)
        {
            var a = ring[i-1];
            var b = ring[i];
            var outward = Vector3.Back.Cross(b - a).Normalized();
            mesh.Quad(a - front, b - front, b + front, a + front, outward, panel);
            for (int hoop = -2; hoop <= 2; hoop++)
                mesh.Bar(a + front * (hoop * .5f), b + front * (hoop * .5f), .047f, Vector3.Back, frame);
            if (i == 1 || i == ring.Count - 1) continue;
            foreach (var sign in new[] { -1f, 1f })
            {
                var plane = front * sign;
                mesh.Quad(a + plane, b + plane, new(b.X,.09f,plane.Z), new(a.X,.09f,plane.Z), Vector3.Back * sign, panel);
            }
        }
        foreach (var sign in new[] { -1f, 1f })
        {
            Box(new(sign * span, -.06f, 0), new(.09f,.35f,3.00f), wood);
            Box(new(0,-.06f, sign * depth), new(2.14f,.35f,.09f), wood);
            Box(new(sign * span, spring, 0), new(.044f,.044f,depth * 2), frame);
            Box(new(sign * .385f, .99f, depth + .018f), new(.053f,1.9f,.06f), frame);
            Box(new(0, .99f, sign * depth), new(2.1f, .034f,.064f), frame);
            Box(new(sign * .385f, .99f, -depth), new(.035f,1.9f,.043f), frame);
        }
        Box(new(0,1.84f,depth + .018f), new(.81f,.058f,.06f), frame);
        Box(new(.27f,.87f,depth + .063f), new(.138f,.034f,.05f), frame);
        Box(new(0,2.035f,0), new(.055f,.05f,2.9f), frame);
        return mesh.Commit(new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            varying vec3 local;
            void vertex() { local = VERTEX; }
            void fragment() {
                float u = local.x + local.z;
                float flutes = .88 + .12 * cos(108.0 * u);
                float vines = .65 + .22 * sin(7.7 * u) + .11 * sin(24.1 * u) + .09 * cos(62.0 * u);
                float leaves = smoothstep(vines - .15, vines + .12, local.y);
                float light = .51 + .49 * sin(2.62 * u + local.y);
                vec3 glow = mix(vec3(.042,.068,.018), COLOR.rgb * (.25 + light * .33), leaves);
                ALBEDO = COLOR.rgb * (1.0 - COLOR.a * .74);
                EMISSION = COLOR.a * glow * flutes;
                ROUGHNESS = .39;
            }
            """ } });
    }

    private sealed class NightCell
    {
        public readonly WinterLightCell Hardware = new();
        public readonly List<(Transform3D, Color)> Bulbs = [], Specks = [], Fog = [];
        private static readonly Color Wire = new(.042f, .036f, .029f, 0);

        private static Transform3D Pose(Vector3 p, float diameter) =>
            new(Basis.Identity.Scaled(Vector3.One * diameter), p);

        // The tint's fourth channel selects a motion family. The fireflies
        // fly in slow independent arcs; moths circle the light much faster.
        public void Swarm(Vector3 centre, int count, float radius)
        {
            var n = GraphicsQuality.Low ? count * 3 / 4 : count;
            for (int i = 0; i < n; i++)
            {
                var a = Mathf.Tau * VegetationHash(centre, i + 6);
                var scale = VegetationHash(centre, i + 26);
                var p = centre + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius * Mathf.Sqrt(scale);
                p = NightGround(p);
                p.Y += .31f + 1.02f * VegetationHash(centre, 74 + i);
                var tint = new Color(.53f + .44f * scale, 1f, .14f + .2f * (1f - scale), .1f);
                Specks.Add((Pose(p, .18f + scale * .125f), tint));
            }
        }

        public void Lamp(Vector3 centre, float diameter)
        {
            Specks.Add((Pose(centre, diameter), new(1f, .45f, .11f, .75f)));
            int n = GraphicsQuality.Low ? 7 : 12;
            for (int i = 0; i < n; i++)
            {
                var a = VegetationHash(centre, i + 113) * Mathf.Tau;
                var shift = new Vector3(Mathf.Cos(a), VegetationHash(centre, i + 91) - .55f, Mathf.Sin(a));
                if (i < 2)
                    Specks.Add((Pose(centre + shift * .07f, .085f), new(1f,.81f,.42f,.52f)));
                else
                    Specks.Add((Pose(centre + shift * (.2f + VegetationHash(centre, i + 23) * .75f), .076f),
                        new(1f,.77f,.31f,.29f)));
            }
        }

        public void Mist(Vector3 p, float width)
        {
            var scale = new Vector3(width, width * .105f, 1);
            Fog.Add((new(Basis.Identity.Scaled(scale), p + Vector3.Up * .43f), new(.32f,.48f,.68f)));
        }

        public void StringLights(Vector3 start, Vector3 end, Node3D? spillOwner)
        {
            var length = start.DistanceTo(end);
            var right = start.DirectionTo(end);
            right.Y = 0;
            right = right.Normalized();
            if (right.LengthSquared() < .9f) return;
            var count = Math.Max(4, Mathf.RoundToInt(length / .52f));
            var sag = Mathf.Clamp(length * .064f, .12f, .40f);
            var last = start;
            Hardware.Box(start, right, new(.084f,.09f,.084f), Wire);
            Hardware.Box(end, right, new(.084f,.09f,.084f), Wire);
            for (int i = 1; i <= count; i++)
            {
                var u = i / (float)count;
                var next = start.Lerp(end, u) - Vector3.Up * (4 * u * (1-u) * sag);
                var socket = (next + last) * .5f;
                Hardware.Box(socket, last.DirectionTo(next), new(last.DistanceTo(next) + .008f,.018f,.018f), Wire);
                last = next;
                var large = i % 4 == 2;
                var width = large ? .185f : .101f;
                var drop = large ? .10f : .061f;
                Hardware.Box(socket - Vector3.Up * (.5f * drop), right, new(.044f,drop + .01f,.044f), Wire);
                var p = socket - Vector3.Up * (drop + .43f * width);
                var glass = new Color(1f, large ? .48f : .69f, large ? .092f : .24f);
                Bulbs.Add((Pose(p, width), glass));
                Specks.Add((Pose(p, width * 6.7f), new(1f,.48f,.095f,.75f)));
                if (large && spillOwner != null && i >= count / 2 - 1)
                {
                    // The run over the table gets one shared pool of light.
                    // The more distant yards only need the luminous glass.
                    spillOwner.AddChild(new OmniLight3D
                    {
                        Position = p, LightColor = new("ffc77c"), LightEnergy = .67f,
                        OmniRange = 2.85f, ShadowEnabled = false, DistanceFadeEnabled = true,
                        DistanceFadeBegin = 11f, DistanceFadeLength = 6f
                    });
                    spillOwner = null;
                }
            }
        }

        public void Brazier(Node3D root, Vector3 p, Vector3 x, Vector3 z)
        {
            var metal = new Color(.067f,.047f,.035f,0);
            Vector3 At(float a, float b, float c) => p + x * a + Vector3.Up * b + z * c;
            Hardware.Box(At(0,.63f,0), x, new(.82f,.02f,.42f), metal);
            foreach (var sign in new[] { -1f, 1f })
            {
                Hardware.Box(At(sign * .402f,.72f,0), x, new(.017f,.18f,.42f), metal);
                Hardware.Box(At(0,.72f,sign * .20f), x, new(.82f,.18f,.017f), metal);
                Hardware.Box(At(0,.21f,sign * .146f), x, new(.68f,.033f,.027f), metal);
                foreach (var side in new[] { -1f, 1f })
                {
                    var top = At(sign * .34f,.63f,side * .146f);
                    var foot = NightGround(top) - Vector3.Up * .035f;
                    Hardware.Box((top + foot) * .5f, x, new(.034f,top.DistanceTo(foot),.034f), metal);
                }
            }
            for (int i = 0; i < 32; i++)
            {
                var coal = At((i % 8 - 3.5f) * .091f, .698f + .049f * VegetationHash(p,i), (i / 8 - 1.5f) * .089f);
                Hardware.Box(coal, x.Rotated(Vector3.Up, i * .87f), new(.104f,.105f,.084f),
                    i % 3 == 0 ? metal : new Color(.94f,.107f,.006f,1f));
                if (i % 5 == 0)
                    Specks.Add((Pose(coal + Vector3.Up * .094f,.095f), new(1f,.22f,.01f,.95f)));
            }
            root.AddChild(new OmniLight3D { Name = "Coals", Position = At(0,.91f,0),
                LightColor = new("ff6931"), LightEnergy = .84f, OmniRange = 2.38f, ShadowEnabled = false,
                DistanceFadeEnabled = true, DistanceFadeBegin = 10f, DistanceFadeLength = 6f });
        }
    }

    private const string NightHardwareShader = """
        shader_type spatial;
        void fragment() {
            ALBEDO = COLOR.rgb * 0.6;
            EMISSION = COLOR.rgb * COLOR.a * (1.7 + 0.9 * sin(TIME * 1.6 + MODEL_MATRIX[3].x * 29.0));
            ROUGHNESS = 0.77;
        }
        """;

    private const string NightGlassShader = """
        shader_type spatial;
        void fragment() {
            float core = pow(max(dot(NORMAL, VIEW), 0.0), 2.0);
            ALBEDO = COLOR.rgb;
            EMISSION = COLOR.rgb * (2.1 + 3.9 * core) + vec3(1.0, 0.68, 0.19) * core;
        }
        """;

    private const string NightSpecksShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, blend_add, depth_draw_never, fog_disabled;
        varying float gain;
        varying float flap;
        void vertex() {
            vec3 p = MODEL_MATRIX[3].xyz;
            float seed = fract(sin(dot(p, vec3(1.382, 3.183, 5.617))) * 4321.0);
            float a = seed * 6.283;
            float t = TIME * (0.63 + seed * 0.49) + a;
            float kind = COLOR.a;
            float size = length(MODEL_MATRIX[0].xyz);
            gain = 1.0;
            flap = 1.0;
            if (kind < 0.2) {
                p += vec3(0.39 * sin(t), 0.21 * cos(t * 1.51 + a), 0.41 * sin(t * 0.87 + a));
                float phase = 0.5 + 0.5 * sin(t * 2.3 + 0.47 * cos(t));
                gain = 0.025 + phase * phase * (0.78 + 0.2 * sin(t * 3.7));
            } else if (kind < 0.4) {
                p += vec3(0.21 * sin(t * 0.6), 0.26 * cos(t * 0.38), 0.17 * cos(t * 0.9));
                gain = 0.53 + 0.35 * cos(2.4 * t);
            } else if (kind < 0.62) {
                float orbit = t * 5.1 + sin(3.1 * t + a);
                p += vec3(0.24 * sin(orbit), 0.15 * cos(orbit * 1.8), 0.23 * cos(orbit));
                flap = 0.24 + 0.76 * abs(sin(29.0 * t));
                gain = 0.68 + 0.32 * flap;
            } else if (kind > 0.85) {
                float rise = fract(t * 0.43);
                p += vec3(sin(7.0 * rise + a) * 0.13, rise * 0.86, 0.05 * cos(5.0 * rise + a));
                gain = (1.0 - rise) * (1.0 - rise);
            }
            vec3 centre = (VIEW_MATRIX * vec4(p,1.0)).xyz;
            float depth = -centre.z;
            gain *= smoothstep(0.28, 1.12, depth) * (1.0 - smoothstep(14.0, 29.0, depth));
            if (kind < 0.4) size = max(size, depth * 0.018);
            POSITION = PROJECTION_MATRIX * vec4(centre + vec3(VERTEX.xy * size, 0.0), 1.0);
        }
        void fragment() {
            vec2 p = (UV - 0.5) * 2.0;
            float kind = COLOR.a;
            float r = dot(p,p);
            float energy;
            if (kind < 0.2) {
                energy = 0.26 * exp(-5.4 * r) + 1.1 * exp(-48.0 * r) + 4.1 * (1.0 - smoothstep(.003,.011,r));
            } else if (kind < 0.4 || kind > 0.85) {
                energy = 1.71 * exp(-7.8 * r);
            } else if (kind < 0.62) {
                vec2 wing = vec2(abs(p.x) / flap - 0.36, p.y + abs(p.x) * 0.46);
                energy = 1.66 * (1.0 - smoothstep(0.05, 0.17, dot(wing, wing)));
            } else {
                vec2 q = abs(p);
                float ray = exp(-48.0 * min(q.x,q.y)) * (1.0 - smoothstep(.08,.88,r));
                energy = 0.38 * exp(-5.2 * r) + 1.15 * exp(-27.0 * r) + .21 * ray;
            }
            ALBEDO = COLOR.rgb * energy;
            ALPHA = gain;
        }
        """;

    private const string NightMistShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, blend_add, depth_draw_never, fog_disabled;
        varying float seed;
        varying float distance_fade;
        void vertex() {
            vec3 centre = MODELVIEW_MATRIX[3].xyz;
            seed = MODEL_MATRIX[3].x + MODEL_MATRIX[3].z * 1.78;
            distance_fade = smoothstep(2.0, 6.0, -centre.z) * (1.0 - smoothstep(25.0, 47.0, -centre.z));
            distance_fade *= 1.0 - smoothstep(0.35, 0.75, abs(INV_VIEW_MATRIX[2].y));
            vec2 size = vec2(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz));
            POSITION = PROJECTION_MATRIX * vec4(centre + vec3(VERTEX.xy * size, 0.0),1.0);
        }
        void fragment() {
            vec2 p = UV * 2.0 - 1.0;
            float x = 5.2 * p.x + seed + TIME * .19;
            float y = p.y + .14 * sin(x) + .065 * cos(2.3 * x + TIME * .28);
            float wave = .50 + .22 * sin(x * 1.8 + y) + .13 * cos(x * 3.6 - y * 1.8);
            float dense = exp(-7.4 * y * y) + .65 * exp(-58.0 * pow(abs(y - .27), 2.0));
            ALBEDO = COLOR.rgb;
            ALPHA = .19 * wave * dense * distance_fade * (1.0 - smoothstep(.35,1.0,abs(p.x)));
        }
        """;
}
