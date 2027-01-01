using System;
using Godot;
using Section = Urman.Godot.PhotoBookHands.Section;

namespace Urman.Godot;

public partial class W02Controller
{
    // Encounter owns the waterline, the passage past the pier and all state.
    // The local figure faces +Z. Its waist and face straddle the two existing
    // sight points at .55 and 1.19 m even while it looks over its shoulder.
    internal sealed partial class WaterKeeper : Node3D
    {
        private const uint WaterBounceLayer = 1u << 9;
        private W02Controller _river = null!;
        private OmniLight3D _waterBounce = null!;
        private MeshInstance3D _head = null!;
        private readonly MeshInstance3D[] _arms = new MeshInstance3D[2];
        private readonly MeshInstance3D[] _forearms = new MeshInstance3D[2];
        private ShaderMaterial _flow = null!;
        private ShaderMaterial _mirror = null!;
        private bool _shown;
        private float _time;
        private static readonly Vector3 Neck = new(0f, 1.108f, .013f);

        internal void Build(W02Controller river)
        {
            _river = river;
            var matte = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true, VertexColorIsSrgb = false,
                Roughness = .72f, MetallicSpecular = .19f,
                RimEnabled = true, Rim = .29f, RimTint = .53f
            };
            // Only the lengths below the shoulders trail in the current.
            // Driving phase locally keeps pause and reduced motion effective.
            const string drape = """
                uniform float phase = 0.0;
                uniform float wake = 0.0;
                instance uniform bool tress = false;
                float move_cloth(inout vec3 point) {
                    float h = point.y;
                    float free_end = 1.0 - smoothstep(-.12, .98, h);
                    float wave = sin(phase * 1.53 + 5.2 * h + 4.1 * point.x);
                    float trailing = smoothstep(.08, .52, -point.z);
                    point.x += free_end * (.035 + trailing * .046) * wave;
                    point.z -= free_end * (.032 * cos(phase + 4.3 * h) + wake * (.06 + trailing * .13));
                    point.y += free_end * .018 * wave;
                    if (tress) {
                        // The ends drag behind the turning shoulders. The lock
                        // drawn through the comb falls back across the wrap.
                        float drag = free_end * trailing;
                        point.x += drag * (.28 * wake + .085 * sin(phase * 1.08 + 4.0 * h));
                        point.z -= drag * (.10 + .24 * wake);
                        float loose = smoothstep(.02, .10, point.z) * smoothstep(.06, .13, -point.x);
                        point.z += loose * free_end * wake * .16;
                    }
                    return 1.0 - smoothstep(.0, .35, h + wave * .025);
                }
                """;
            _flow = new ShaderMaterial { Shader = new Shader { Code = "shader_type spatial;\n" + drape + """

                varying float wet;
                void vertex() { wet = move_cloth(VERTEX); }
                void fragment() {
                    // The low sun behind the figure catches the wet lengths
                    // and the thinnest folds. Keep the centre of the robe matte.
                    float edge = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
                    float gloss = tress ? .88 : .16 + .58 * wet;
                    ALBEDO = COLOR.rgb * (1.0 - .35 * wet);
                    ROUGHNESS = .79 - .52 * gloss;
                    SPECULAR = .19 + .27 * gloss;
                    RIM = .15 + .35 * gloss;
                    RIM_TINT = .37;
                    BACKLIGHT = vec3(.65, .42, .20) * edge * edge * (.42 + gloss);
                }
                """ } };
            // Reflect the articulated meshes in the same transparent river as the piles.
            _mirror = new ShaderMaterial { Shader = new Shader { Code = $$"""
                shader_type spatial;
                render_mode unshaded, cull_front, shadows_disabled, skip_vertex_transform;
                {{drape}}
                uniform float river_y;
                instance uniform bool cloth = false;
                varying float height;
                varying float glint;
                void vertex() {
                    if (cloth) { move_cloth(VERTEX); }
                    vec3 world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    height = world.y - river_y;
                    world.y -= 2.0 * height;
                    vec3 ray = CAMERA_POSITION_WORLD - world;
                    vec2 at = world.xz + ray.xz * height / max(.1, ray.y);
                    vec2 across = vec2(-ray.z, ray.x) / max(.1, length(ray.xz));
                    float ripples = sin(dot(at, vec2(19.0, -31.0)) - phase * 2.8);
                    float chop = cos(dot(at, vec2(-44.0, 27.0)) + phase * 3.4 + ripples);
                    world.xz += across * (.032 * ripples + .018 * chop) * height;
                    glint = smoothstep(.1, 1.3, height) * (.5 + .5 * chop);
                    VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
                }
                void fragment() {
                    if (height <= 0.0) discard;
                    ALBEDO = mix(COLOR.rgb * vec3(.32, .48, .54), vec3(.10, .22, .21), .55 * glint);
                }
                """ } };
            _mirror.SetShaderParameter("river_y", river._world!.ToGlobal(Vector3.Up * WaterLevel).Y);
            matte.NextPass = _flow.NextPass = _mirror;
            BuildRobe();
            BuildFace(matte);
            BuildLocks();
            BuildArm(0, -1f, matte);
            BuildArm(1, 1f, matte);
            // The patch of reflected sky stays beside the pier as she turns
            // away. Only her meshes receive it, including the articulated hands.
            _waterBounce = new OmniLight3D
            {
                Name = "WaterBounce", Position = new(Position.X + 1.35f, WaterLevel + 1.48f, Position.Z + .18f),
                LightCullMask = WaterBounceLayer, LightColor = new("d4eee5"),
                LightEnergy = .74f, LightSpecular = .14f, OmniRange = 3.25f,
                OmniAttenuation = 1.2f, ShadowEnabled = false, Visible = false
            };
            river._world!.AddChild(_waterBounce);
            // Water is translucent. Before the board is returned the only
            // readable movement here should be the approaching current.
            ShowFigure(false);
        }

