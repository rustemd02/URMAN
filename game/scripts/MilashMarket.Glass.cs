using System;
using Godot;

namespace Urman.Godot;

public partial class MilashMarket
{
    private Node3D _pane = null!, _paneStubs = null!;
    private StaticBody3D _paneBody = null!;
    private InteractionTarget _paneUse = null!;
    private Node3D _paneFist = null!;
    private bool _paneBusy;
    private Vector2 _paneHalf;
    private bool _paneOpen;
    private ShaderMaterial _paneFinish = null!;

    private void BuildDisplayGlass(Vector3 at, Vector2 size)
    {
        _paneHalf = size * .5f;
        _pane = new Node3D { Name = "DisplayGlazing", Position = at };
        AddChild(_pane);
        _paneBody = new StaticBody3D { Name = "Plate", CollisionLayer = 2, CollisionMask = 0 };
        _pane.AddChild(_paneBody);
        ShellContact(_paneBody, "Glass", Vector3.Zero, new(size.X, size.Y, .018f));
        _paneFinish = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled, depth_draw_never, specular_schlick_ggx;
            uniform sampler2D scene_color : hint_screen_texture, filter_linear, repeat_disable;
            uniform vec2 winter_pane_m = vec2(0.0);
            // Feathered hoarfrost grows inward from the cold glazing bead.
            // Work in metres so the branches keep their proportions.
            float frost_frond(vec2 p, float aa) {
                float strand = floor(p.x * 9.0);
                float seed = fract((strand + 4.37) * (strand + 2.59) * 0.731);
                float height = 0.036 + seed * 0.124;
                float stem = abs(fract(p.x * 9.0) - 0.5) / 9.0;
                float side = abs(fract((p.y - stem * 0.82) * 82.0) - 0.5);
                float needle = (1.0 - smoothstep(0.04, 0.10 + aa * 65.0, side))
                    * (1.0 - smoothstep(0.002, 0.009, aa));
                float width = 0.032 * (1.0 - smoothstep(0.0, height, p.y));
                float fringe = 1.0 - smoothstep(width, width + aa, stem);
                float spine = 1.0 - smoothstep(0.0, 0.0015 + aa, stem);
                return (1.0 - smoothstep(height * 0.65, height, p.y)) *
                    (0.32 * spine + 0.68 * fringe * needle);
            }
            void fragment() {
                vec3 n = normalize(NORMAL);
                float grazing = pow(1.0 - clamp(abs(dot(n, VIEW)), 0.0, 1.0), 3.0);
                float edge = 1.0 - COLOR.r;
                vec2 bend = n.xy * (0.003 + 0.008 * grazing + edge * 0.007);
                vec3 behind = texture(scene_color, clamp(SCREEN_UV + bend, vec2(0.001), vec2(0.999))).rgb;
                ALBEDO = vec3(0.023, 0.049, 0.052) + vec3(0.25, 0.48, 0.45) * edge;
                EMISSION = behind * vec3(0.89, 0.96, 0.97) * (1.0 - 0.4 * grazing)
                         + vec3(0.53, 0.72, 0.78) * (0.30 * grazing + 0.39 * edge);
                SPECULAR = 0.72;
                ROUGHNESS = 0.075;
                ALPHA = min(0.99, 0.48 + 0.42 * grazing + 0.42 * edge);
                if (winter_pane_m.x > 0.0) {
                    vec2 metres = UV * winter_pane_m;
                    vec2 rim = min(metres, winter_pane_m - metres);
                    float d = min(rim.x, rim.y);
                    float aa = max(0.0005, length(fwidth(metres)));
                    float feather = 0.0;
                    if (aa < 0.023 && d < 0.16) {
                        if (rim.y < 0.16) feather = frost_frond(vec2(metres.x + 0.16 * rim.y, rim.y), aa);
                        if (rim.x < 0.16) feather = max(feather, frost_frond(vec2(metres.y - 0.12 * rim.x, rim.x), aa));
                    }
                    float ice = 0.44 * (1.0 - smoothstep(0.0, 0.065, d))
                              + 0.52 * feather * (1.0 - smoothstep(0.006, 0.023, aa));
                    vec3 crystal = mix(vec3(0.42, 0.57, 0.73), vec3(1.0, 0.69, 0.39),
                                       1.0 - smoothstep(0.0, 0.30, metres.y));
                    EMISSION = mix(EMISSION, crystal, ice);
                    ROUGHNESS += ice * 0.68;
                    ALPHA = min(0.99, ALPHA + ice * 0.42);
                }
            }
            """ } };
        // Fracture pieces reuse _paneFinish with their own UVs. Keep the
        // frost confined to the intact sheet, without a second draw pass.
        var intact = Winter ? new ShaderMaterial { Shader = _paneFinish.Shader } : _paneFinish;
        if (Winter) intact.SetShaderParameter("winter_pane_m", size);
        PaneMesh(_paneBody, new QuadMesh { Size = size }, intact);
        _paneUse = Target(_pane, "window-punch", "Ударить кулаком по витрине", Vector3.Zero,
            new(size.X - .024f, size.Y - .024f, .076f), PunchDisplay);

        // A little glass stays embedded in the glazing bead in every save.
        _paneStubs = new Node3D { Name = "GlassInFrame", Visible = false };
        _pane.AddChild(_paneStubs);
        using var rim = new SurfaceTool();
        rim.Begin(Mesh.PrimitiveType.Triangles);
        var rng = new Random(8721);
        for (int i = 0; i < 56; i++)
        {
            var a = PaneBoundary(i / 14f, _paneHalf);
            var b = PaneBoundary((i + .86f) / 14f, _paneHalf);
            var inward = Vector3.Back.Cross(b - a).Normalized();
            PanePrism(rim, a, b, a.Lerp(b, rng.NextSingle()) + inward * (.009f + .12f * Mathf.Pow(rng.NextSingle(), 4)));
        }
        PaneMesh(_paneStubs, rim.Commit(), _paneFinish);
        _paneFist = PaneFist();
        _paneFist.Visible = false;
        _pane.AddChild(_paneFist);
        BuildFractures();
    }

    private static void PaneMesh(Node3D owner, Mesh mesh, Material material) =>
        owner.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

    private static Vector3 PaneBoundary(float side, Vector2 half)
    {
        var w = half.X;
        var h = half.Y;
        return side switch {
            < 1 => new((2 * side - 1) * w, -h, 0),
            < 2 => new(w, (2 * side - 3) * h, 0),
            < 3 => new((5 - 2 * side) * w, h, 0),
            _ => new(-w, (7 - 2 * side) * h, 0)
        };
    }

    private void SetGlassBroken(bool broken)
    {
        // A load can also replace an intact pane during the wind-up.
        foreach (var fx in _fractures) StopFracture(fx);
        _paneFist.Visible = false;
        _paneBusy = false;
        ProjectPane(broken);
    }

    private void ProjectPane(bool broken)
    {
        _paneOpen = broken;
        _paneBody.Visible = !broken;
        _paneBody.CollisionLayer = broken ? 0u : 2u;
        _paneStubs.Visible = broken;
        _paneUse.SetPresentationEnabled(!broken && !_paneBusy);
    }

    private void PunchDisplay()
    {
        if (_paneOpen || _paneBusy || GetViewport().GetCamera3D() is not { } camera) return;
        if (_heldTrolley != null || GetTree().GetFirstNodeInGroup("carry_coordinator") is CarryCoordinator { HeldItem: not null })
        {
            Hint("Сначала освободите руки.");
            return;
        }
        var eye = _pane.ToLocal(camera.GlobalPosition);
        var aim = _pane.GlobalBasis.Inverse() * -camera.GlobalBasis.Z;
        if (Mathf.Abs(aim.Z) < .001f) return;
        var reach = -eye.Z / aim.Z;
        var hit = eye + aim * reach;
        hit.Z = 0;
        if (reach <= 0 || Mathf.Abs(hit.X) >= _paneHalf.X || Mathf.Abs(hit.Y) >= _paneHalf.Y)
        {
            Hint("Наведите прицел на стекло.");
            return;
        }
        if (reach > .94f)
        {
            Hint("Подойдите к стеклу ближе.");
            return;
        }
        StartFracture(null, hit, Math.Sign(aim.Z), punch: true);
    }

    private void SwingFist(Vector3 hit, float t)
    {
        if (GetViewport().GetCamera3D() is not { } camera) return;
        var contact = camera.ToLocal(_pane.ToGlobal(hit));
        var ready = new Vector3(.238f, -.29f, -.16f);
        var fist = ready.Lerp(contact, t) + Vector3.Up * (.045f * Mathf.Sin(Mathf.Pi * t));
        var twist = Basis.FromEuler(new(-.26f * (1f - t), .19f * (1f - t), -.54f + .45f * t));
        _paneFist.GlobalTransform = camera.GlobalTransform * new Transform3D(twist, fist);
    }

    private static Node3D PaneFist()
    {
        var glove = new Node3D { Name = "AidarRightHand" };
        var knit = new StandardMaterial3D { AlbedoColor = new("3d4347"), Roughness = 1 };
        if (W01Controller.PrologueTextureSlot("aidar_glove_knit_albedo", null) is { } wool)
        {
            knit.AlbedoTexture = wool;
            knit.AlbedoColor = Colors.White;
            knit.Uv1Triplanar = true;
            knit.Uv1Scale = Vector3.One * 9;
            if (W01Controller.PrologueTextureSlot("aidar_glove_knit_normal", null) is { } stitch)
            {
                knit.NormalTexture = stitch;
                knit.NormalEnabled = true;
            }
        }
        var cuff = new StandardMaterial3D { AlbedoColor = new("514e47"), Roughness = 1 };
        var coat = new StandardMaterial3D { AlbedoColor = new("313934"), Roughness = .92f };
        var hand = new ShellBatch();
        hand.Bead(knit, new(0, .003f, .060f), new(.048f, .033f, .055f));
        for (int i = 0; i < 4; i++)
        {
            var x = (i - 1.5f) * .022f;
            var z = .003f * (i - 1) * (i - 1);
            hand.Bead(knit, new(x, .013f, z + .025f), new(.013f, .022f, .026f));
            hand.Bead(knit, new(x, -.011f, z + .022f), new(.012f, .021f, .017f));
            hand.Bead(knit, new(x, -.025f, z + .039f), new(.012f, .013f, .022f));
        }
        hand.Bead(knit, new(-.038f, -.016f, .051f), new(.016f, .025f, .028f), .37f);
        hand.Bead(knit, new(-.024f, -.034f, .027f), new(.027f, .013f, .014f), -.38f);
        var wrist = new Vector3(0, 0, .084f);
        var axis = new Vector3(.39f, -.53f, .81f).Normalized();
        hand.Rod(knit, wrist, wrist + axis * .105f, .038f);
        for (int i = 0; i < 6; i++)
            hand.Rod(cuff, wrist + axis * (.027f + .006f * i), wrist + axis * (.031f + .006f * i), .042f);
        hand.Rod(coat, wrist + axis * .058f, wrist + axis * .48f, .061f);
        hand.Rod(coat, wrist + axis * .47f, wrist + axis * .47f + new Vector3(.012f, -.065f, .45f), .076f);
        foreach (float t in new[] { .07f, .11f, .21f, .24f })
            hand.Bead(coat, wrist + axis * t, new(.069f, .065f, .072f));
        hand.Mount(glove, "Fist");
        return glove;
    }

    private static void PanePrism(SurfaceTool mesh, Vector3 a, Vector3 b, Vector3 c)
    {
        var d = Vector3.Back * .003f;
        void Face(Vector3 p, Vector3 q, Vector3 r)
        {
            mesh.SetNormal((r - p).Cross(q - p).Normalized());
            mesh.AddVertex(p);
            mesh.AddVertex(q);
            mesh.AddVertex(r);
        }
        void Edge(Vector3 p, Vector3 q)
        {
            Face(p + d, q + d, p - d);
            Face(q + d, q - d, p - d);
        }
        mesh.SetColor(Colors.White);
        Face(a + d, c + d, b + d);
        Face(a - d, b - d, c - d);
        mesh.SetColor(Colors.Black);
        Edge(a, b);
        Edge(b, c);
        Edge(c, a);
    }

    private static AudioStreamWav PaneSound()
    {
        const int rate = 32000;
        var wave = new float[rate * 5 / 2];
        var rng = new Random(21541);
        void Ring(float start, float frequency, float level, float decay, float snap)
        {
            int offset = (int)(rate * start);
            var frames = Math.Min((int)(rate * decay * 6), wave.Length - offset);
            var envelope = level;
            var damping = MathF.Exp(-1f / (rate * decay));
            float previous = 0;
            for (int i = 0; i < frames; i++)
            {
                var noise = rng.NextSingle() - .5f;
                var high = (noise - previous) * snap;
                wave[offset + i] += (MathF.Sin(Mathf.Tau * frequency * i / rate) + high) * envelope;
                envelope *= damping;
                previous = noise;
            }
        }
        // Wool-on-glass thud, brittle tear, then staggered little collisions on the tile.
        Ring(0, 118, .61f, .037f, .08f);
        Ring(.003f, 337, .33f, .018f, 1.3f);
        Ring(.008f, 1370, .19f, .055f, .36f);
        for (int i = 0; i < 38; i++)
            Ring(.18f + rng.NextSingle() * .34f, 1880 + rng.NextSingle() * 8200,
                .06f + .12f * rng.NextSingle(), .013f + .041f * rng.NextSingle(), 1.62f);
        for (int i = 0; i < 74; i++)
        {
            var delay = rng.NextSingle();
            var moment = .76f + delay * delay * 1.12f;
            var pitch = 1830f + rng.NextSingle() * 6150f;
            var gain = (.16f - .11f * delay) * (.4f + .6f * rng.NextSingle());
            Ring(moment, pitch, gain, .031f + rng.NextSingle() * .046f, .32f);
            Ring(moment, pitch * 1.438f, gain * .51f, .015f, .56f);
            Ring(moment + .061f + .155f * rng.NextSingle(), pitch, gain * .33f, .026f, .4f);
        }
        var bytes = new byte[wave.Length * 2];
        for (int i = 0; i < wave.Length; i++)
        {
            var sample = (short)(MathF.Tanh(wave[i] * 1.18f) * 30100);
            bytes[i * 2] = (byte)sample;
            bytes[i * 2 + 1] = (byte)(sample >> 8);
        }
        return new AudioStreamWav { MixRate = rate, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = bytes };
    }
}
