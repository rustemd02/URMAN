using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class MilashMarket
{
    private Node3D _pane = null!, _paneStubs = null!;
    private StaticBody3D _paneBody = null!;
    private InteractionTarget _paneUse = null!;
    private Node3D? _paneFx;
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
            }
            """ } };
        PaneMesh(_paneBody, new QuadMesh { Size = size }, _paneFinish);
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
        if (IsInstanceValid(_paneFx)) _paneFx!.QueueFree();
        _paneFx = null;
        ProjectPane(broken);
    }

    private void ProjectPane(bool broken)
    {
        _paneOpen = broken;
        _paneBody.Visible = !broken;
        _paneBody.CollisionLayer = broken ? 0u : 2u;
        _paneStubs.Visible = broken;
        _paneUse.SetPresentationEnabled(!broken && _paneFx == null);
    }

    private void PunchDisplay()
    {
        if (_paneOpen || _paneFx != null || GetViewport().GetCamera3D() is not { } camera) return;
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
        if (_bridge?.SessionIdentity is not { } session) return;
        var fx = new Node3D { Name = "GlassImpact" };
        _paneFx = fx;
        _pane.AddChild(fx);
        _paneUse.SetPresentationEnabled(false);
        var sound = new AudioStreamPlayer3D { Name = "ContactAndFall", Position = hit, Stream = PaneSound(),
            Bus = AudioSettingsService.SfxBus, VolumeDb = -5, UnitSize = 2, MaxDistance = 16 };
        fx.AddChild(sound);
        var core = new Node3D { Name = "CrushCone", Visible = false };
        var outer = new Node3D { Name = "RunningCracks", Visible = false };
        fx.AddChild(core);
        fx.AddChild(outer);
        var pieces = PaneFracture(core, outer, hit, _paneHalf);
        bool CanStrike()
        {
            if (_paneFx != fx) return false;
            if (ReferenceEquals(session, _bridge?.SessionIdentity) && Active) return true;
            SetGlassBroken(false);
            return false;
        }
        var beat = fx.CreateTween();
        if (_player?.ReducedMotion != true)
        {
            var glove = PaneFist();
            fx.AddChild(glove);
            void Swing(float t)
            {
                if (!IsInstanceValid(camera)) return;
                var contact = camera.ToLocal(_pane.ToGlobal(hit));
                var ready = new Vector3(.238f, -.29f, -.16f);
                var fist = ready.Lerp(contact, t) + Vector3.Up * (.045f * Mathf.Sin(Mathf.Pi * t));
                var twist = Basis.FromEuler(new(-.26f * (1f - t), .19f * (1f - t), -.54f + .45f * t));
                glove.GlobalTransform = camera.GlobalTransform * new Transform3D(twist, fist);
            }
            Swing(0);
            beat.TweenMethod(Callable.From<float>(Swing), 0f, 1f, .16).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            var recoil = glove.CreateTween();
            recoil.TweenMethod(Callable.From<float>(Swing), 1f, 0f, .27).SetDelay(.174)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            recoil.TweenCallback(Callable.From(glove.QueueFree));
        }
        beat.TweenCallback(Callable.From(() =>
        {
            if (!CanStrike()) return;
            core.Visible = true;
            sound.VolumeDb = -17;
            sound.Play();
            GlassAudio(fx, hit, 1);
        }));
        beat.TweenInterval(.027);
        beat.TweenCallback(Callable.From(() => outer.Visible = true));
        beat.TweenInterval(.056);
        beat.TweenCallback(Callable.From(() =>
        {
            if (!CanStrike()) return;
            core.QueueFree();
            outer.QueueFree();
            ProjectPane(true);
            PaneScatter(fx, pieces, hit, Math.Sign(aim.Z));
            MarkGlassBroken();
        }));
        beat.TweenInterval(3.2);
        beat.TweenCallback(Callable.From(() =>
        {
            if (_paneFx == fx) _paneFx = null;
            fx.QueueFree();
        }));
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

    private readonly record struct PanePiece(Vector3 A, Vector3 B, Vector3 C)
    {
        internal Vector3 Centre => (A + B + C) / 3;
    }

    // Both the fracture lines and the airborne triangles use these exact vertices.
    private List<PanePiece> PaneFracture(Node3D core, Node3D outer, Vector3 hit, Vector2 half)
    {
        const int rays = 24;
        var rng = new Random(19877);
        var pieces = new List<PanePiece>();
        var previous = new Vector3[rays];
        var ends = new Vector3[rays];
        for (int i = 0; i < rays; i++)
        {
            previous[i] = hit;
            ends[i] = PaneBoundary((i + (i % 6 == 0 ? 0 : .66f * rng.NextSingle() - .33f)) / 6f, half);
        }
        using var close = new SurfaceTool();
        using var far = new SurfaceTool();
        close.Begin(Mesh.PrimitiveType.Triangles);
        far.Begin(Mesh.PrimitiveType.Triangles);
        var lines = close;
        void Crack(Vector3 a, Vector3 b, float width)
        {
            var n = Vector3.Back.Cross(b - a).Normalized() * width;
            lines.SetColor(new Color("375057"));
            lines.AddVertex(a - n); lines.AddVertex(b - n); lines.AddVertex(b);
            lines.AddVertex(a - n); lines.AddVertex(b); lines.AddVertex(a);
            lines.SetColor(new Color("dffbff"));
            lines.AddVertex(a); lines.AddVertex(b); lines.AddVertex(b + n);
            lines.AddVertex(a); lines.AddVertex(b + n); lines.AddVertex(a + n);
        }
        foreach (var t in new[] { .052f, .156f, .35f, .63f, 1f })
        {
            if (t > .2f) lines = far;
            var current = new Vector3[rays];
            for (int i = 0; i < rays; i++)
            {
                var radius = t == 1 ? 1 : t * (.78f + .44f * rng.NextSingle());
                var neighbor = ends[(i + 1) % rays];
                var tip = t == 1 ? ends[i] : ends[i].Lerp(neighbor, .30f * rng.NextSingle());
                current[i] = hit.Lerp(tip, radius);
                Crack(previous[i], current[i], .00065f + .00082f * rng.NextSingle());
            }
            for (int i = 0; i < rays; i++)
            {
                int j = (i + 1) % rays;
                pieces.Add(new(previous[i], current[i], current[j]));
                if (previous[i] != hit)
                {
                    pieces.Add(new(previous[i], current[j], previous[j]));
                    if (rng.NextSingle() < .41f) Crack(previous[i], current[j], .00048f);
                }
                if (t < 1) Crack(current[i], current[j], .00038f + .00054f * rng.NextSingle());
            }
            previous = current;
        }
        var finish = new StandardMaterial3D { VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        PaneMesh(core, close.Commit(), finish);
        PaneMesh(outer, far.Commit(), finish);
        return pieces;
    }

    private void PaneScatter(Node3D fx, List<PanePiece> pieces, Vector3 hit, int direction)
    {
        var rng = new Random(7154);
        var bounce = new PhysicsMaterial { Friction = .48f, Bounce = .26f };
        var chips = new List<(Vector3 Centre, Basis Shape, Vector3 Velocity, Vector3 Axis, float Spin)>();
        int solids = 0;
        for (int i = 0; i < pieces.Count; i++)
        {
            var p = pieces[i];
            var centre = p.Centre;
            var ab = p.B - p.A;
            var ac = p.C - p.A;
            var area = ab.Cross(ac).Length() * .5f;
            if (area < .000008f) continue;
            var radial = centre - hit;
            var impulse = 1f / (1 + radial.LengthSquared() * 6);
            var velocity = radial.Normalized() * (.34f + rng.NextSingle()) * impulse
                + Vector3.Back * (direction * (.55f + impulse * rng.NextSingle() * 2.45f));
            if (i % 7 == 0) velocity.Z *= -.42f;
            var spin = new Vector3(rng.NextSingle() - .5f, rng.NextSingle() - .5f, rng.NextSingle() - .5f) * 31;
            if (solids < 12 && i % 4 == 0 && area > .006f)
            {
                solids++;
                var shard = new RigidBody3D { Name = "FallingShard" + solids, Position = centre, Mass = area * 15,
                    CollisionLayer = 0, CollisionMask = 3, PhysicsMaterialOverride = bounce, ContinuousCd = true,
                    LinearVelocity = fx.GlobalBasis * velocity, AngularVelocity = fx.GlobalBasis * spin };
                var a = p.A - centre; var b = p.B - centre; var c = p.C - centre;
                using var mesh = new SurfaceTool();
                mesh.Begin(Mesh.PrimitiveType.Triangles);
                PanePrism(mesh, a, b, c);
                PaneMesh(shard, mesh.Commit(), _paneFinish);
                var z = Vector3.Back * .004f;
                shard.AddChild(new CollisionShape3D { Shape = new ConvexPolygonShape3D {
                    Points = [a + z, b + z, c + z, a - z, b - z, c - z], Margin = .001f } });
                fx.AddChild(shard);
                if (_player != null) shard.AddCollisionExceptionWith(_player);
            }
            else
            {
                chips.Add((centre, new Basis(ab, ac, Vector3.Back), velocity, spin.Normalized(), spin.Length()));
            }
        }
        // The small fragments fly in one instanced draw. No extra physics contacts.
        using var unit = new SurfaceTool();
        unit.Begin(Mesh.PrimitiveType.Triangles);
        var origin = new Vector3(-1f / 3, -1f / 3, 0);
        PanePrism(unit, origin, origin + Vector3.Right, origin + Vector3.Up);
        var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = unit.Commit(), InstanceCount = chips.Count };
        var sparks = new MultiMeshInstance3D { Name = "SmallFragments", Multimesh = batch,
            MaterialOverride = _paneFinish, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        fx.AddChild(sparks);
        void Fall(float t)
        {
            for (int i = 0; i < chips.Count; i++)
            {
                var chip = chips[i];
                var at = chip.Centre + chip.Velocity * t + Vector3.Down * (4.905f * t * t);
                var scale = Mathf.Clamp((ToLocal(fx.GlobalPosition).Y + at.Y) * 5, 0, 1);
                var shape = new Basis(chip.Axis, chip.Spin * t) * chip.Shape;
                batch.SetInstanceTransform(i, new(shape.Scaled(Vector3.One * scale), at));
            }
        }
        Fall(0);
        var fall = sparks.CreateTween();
        fall.TweenMethod(Callable.From<float>(Fall), 0f, .96f, .96);
        fall.TweenCallback(Callable.From(sparks.QueueFree));
    }

    private static AudioStreamWav PaneSound()
    {
        const int rate = 32000;
        var wave = new float[rate * 2];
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
            Ring(.012f + rng.NextSingle() * .145f, 1880 + rng.NextSingle() * 8200,
                .06f + .12f * rng.NextSingle(), .013f + .041f * rng.NextSingle(), 1.62f);
        for (int i = 0; i < 74; i++)
        {
            var delay = rng.NextSingle();
            var moment = .425f + delay * delay * .92f;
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