        private void ShowFigure(bool show)
        {
            foreach (var child in GetChildren())
                if (child is Node3D part) part.Visible = show;
            _shown = show;
        }

        public override void _Process(double delta)
        {
            if (!IsVisibleInTree()) return;
            var rise = Mathf.InverseLerp(EncounterPresenceRestY, EncounterPresenceAnswerY, _river._suAnasyY);
            var show = rise > .001f;
            var changed = show != _shown;
            if (changed) ShowFigure(show);
            var pass = _river.EncounterPassProgress;
            _waterBounce.Visible = show && pass < 1f;
            if (!show || (!changed && _river.EncounterModalOpen())) return;

            var still = _river.CurrentPlayerUsesReducedMotion();
            if (still) _time = 0f;
            else _time += (float)Math.Min(delta, .1);
            // Hold the gaze until the player gives her room. The stroke starts
            // on that acknowledgement, even if they took time to look up.
            var stroke = Smooth(pass / .18f) * (1f - Smooth((pass - .21f) / .40f));
            var lower = Smooth((pass - .23f) / .46f);
            var turn = Smooth((pass - .15f) / .75f);
            var answer = Smooth(rise) * (1f - Smooth(pass / .67f));
            var wake = Mathf.Sin(pass * Mathf.Pi);
            var breath = Mathf.Sin(_time * 1.61f);
            var sway = Mathf.Sin(_time * .94f);
            var approach = Mathf.SmoothStep(-ApproachSeconds, 0f, _river._departureSeconds);
            RotationDegrees = new Vector3(0f, 148f - (19f + 20f * approach) * answer + 134f * turn + 1.6f * sway, 0f);
            _head.RotationDegrees = new Vector3(9f - 24f * answer + 9f * stroke + 1.8f * breath,
                -12f - 12f * stroke - 35f * wake + 2.4f * sway, -4f + 6f * turn + breath);
            _arms[0].RotationDegrees = new Vector3(11f * lower, 4f * lower, -2f * sway);
            _forearms[0].RotationDegrees = new Vector3(18f * (1f - stroke) + 56f * lower
                + 28f * (1f - Smooth(rise)) + 1.5f * breath, -8f * turn, 2f * sway);
            _arms[1].RotationDegrees = new Vector3(8f * wake - 3f * breath, -9f * wake, 6f * answer + 3f * sway);
            _forearms[1].RotationDegrees = new Vector3(-12f * answer + 7f * wake, 6f * sway, -4f * breath);
            _flow.SetShaderParameter("phase", _time);
            _flow.SetShaderParameter("wake", wake);
            _mirror.SetShaderParameter("phase", _time);
            _mirror.SetShaderParameter("wake", wake);
        }

