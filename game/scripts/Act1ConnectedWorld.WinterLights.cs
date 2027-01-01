using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Both the address import and the house moves must have finished. The original
    // wall nodes still carry the exact transforms after the opaque PBR graft.
    private void BuildWinterLights()
    {
        if (_studioPreview || AddressRegistry is not { } registry) return;
        var root = new LanternRow { Name = "WinterHouseLights" };
        AddChild(root);
        root.GlobalTransform = Transform3D.Identity;
        if (VillageSeason.Summer)
        {
            _summerStreetLights = root;
            root.Visible = VillageSeason.Cozy || VillageSeason.IsNight(ActiveZoneId == "kara_urman_night");
        }
        var cells = new Dictionary<Vector2I, WinterLightCell>();
        WinterLightCell Cell(Vector3 p)
        {
            var key = new Vector2I(Mathf.FloorToInt(p.X / 32), Mathf.FloorToInt(p.Z / 32));
            if (!cells.TryGetValue(key, out var cell)) cells.Add(key, cell = new WinterLightCell());
            return cell;
        }

        var gates = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        var fences = GetNode<Node3D>("Act1CoreWorldGreybox/YardFences");
        foreach (var gate in fences.GetChildren().OfType<Node3D>())
        {
            if (!gate.HasMeta("gateVariant") || gate.GetMeta("gateVariant").AsString() != "cart-double-leaf") continue;
            var id = gate.GetMeta("addressId").AsString();
            if (!registry.Addresses.TryGetValue(id, out var address)
                || registry.Buildings[address.BuildingId].Role != "residential") continue;
            var outward = -gate.GetMeta("inward").AsVector3();
            // The opposite post can carry the address. Both posts reach at least 1.78 m.
            var post = gate.GlobalPosition - gate.GetMeta("along").AsVector3() * 1.72f;
            gates[id] = gate.GlobalPosition;
            if (TimberHomeStyle.StableHash(id) % 3 != 0)
                Cell(post).Lantern(root, post + Vector3.Up * 1.64f + outward * .085f, outward);
        }

        var decorated = new HashSet<string>(StringComparer.Ordinal);
        foreach (var wall in FindChildren("*_Street_Wall_LOD0", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            if (wall.Mesh is null || wall.GetParent().Name == VariantAPbrMountedRootName) continue;
            Node? owner = wall.GetParent();
            while (owner != null && !owner.HasMeta("building_id")) owner = owner.GetParent();
            if (owner is not Node3D house || !house.IsVisibleInTree()
                || !registry.Buildings.TryGetValue(house.GetMeta("building_id").AsString(), out var building)
                || building.Role != "residential" || building.AddressId is not { } id
                || id == "ADR-BABAI" || !decorated.Add(id)) continue;

            var t = wall.GlobalTransform;
            var box = wall.GetAabb();
            var front = t * new Vector3(box.GetCenter().X, box.End.Y, box.End.Z);
            var outwards = t.Basis.Z.Normalized();
            var half = box.Size.X * t.Basis.X.Length() * .5f;
            if (half < 1.45f || half > 8f) continue;
            var seed = TimberHomeStyle.StableHash(id);
            var cell = Cell(front);
            var along = Vector3.Up.Cross(outwards);
            // Use the gable's bottom log, with fasteners reaching out past the carved trim.
            var belt = front - Vector3.Up * .065f;
            if (VillageSeason.Summer)
                _summerWalls[id] = new SummerFacade(belt, along, outwards, half, house);
            cell.Festoon(belt - along * (half - .14f), belt + along * (half - .14f), outwards, seed);
            if (!gates.ContainsKey(id) || seed % 3 == 0)
                cell.Lantern(root, belt - along * (half - .24f) - Vector3.Up * .43f, outwards);

            // Some households carry the strand up the two bargeboards. Read the
            // roof itself because the occasional second storey lifts it by 2.4 m.
            var roof = wall.GetParent().GetNodeOrNull<MeshInstance3D>(
                wall.Name.ToString().Replace("_Street_Wall_", "_Roof_", StringComparison.Ordinal));
            if (seed % 2 == 0 && roof?.Mesh != null)
            {
                var r = roof.GetAabb();
                var apex = roof.ToGlobal(new(r.GetCenter().X, r.End.Y - .04f, r.End.Z));
                var left = roof.ToGlobal(new(r.Position.X + .04f, r.Position.Y + .02f, r.End.Z));
                var right = roof.ToGlobal(new(r.End.X - .04f, r.Position.Y + .02f, r.End.Z));
                cell.Festoon(left, apex, outwards, seed + 1, rake: true);
                cell.Festoon(apex, right, outwards, seed + 2, rake: true);
            }

            // Side-on lots also get a return under the long eave. Stay clear of
            // the enclosed entrance on the right, which occupies the rear half.
            var street = gates.TryGetValue(id, out var gateAt) ? gateAt - front : -front;
            var side = street.Dot(along) < 0 ? -1f : 1f;
            if (Mathf.Abs(street.Dot(along)) < Mathf.Abs(street.Dot(outwards)) * .65f) continue;
            var sideWall = wall.GetParent().GetNodeOrNull<MeshInstance3D>(
                wall.Name.ToString().Replace("_Street_", side < 0 ? "_Left_" : "_Right_", StringComparison.Ordinal));
            if (sideWall?.Mesh is null) continue;
            var depth = sideWall.GetAabb().Size.Z * sideWall.GlobalBasis.Z.Length();
            var start = belt + along * (half * side) - outwards * .14f;
            cell.Festoon(start, start - outwards * (depth * (side < 0 ? 1f : .45f) - .28f), along * side, seed);
        }

        if (_babaiNewExterior is { } shell)
        {
            var cell = Cell(shell.GlobalPosition);
            var outward = shell.GlobalBasis.Z.Normalized();
            // The top brackets pass under the sloping flashing. With the
            // festoon's .235 m stand-off, bulbs clear the .432 m drip edge.
            Vector3 Belt(float x, float y, float offset = .188f) =>
                shell.ToGlobal(new(x, y, BabaiHousePlan.WallFront + offset));
            var door = StyleBenchmarkInteriorFactory.DoorX;
            cell.Festoon(Belt(BabaiHousePlan.West, 5.54f, .28f), Belt(BabaiHousePlan.East, 5.54f, .28f), outward, 3);
            cell.Festoon(Belt(BabaiHousePlan.West, 2.8f), Belt(door - 1.48f, 2.8f), outward, 3);
            cell.Festoon(Belt(door + 1.48f, 2.8f), Belt(BabaiHousePlan.East, 2.8f), outward, 3);
            cell.Lantern(root, shell.ToGlobal(new(door - 1.04f, 2.13f, 4.88f)), outward);
        }

        var fixture = new ShaderMaterial { Shader = new Shader { Code = WinterFixtureShader } };
        var halo = new ShaderMaterial { Shader = new Shader { Code = WinterHaloShader } };
        root.PrepareLights(fixture, halo);
        var hardware = new BoxMesh { Material = fixture };
        var glow = new QuadMesh { Material = halo };
        foreach (var (key, cell) in cells)
        {
            cell.Publish(root, hardware, cell.Parts, $"Fixtures_{key.X}_{key.Y}");
            cell.Publish(root, glow, cell.Halos, $"Halos_{key.X}_{key.Y}");
        }
    }

    private static OmniLight3D CreateLanternLight(Vector3 position, float energy) => new()
    {
        Position = position, LightColor = new("ffb564"), Visible = energy > 0f,
        LightEnergy = energy, OmniRange = 4.9f, OmniAttenuation = 1.22f,
        ShadowEnabled = false, DistanceFadeEnabled = true, DistanceFadeBegin = 18f, DistanceFadeLength = 9f
    };

    // The bulbs and their halos remain in the static batches at every distance.
    // Only the pools of light on the ground follow the camera budget.
    internal partial class LanternRow : Node3D
    {
        internal const string CacheKey = "winterLanternPositions";
        private const int Capacity = 16;
        private readonly List<Vector3> _points = new();
        private readonly List<OmniLight3D> _lights = new(Capacity);
        private readonly int[] _nearest = new int[Capacity];
        private readonly float[] _scores = new float[Capacity];
        private readonly int[] _bound = new int[Capacity];
        private readonly int[] _target = new int[Capacity];
        private readonly float[] _levels = new float[Capacity];
        private double _elapsed = 1;
        private float _energy = 2.3f;
        private ShaderMaterial? _fixture, _halo;
        private Vector3 _previousEye, _lastEye, _lastLead;
        private ulong _cameraId;
        private int _lastLimit;
        private bool _fading;

        public void AddLamp(Vector3 position) => _points.Add(position);

        internal Vector3[] WorldPositions()
        {
            var points = new Vector3[_points.Count];
            var transform = GlobalTransform;
            for (var i = 0; i < points.Length; i++) points[i] = transform * _points[i];
            return points;
        }

        public void PrepareLights(ShaderMaterial? fixture = null, ShaderMaterial? halo = null)
        {
            _fixture = fixture;
            _halo = halo;
            var count = Math.Min(Capacity, _points.Count);
            Array.Fill(_bound, -1);
            Array.Fill(_target, -1);
            for (var i = 0; i < count; i++)
            {
                var lamp = CreateLanternLight(_points[i], 0f);
                AddChild(lamp);
                _lights.Add(lamp);
            }
            UpdateDaylight();
            SetProcess(_lights.Count > 0);
        }

        private void UpdateDaylight()
        {
            // The cached arrival street already contains the village_day materials.
            // Only the full world's row can change zones after it has been built.
            bool day = VillageSeason.Winter && !VillageSeason.IsNight(
                GetParent() is Act1ConnectedWorld { ActiveZoneId: "kara_urman_night" });
            float energy = VillageSeason.Summer ? 1.45f : day ? .28f : 2.3f;
            if (energy == _energy) return;
            _fixture?.SetShaderParameter("winter_day", day);
            _halo?.SetShaderParameter("winter_day", day);
            for (int i = 0; i < _lights.Count; i++)
            {
                _levels[i] *= energy / _energy;
                _lights[i].LightEnergy = _levels[i];
                _lights[i].OmniRange = day ? 2.25f : 4.9f;
            }
            _energy = energy;
        }

        private void SelectLights(Camera3D camera)
        {
            var eye = ToLocal(camera.GlobalPosition);
            var id = camera.GetInstanceId();
            var motion = eye - _previousEye;
            motion.Y = 0;
            _previousEye = eye;
            // Cover the fade and the next sample. Ignore walking bob, cuts and stalls.
            var lead = Vector3.Zero;
            if (id == _cameraId && _elapsed <= .3)
            {
                var velocity = motion / (float)_elapsed;
                var speed = velocity.Length();
                if (speed > 5f && speed < 50f)
                    lead = velocity * (Mathf.Min(7f, (speed - 5f) * .28f) / speed);
            }
            var limit = Math.Min(_lights.Count, GraphicsQuality.Preset switch { "low" => 6, "high" => Capacity, _ => 10 });
            if (id == _cameraId && limit == _lastLimit && eye.DistanceSquaredTo(_lastEye) < .04f
                && lead.DistanceSquaredTo(_lastLead) < .04f) return;
            _cameraId = id;
            _lastEye = eye;
            _lastLead = lead;
            _lastLimit = limit;
            _fading = true;
            var ahead = eye + lead;
            Array.Fill(_nearest, -1);
            Array.Fill(_scores, float.PositiveInfinity);
            for (var i = 0; i < _points.Count; i++)
            {
                var score = _points[i].DistanceSquaredTo(eye);
                // Keep nearby pools stable and prepare the next posts before their
                // distance fade starts. Never move a lit source to another post.
                if (score > 9f * 9f && lead != Vector3.Zero)
                    score = Mathf.Min(score, Mathf.Max(9f * 9f, _points[i].DistanceSquaredTo(ahead)));
                if (score > 27f * 27f) continue;
                if (Array.IndexOf(_bound, i) >= 0) score *= .80f;
                if (score >= _scores[limit - 1]) continue;
                var slot = limit - 1;
                while (slot > 0 && score < _scores[slot - 1])
                {
                    _scores[slot] = _scores[slot - 1];
                    _nearest[slot] = _nearest[slot - 1];
                    slot--;
                }
                _scores[slot] = score;
                _nearest[slot] = i;
            }

            Array.Fill(_target, -1);
            // A preset change reduces the number of winners, not their slot IDs.
            // Retain every winning binding so two slots never light the same post.
            for (var slot = 0; slot < _lights.Count; slot++)
                if (_bound[slot] >= 0 && Array.IndexOf(_nearest, _bound[slot]) >= 0)
                    _target[slot] = _bound[slot];
            for (var i = 0; i < limit && _nearest[i] >= 0; i++)
            {
                if (Array.IndexOf(_target, _nearest[i]) >= 0) continue;
                var free = Array.IndexOf(_target, -1);
                // Reuse a retiring lamp before switching on another idle one.
                for (var slot = free; slot < _lights.Count; slot++)
                    if (_target[slot] < 0 && _bound[slot] >= 0) { free = slot; break; }
                _target[free] = _nearest[i];
            }
        }

        public override void _Process(double delta)
        {
            if (_lights.Count == 0) return;
            if (!IsVisibleInTree()) { _cameraId = 0; _elapsed = 1; return; }
            _elapsed += delta;
            if (_elapsed >= .1)
            {
                if (GetViewport().GetCamera3D() is not { } camera) return;
                UpdateDaylight();
                SelectLights(camera);
                _elapsed = 0;
            }
            if (!_fading) return;
            _fading = false;
            var step = _energy * Mathf.Min((float)delta, .05f) / .16f;
            for (var i = 0; i < _lights.Count; i++)
            {
                var lamp = _lights[i];
                if (_bound[i] != _target[i])
                {
                    if (_levels[i] > step)
                    {
                        _levels[i] -= step;
                        lamp.LightEnergy = _levels[i];
                        _fading = true;
                        continue;
                    }
                    _levels[i] = 0;
                    lamp.LightEnergy = 0;
                    lamp.Visible = false;
                    _bound[i] = _target[i];
                    if (_bound[i] >= 0)
                    {
                        lamp.Position = _points[_bound[i]];
                        lamp.Visible = true;
                    }
                }
                if (_bound[i] >= 0 && _levels[i] < _energy)
                {
                    _levels[i] = Mathf.Min(_energy, _levels[i] + step);
                    lamp.LightEnergy = _levels[i];
                    _fading |= _levels[i] < _energy;
                }
            }
        }
    }

    private sealed class WinterLightCell
    {
        public readonly List<(Transform3D Pose, Color Tint)> Parts = [];
        public readonly List<(Transform3D Pose, Color Tint)> Halos = [];
        private static readonly Color Iron = new(.055f, .048f, .044f, 0);
        private static readonly Color[] Glass = [new(1,.54f,.17f), new(1,.29f,.055f), new(1,.72f,.33f), new(1,.41f,.09f)];

        public void Box(Vector3 p, Vector3 along, Vector3 size, Color tint)
        {
            var z = along.Cross(Vector3.Up).Normalized();
            var y = z.Cross(along);
            Parts.Add((new Transform3D(new Basis(along * size.X, y * size.Y, z * size.Z), p), tint));
        }

        private void Bulb(Vector3 p, Vector3 along, Vector3 size, Color colour, float diameter)
        {
            Box(p, along, size, colour);
            Halos.Add((new Transform3D(Basis.Identity.Scaled(Vector3.One * diameter), p), colour));
        }

        public void Festoon(Vector3 a, Vector3 b, Vector3 normal, uint seed, bool rake = false)
        {
            // Summer already mounts a separate span from the facade to a tree.
            if (VillageSeason.Summer) return;
            var length = a.DistanceTo(b);
            if (length < 1f || length > 16f) return;
            var along = a.DirectionTo(b);
            int spans = Math.Max(1, Mathf.RoundToInt(length / 2.8f));
            int steps = Math.Max(4, Mathf.RoundToInt(length / spans / (.30f + seed % 3 * .035f)));
            float sag = Mathf.Min(.24f, length / spans * (rake ? .032f : .07f));
            float offset = rake ? .125f : .235f;
            Vector3 Point(int i)
            {
                var u = (i % steps) / (float)steps;
                return a.Lerp(b, i / (float)(steps * spans)) + normal * offset - Vector3.Up * (4 * sag * u * (1 - u));
            }
            for (int i = 0; i <= spans * steps; i++)
            {
                var p = Point(i);
                if (i % steps == 0) Box(p - normal * (offset * .5f), along, new(.036f,.044f,offset + .06f), Iron);
                if (i == 0) continue;
                var q = Point(i - 1);
                Box((p + q) * .5f, q.DirectionTo(p), new(p.DistanceTo(q) + .005f,.017f,.017f), Iron);
                var socket = (p + q) * .5f;
                var horizontal = Vector3.Up.Cross(normal);
                Box(socket - Vector3.Up * .033f, horizontal, new(.043f,.073f,.043f), Iron);
                Bulb(socket - Vector3.Up * .105f, horizontal, new(.081f,.094f,.081f), Glass[(seed + i) % 4], .64f);
            }
        }

        public void Lantern(Node3D root, Vector3 mount, Vector3 normal)
        {
            var along = Vector3.Up.Cross(normal);
            var p = mount + normal * .36f;
            Box(mount, along, new(.11f,.27f,.10f), Iron);
            Box(mount + normal * .18f + Vector3.Up * .10f, along, new(.062f,.055f,.43f), Iron);
            Box(p + Vector3.Up * .065f, along, new(.15f,.085f,.15f), Iron);
            Box(p, along, new(.33f,.055f,.33f), Iron);
            Box(p - Vector3.Up * .31f, along, new(.23f,.044f,.23f), Iron);
            for (var x = -1; x <= 1; x += 2)
            for (var z = -1; z <= 1; z += 2)
                Box(p + (along * x + normal * z) * .094f - Vector3.Up * .16f, along, new(.019f,.30f,.019f), Iron);
            var centre = p - Vector3.Up * .16f;
            Bulb(centre, along, new(.174f,.277f,.174f), Glass[2], VillageSeason.Summer ? .94f : 1.65f);
            var position = centre + normal * .12f;
            if (root is LanternRow row) row.AddLamp(position);
            else root.AddChild(CreateLanternLight(position, VillageSeason.Summer ? 1.45f : 2.3f));
        }

        public void Publish(Node3D root, Mesh mesh, List<(Transform3D Pose, Color Tint)> pieces, string name,
            float range = 0, float margin = 1f)
        {
            if (pieces.Count == 0) return;
            var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true, Mesh = mesh, InstanceCount = pieces.Count };
            for (int i = 0; i < pieces.Count; i++)
            {
                batch.SetInstanceTransform(i, pieces[i].Pose);
                batch.SetInstanceColor(i, pieces[i].Tint);
            }
            root.AddChild(new MultiMeshInstance3D { Name = name, Multimesh = batch,
                VisibilityRangeEnd = range > 0 ? range : GraphicsQuality.Low ? 54f : 82f,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = margin });
        }
    }

    private const string WinterFixtureShader = """
        shader_type spatial;
        uniform bool winter_day = false;
        varying vec3 pane;
        void vertex() {
            // The same batch contains 94 mm festoon bulbs, 277 mm panes and ironwork.
            bool lantern = winter_day && COLOR.a > 0.5 && length(MODEL_MATRIX[1].xyz) > 0.2;
            pane = vec3(abs(NORMAL.x) > 0.5 ? VERTEX.z : VERTEX.x, VERTEX.y, lantern ? 1.0 : 0.0);
        }
        void fragment() {
            ALBEDO = COLOR.rgb;
            EMISSION = COLOR.rgb * COLOR.a * 4.4;
            ROUGHNESS = 0.64;
            if (pane.z > 0.5) {
                // Frosted amber glass, with the brightest part behind the centre of each face.
                vec2 d = pane.xy * vec2(5.2, 2.9);
                ALBEDO = vec3(0.028, 0.016, 0.007);
                SPECULAR = 0.1;
                EMISSION = vec3(0.26, 0.12, 0.032) + vec3(1.46, 0.91, 0.33) * exp(-dot(d, d));
            }
        }
        """;

    private const string WinterHaloShader = """
        shader_type spatial;
        render_mode unshaded, blend_add, depth_draw_never, cull_disabled;
        uniform bool winter_day = false;
        varying flat float day_lantern;
        void vertex() {
            vec3 centre = MODELVIEW_MATRIX[3].xyz;
            float size = length(MODEL_MATRIX[0].xyz);
            day_lantern = winter_day && size > 1.0 ? 1.0 : 0.0;
            POSITION = PROJECTION_MATRIX * vec4(centre + vec3(VERTEX.xy, 0.0) * mix(size, 0.56, day_lantern), 1.0);
        }
        void fragment() {
            vec2 p = abs(floor((UV - 0.5) * 25.0 + 0.5) / 12.5);
            float r = dot(p,p);
            float star = (1.0 - step(0.06, min(p.x, p.y))) * max(0.0, 1.0 - r * 2.6);
            ALBEDO = COLOR.rgb;
            ALPHA = 0.48 * max(0.0, exp(-5.5 * r) - 0.005) + 0.22 * star;
            if (day_lantern > 0.5) {
                vec2 d = UV - 0.5;
                ALPHA = 0.12 * exp(-22.0 * dot(d, d));
            }
        }
        """;
}