        private static Section S(float x, float y, float z, float w, float d = 0f) =>
            new(new Vector3(x, y, z), w, d == 0f ? w : d);

        private void BuildRobe()
        {
            // The river is translucent. Turn both submerged hems back into
            // the current so their flat end caps don't form a second skirt.
            using var robe = new Shape();
            robe.Profile("295654", 64, 13,
                S(.052f,-.35f,-.25f,.135f,.105f), S(.036f,-.064f,-.14f,.352f,.254f),
                S(.035f,.04f,-.112f,.344f,.258f),
                S(.014f,.3f,-.053f,.266f,.201f), S(0,.52f,-.022f,.211f,.147f),
                S(0,.664f,-.006f,.176f,.134f), S(0,.812f,0,.191f,.145f),
                S(0,.925f,0,.226f,.133f), S(0,.969f,0,.211f,.111f),
                S(0,1.005f,0,.141f,.092f), S(0,1.032f,0,.064f,.066f));
            robe.Profile("54746a", 36, 7, S(0,.97f,.002f,.137f,.103f),
                S(0,1.008f,.009f,.102f,.088f), S(0,1.049f,.01f,.077f,.073f),
                S(0,1.064f,.01f,.068f,.067f));
            robe.Attach(this, "Silhouette", _flow);

            // A gathered overlayer, with two unequal folds crossing the front.
            using var skirt = new Shape();
            skirt.Profile("406c64", 72, 16, S(-.046f,-.31f,-.218f,.145f,.108f),
                S(-.048f,-.064f,-.083f,.372f,.265f),
                S(-.042f,.054f,-.051f,.365f,.274f), S(-.021f,.235f,-.042f,.309f,.238f),
                S(.005f,.449f,-.023f,.254f,.181f), S(.009f,.593f,-.009f,.208f,.15f),
                S(0,.679f,-.003f,.167f,.123f));
            skirt.Attach(this, "StreamingLayer1", _flow);
            for (var side = -1; side <= 1; side += 2)
            {
                using var wrap = new Shape();
                wrap.Curve(side < 0 ? "588075" : "386459", 22, Vector3.Right,
                    S(side*.126f, .988f,.038f,.065f,.042f), S(side*.113f,.92f,.106f,.064f,.034f),
                    S(side*.038f,.786f,.14f,.061f,.028f), S(-side*.076f,.641f,.125f,.067f,.028f),
                    S(-side*.156f,.452f,.111f,.08f,.041f), S(-side*.21f,.226f,.111f,.085f,.042f),
                    S(-side*.267f,-.12f,-.035f,.052f,.018f));
                wrap.Attach(this, side < 0 ? "StreamingLayer2" : "StreamingLayer3", _flow);
            }
        }

        private void BuildFace(Material matte)
        {
            using var face = new Shape(Neck);
            face.Profile("aa805e", 24, 0, S(0,.99f,0,.061f,.047f), S(0,1.069f,.01f,.053f,.051f),
                S(0,1.132f,.012f,.056f,.052f));
            face.Profile("c99c78", 40, 0, S(0,1.064f,.058f,.011f,.023f),
                S(0,1.076f,.046f,.043f,.052f), S(0,1.111f,.025f,.066f,.077f),
                S(0,1.158f,.015f,.083f,.091f), S(0,1.195f,.011f,.085f,.091f),
                S(0,1.228f,.009f,.085f,.095f), S(0,1.275f,.004f,.079f,.087f),
                S(0,1.309f,-.006f,.043f,.052f), S(0,1.316f,-.01f,.003f,.004f));
            face.Profile("c18d6a", 16, 0, S(0,1.134f,.099f,.008f,.008f),
                S(0,1.143f,.111f,.015f,.016f), S(0,1.156f,.111f,.011f,.017f),
                S(0,1.192f,.098f,.009f,.009f), S(0,1.207f,.095f,.01f,.006f));
            face.Curve("854e43", 10, Vector3.Up, S(-.023f,1.113f,.098f,.001f),
                S(-.007f,1.114f,.103f,.004f), S(0,1.113f,.104f,.004f),
                S(.008f,1.114f,.103f,.004f), S(.023f,1.113f,.098f,.001f));
            face.Profile("263b3b", 40, 6, S(0,1.076f,-.043f,.075f,.058f),
                S(0,1.168f,-.043f,.107f,.095f), S(0,1.254f,-.025f,.11f,.114f),
                S(0,1.302f,-.008f,.092f,.094f), S(0,1.334f,-.009f,.045f,.055f),
                S(0,1.34f,-.008f,.003f,.004f));
            for (var side = -1; side <= 1; side += 2)
            {
                face.Curve("4b3732", 10, Vector3.Up, S(side*.014f,1.207f,.102f,.002f),
                    S(side*.038f,1.213f,.096f,.005f), S(side*.055f,1.21f,.081f,.004f),
                    S(side*.067f,1.204f,.07f,.001f));
                face.Curve("392f2c", 10, Vector3.Up, S(side*.016f,1.185f,.102f,.001f),
                    S(side*.033f,1.183f,.098f,.004f), S(side*.047f,1.184f,.089f,.003f),
                    S(side*.058f,1.188f,.079f,.001f));
                face.Curve("485d57", 16, Vector3.Back, S(-.01f,1.309f,.043f,.021f),
                    S(side*.037f,1.291f,.073f,.035f,.028f), S(side*.08f,1.251f,.043f,.039f),
                    S(side*.101f,1.17f,.008f,.035f,.027f), S(side*.11f,1.107f,-.019f,.026f,.018f));
            }
            _head = face.Attach(this, "Head", matte);
        }

        private void BuildLocks()
        {
            // Overlapping lengths fan out behind the shoulders, then lie
            // along the water. Each lighter ridge follows its parent lock.
            for (var i = 0; i < 9; i++)
            {
                var f = (i - 4f) / 4f;
                var bend = Mathf.Sin(i * 2.4f);
                var side = Mathf.Abs(f);
                using var hair = new Shape();
                var lockPath = new[]
                {
                    S(.084f*f, 1.261f, -.071f + .065f*side, .046f, .046f),
                    S(.112f*f, 1.094f, -.105f + .054f*side, .062f, .053f),
                    S(.221f*f, .953f, -.146f + .085f*side, .073f, .059f),
                    S(.288f*f + .032f*bend, .738f, -.172f + .09f*side, .066f, .054f),
                    S(.25f*f - .024f*bend, .498f, -.238f + .078f*side, .061f, .051f),
                    S(.341f*f + .029f*bend, .233f, -.297f + .051f*side, .055f, .04f),
                    S(.383f*f, .061f, -.46f + .062f*bend, .042f, .032f),
                    S(.439f*f + .065f*bend, .012f, -.624f + .079f*side, .032f, .017f),
                    S(.478f*f + .091f*bend, -.081f, -.886f + .15f*bend, .005f, .004f)
                };
                hair.Curve(i % 3 == 0 ? "374c4b" : "263d40", 18, Vector3.Right, lockPath);
                for (var j = 0; j < lockPath.Length; j++)
                {
                    var row = lockPath[j];
                    var shift = new Vector3(.28f * row.Width, 0f, -.87f * row.Depth);
                    lockPath[j] = new(row.Centre + shift, row.Width * .31f, row.Depth * .23f);
                }
                hair.Curve("52645d", 9, Vector3.Right, lockPath);
                if (i is 0 or 8)
                {
                    var hand = i == 0 ? -1f : 1f;
                    hair.Curve("435d54", 18, Vector3.Right,
                        S(hand*.092f,1.197f,.018f,.033f), S(hand*.113f,1.089f,.042f,.047f,.039f),
                        S(hand*(i == 0 ? .177f : .144f),.974f,.093f,.053f,.042f), S(hand*.11f,.866f,.147f,.049f,.034f),
                        S(hand*.145f,.712f,.146f,.044f,.032f), S(hand*.127f,.574f,.153f,.037f,.024f),
                        S(hand*.186f,.415f,.149f,.022f), S(hand*.182f,.281f+.101f*hand,.157f,.003f));
                }
                var strand = hair.Attach(this, $"HairStrand{i + 1}", _flow);
                strand.SetInstanceShaderParameter("tress", true);
            }
        }

        private void BuildArm(int index, float side, Material matte)
        {
            var shoulder = new Vector3(side * .18f, .935f, .002f);
            var elbow = new Vector3(side * .284f, .669f, .083f);
            var wrist = side < 0f ? new Vector3(-.344f, .914f, .165f) : new Vector3(.413f, .478f, .214f);
            var reach = (wrist - elbow).Normalized();
            var across = side < 0f ? new Vector3(.94f, .27f, -.32f).Slide(reach).Normalized()
                : Vector3.Up.Cross(reach).Normalized();
            using var sleeve = new Shape(shoulder);
            sleeve.Curve("3b665f", 24, Vector3.Right,
                new(shoulder + Vector3.Up * .049f, .031f, .042f),
                new(shoulder, .078f, .09f), S(side*.223f,.858f,.008f,.089f,.094f),
                S(side*.259f,.743f,.041f,.076f,.077f), new(elbow,.079f,.081f),
                new(elbow + Vector3.Down * .048f,.047f,.046f));
            _arms[index] = sleeve.Attach(this, $"Sleeve{index + 1}", matte);

            using var lower = new Shape(elbow);
            Section Along(float t, float w, float d) => new(elbow.Lerp(wrist, t), w, d);
            lower.Curve("39635d", 24, across, Along(-.15f,.044f,.041f), Along(0,.076f,.079f),
                Along(.29f,.08f,.072f), Along(.6f,.06f,.062f), Along(.83f,.058f,.055f),
                Along(.985f,.037f,.034f));
            lower.Curve("739080", 20, across, Along(.83f,.059f,.056f), Along(.87f,.059f,.055f),
                Along(.94f,.047f,.044f));
            if (side < 0f)
            {
                using var comb = new Shape(elbow);
                MakeCombGrip(lower, comb, wrist, reach, across);
                _forearms[index] = lower.Attach(_arms[index], $"Forearm{index + 1}", matte, shoulder);
                comb.Attach(_forearms[index], "RiverComb", new StandardMaterial3D
                {
                    VertexColorUseAsAlbedo = true, VertexColorIsSrgb = false,
                    Metallic = .38f, Roughness = .29f, RimEnabled = true, Rim = .38f, RimTint = .7f,
                    NextPass = _mirror
                }, elbow);
                return;
            }
            Vector3 Palm(float u, float v, float drop = 0f) => wrist + reach * u + across * v + Vector3.Down * drop;
            lower.Curve("bd906d", 14, across, new(Palm(-.029f,0),.029f,.021f),
                new(wrist,.03f,.021f), new(Palm(.049f,0),.041f,.018f), new(Palm(.086f,0,.005f),.036f,.013f));
            for (var finger = 0; finger < 4; finger++)
            {
                var v = (finger - 1.5f) * .0185f;
                var length = finger switch { 0 => .157f, 1 => .162f, 2 => .154f, _ => .138f };
                lower.Curve("c19471", 8, across, new(Palm(.069f,v,.004f),.01f,.011f),
                    new(Palm(.104f,v*1.08f,.01f),.009f,.009f),
                    new(Palm(length-.018f,v*1.13f,.021f),.007f,.007f),
                    new(Palm(length,v*1.1f,.031f),.004f,.005f));
            }
            lower.Curve("c19471", 10, across, new(Palm(.014f,-.015f),.019f,.017f),
                new(Palm(.046f,-.038f,.005f),.014f,.014f), new(Palm(.081f,-.058f,.018f),.011f,.01f),
                new(Palm(.095f,-.057f,.025f),.006f,.006f));
            _forearms[index] = lower.Attach(_arms[index], $"Forearm{index + 1}", matte, shoulder);
        }

        // The narrow end sits inside the closed fingers. The long tooth meets
        // the lock by the shoulder when the elbow reaches the top of its arc.
        private static void MakeCombGrip(Shape hand, Shape comb, Vector3 wrist, Vector3 reach, Vector3 across)
        {
            var outwards = across.Cross(reach).Normalized();
            Vector3 At(float u, float v, float z) => wrist + reach * u + across * v + outwards * z;
            hand.Curve("bd906d", 14, across, new(At(-.029f,0,0),.029f,.021f),
                new(wrist,.03f,.021f), new(At(.046f,0,0),.041f,.017f), new(At(.078f,0,0),.036f,.013f));
            for (var i = 0; i < 4; i++)
            {
                var v = (i - 1.5f) * .0185f;
                var tip = .114f - .003f * Mathf.Abs(i - 2);
                hand.Curve("c19471", 8, across, new(At(.068f,v,0),.01f,.011f),
                    new(At(tip-.012f,v,0),.009f,.009f), new(At(tip,v,-.014f),.009f,.009f),
                    new(At(tip-.007f,v,-.031f),.008f,.008f), new(At(.077f,v,-.037f),.006f,.006f));
            }
            hand.Curve("c19471", 10, across, new(At(.018f,.018f,0),.019f,.017f),
                new(At(.038f,.04f,-.005f),.016f,.016f), new(At(.066f,.047f,-.013f),.012f,.012f),
                new(At(.083f,.042f,-.026f),.007f,.007f));

            Section Ridge(float x, float y, float width, float depth) => new(At(.084f+y,x,-.016f),width,depth);
            comb.Curve("d19544", 12, reach, Ridge(-.055f,0,.005f,.004f), Ridge(-.045f,0,.012f,.008f),
                Ridge(.046f,0,.012f,.008f), Ridge(.074f,.002f,.021f,.01f), Ridge(.15f,.011f,.027f,.009f),
                Ridge(.226f,.002f,.021f,.009f), Ridge(.237f,0,.005f,.005f));
            comb.Curve("ffda87", 8, reach, Ridge(.055f,.012f,.002f,.003f), Ridge(.084f,.024f,.005f,.007f),
                Ridge(.15f,.036f,.005f,.007f), Ridge(.218f,.024f,.005f,.007f), Ridge(.235f,.008f,.002f,.003f));
            for (var i = 0; i < 9; i++)
            {
                var x = .073f + i * .019f;
                var tip = .065f + .012f * Mathf.Sin(Mathf.Pi * i / 8f);
                comb.Curve("ebbb64", 8, across, Ridge(x,-.009f,.007f,.006f),
                    Ridge(x,-.033f,.006f,.005f), Ridge(x,-tip,.003f,.003f));
            }
        }

        private sealed class Shape : IDisposable
        {
            private readonly SurfaceTool _tool = new();
            private readonly Vector3 _pivot;

            public Shape(Vector3 pivot = default)
            {
                _pivot = pivot;
                _tool.Begin(Mesh.PrimitiveType.Triangles);
            }

            // Catmull-Rom centre lines with common sections for the hands,
            // facial features and locks. Each joint has its own local pivot.
            private Section[] Sample(Section[] controls)
            {
                const int steps = 3;
                var result = new Section[(controls.Length - 1) * steps + 1];
                for (var i = 0; i + 1 < controls.Length; i++)
                {
                    var a = controls[Math.Max(0, i - 1)];
                    var b = controls[i];
                    var c = controls[i + 1];
                    var d = controls[Math.Min(i + 2, controls.Length - 1)];
                    for (var j = 0; j < steps; j++)
                    {
                        var t = j / (float)steps;
                        var centre = b.Centre.CubicInterpolate(c.Centre, a.Centre, d.Centre, t);
                        result[i * steps + j] = new(centre - _pivot,
                            Mathf.Lerp(b.Width, c.Width, t), Mathf.Lerp(b.Depth, c.Depth, t));
                    }
                }
                var end = controls[^1];
                result[^1] = new(end.Centre - _pivot, end.Width, end.Depth);
                return result;
            }

            public void Curve(string tint, int sides, Vector3 across, params Section[] controls)
            {
                _tool.SetColor(new Color(tint).SrgbToLinear());
                PhotoBookHands.Sweep(_tool, Sample(controls), across, sides);
            }

            // Horizontal sections keep the jaw and brow level. On the gown,
            // change both the depth and phase of the pleats towards the hem.
            public void Profile(string tint, int sides, int folds, params Section[] controls)
            {
                var color = new Color(tint).SrgbToLinear();
                var rows = Sample(controls);
                var points = new Vector3[rows.Length, sides];
                for (var i = 0; i < rows.Length; i++)
                for (var j = 0; j < sides; j++)
                {
                    var t = Mathf.Tau * j / sides;
                    var row = rows[i];
                    var fall = 1f - i / (float)(rows.Length - 1);
                    var wave = folds == 0 ? 0f : Mathf.Sin(t * folds + 2.8f * fall + .61f * Mathf.Cos(t * 3f));
                    var amplitude = 1f + wave * (.024f + .074f * fall);
                    points[i,j] = row.Centre + amplitude * new Vector3(
                        Mathf.Cos(t) * row.Width, 0f, Mathf.Sin(t) * row.Depth);
                }
                for (var i = 0; i + 1 < rows.Length; i++)
                for (var j = 0; j < sides; j++)
                {
                    var next = (j + 1) % sides;
                    Vertex(i,j); Vertex(i,next); Vertex(i+1,j);
                    Vertex(i+1,j); Vertex(i,next); Vertex(i+1,next);
                }
                // Seen from above the boards, even a small gap between the
                // collar and the turning neck would expose the inside.
                Cap(0, false);
                Cap(rows.Length - 1, true);

                void Cap(int i, bool upper)
                {
                    _tool.SetNormal(upper ? Vector3.Up : Vector3.Down);
                    _tool.SetColor(color);
                    _tool.SetUV(Vector2.Zero);
                    for (var j = 0; j < sides; j++)
                    {
                        var next = (j + 1) % sides;
                        _tool.AddVertex(rows[i].Centre);
                        _tool.AddVertex(points[i,upper ? j : next]);
                        _tool.AddVertex(points[i,upper ? next : j]);
                    }
                }

                void Vertex(int i, int j)
                {
                    var along = points[Math.Min(rows.Length - 1, i + 1),j] - points[Math.Max(0, i - 1),j];
                    var around = points[i,(j + 1) % sides] - points[i,(j + sides - 1) % sides];
                    var weight = folds == 0 ? 1f : .91f + .09f * Mathf.Sin(Mathf.Tau * j * folds / sides);
                    _tool.SetColor(new Color(color.R * weight, color.G * weight, color.B * weight));
                    _tool.SetNormal(along.Cross(around).Normalized());
                    _tool.SetUV(new Vector2(j / (float)sides, i / (float)(rows.Length - 1)));
                    _tool.AddVertex(points[i,j]);
                }
            }

            public MeshInstance3D Attach(Node3D parent, string name, Material material, Vector3 parentPivot = default)
            {
                _tool.Index();
                var part = new MeshInstance3D
                {
                    Name = name, Position = _pivot - parentPivot, Mesh = _tool.Commit(), MaterialOverride = material,
                    ExtraCullMargin = 2.85f
                };
                if (material is ShaderMaterial) part.SetInstanceShaderParameter("cloth", true);
                part.Layers |= WaterBounceLayer;
                parent.AddChild(part);
                return part;
            }

            public void Dispose() => _tool.Dispose();
        }
    }
}
