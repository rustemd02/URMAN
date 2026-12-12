using System;
using Godot;

namespace Urman.Godot;

public partial class MilashMarket
{
    // Two independent impacts can overlap. The original pane, crack ribbons
    // and triangles all use the same local XY plane, in metres.
    private const int FractureRays = 20;
    private const float FirstDrop = .37f;
    private readonly Fracture[] _fractures = new Fracture[2];
    private readonly record struct Fault(Vector3 Start, Vector3 End, Vector3 Cross, float Birth, float Drop);
    private readonly record struct Flake(Transform3D Rest, Vector3 Velocity, Vector3 Axis, float Spin, float Drop, float Ground);
    private sealed class Fracture
    {
        internal required Node3D Root;
        internal required MultiMesh Lines, Pieces;
        internal required AudioStreamPlayer3D Contact, Crash;
        internal readonly RigidBody3D[] Splinters = new RigidBody3D[3];
        internal readonly Vector3[] Ends = new Vector3[FractureRays];
        internal Vector3[] Previous = new Vector3[FractureRays];
        internal Vector3[] Current = new Vector3[FractureRays];
        internal readonly Fault[] Web = new Fault[FractureRays * 13];
        internal readonly Flake[] Chips = new Flake[FractureRays * 9];
        internal readonly Random Rng = new(19877);
        internal int Faults, Count, Direction, Dropped;
        internal float Age;
        internal bool Active, Swing, Struck, Released;
        internal ColdLeaf? Door;
        internal Vector3 Hit;
    }

    private void BuildFractures()
    {
        const string file = "res://assets/audio/act1/milash/window.wav";
        var contact = PaneSound();
        var crash = ResourceLoader.Exists(file) ? ResourceLoader.Load<AudioStream>(file)
            : AudioStreamWav.LoadFromFile(ProjectSettings.GlobalizePath(file));
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        var corner = new Vector3(-1f / 3, -1f / 3, 0);
        PanePrism(tool, corner, corner + Vector3.Right, corner + Vector3.Up);
        var triangle = tool.Commit();
        using var ribbon = new SurfaceTool();
        ribbon.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var side in new[] { -1, 1 })
        {
            ribbon.SetColor(side < 0 ? new Color("375057") : new Color("dffbff"));
            var n = Vector3.Up * side;
            ribbon.AddVertex(Vector3.Zero); ribbon.AddVertex(Vector3.Right); ribbon.AddVertex(Vector3.Right + n);
            ribbon.AddVertex(Vector3.Zero); ribbon.AddVertex(Vector3.Right + n); ribbon.AddVertex(n);
        }
        var strip = ribbon.Commit();
        var silver = new StandardMaterial3D { VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        var bounce = new PhysicsMaterial { Friction = .48f, Bounce = .26f };
        for (int i = 0; i < _fractures.Length; i++)
        {
            var root = new Node3D { Name = "GlassImpact" + i, Visible = false };
            AddChild(root);
            MultiMesh Batch(Mesh mesh, Material finish, int count)
            {
                var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = mesh, InstanceCount = count, VisibleInstanceCount = 0 };
                root.AddChild(new MultiMeshInstance3D { Multimesh = batch, MaterialOverride = finish,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                return batch;
            }
            AudioStreamPlayer3D Sound(AudioStream sample, float level)
            {
                var player = new AudioStreamPlayer3D { Stream = sample, Bus = AudioSettingsService.SfxBus,
                    VolumeDb = level, UnitSize = 2, MaxDistance = 18 };
                root.AddChild(player);
                return player;
            }
            var fx = _fractures[i] = new Fracture { Root = root,
                Pieces = Batch(triangle, _paneFinish, FractureRays * 9), Lines = Batch(strip, silver, FractureRays * 13),
                Contact = Sound(contact, -10), Crash = Sound(crash ?? contact, -5) };
            for (int j = 0; j < fx.Splinters.Length; j++)
            {
                var ab = new Vector3(.087f + .023f * j, .007f, 0);
                var ac = new Vector3(.041f, .112f - .018f * j, 0);
                var a = -(ab + ac) / 3;
                var b = a + ab;
                var c = a + ac;
                var z = Vector3.Back * .004f;
                var body = new RigidBody3D { Name = $"GlassChip{i}_{j}", Mass = .058f,
                    PhysicsMaterialOverride = bounce, Freeze = true, CollisionLayer = 0, CollisionMask = 0, Visible = false };
                body.AddChild(new MeshInstance3D { Mesh = triangle, MaterialOverride = _paneFinish,
                    Transform = new Transform3D(new Basis(ab, ac, Vector3.Back), Vector3.Zero),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                body.AddChild(new CollisionShape3D { Shape = new ConvexPolygonShape3D {
                    Points = [a + z, b + z, c + z, a - z, b - z, c - z], Margin = .001f } });
                AddChild(body);
                fx.Splinters[j] = body;
            }
        }
    }

    private void StartFracture(ColdLeaf? door, Vector3 hit, int direction, bool punch = false)
    {
        if (_bridge?.SessionIdentity == null || !ReferenceEquals(_session, _bridge.SessionIdentity)) return;
        var fx = _fractures[0];
        if (fx.Active && (!_fractures[1].Active || _fractures[1].Age > fx.Age)) fx = _fractures[1];
        if (fx.Active && fx.Age < 1.17f) return;
        if (fx.Active) StopFracture(fx);
        fx.Root.Transform = door == null ? _pane.Transform : door.Pivot.Transform * door.Glass.Transform;
        fx.Active = fx.Root.Visible = true;
        fx.Swing = punch && _player?.ReducedMotion != true;
        fx.Struck = fx.Released = false;
        fx.Door = door;
        fx.Hit = hit;
        fx.Direction = direction;
        fx.Age = fx.Swing ? -.16f : 0;
        fx.Dropped = 0;
        fx.Contact.Position = fx.Crash.Position = hit;
        fx.Crash.PitchScale = door != null ? 1.12f : punch ? 1 : .95f;
        if (door == null)
        {
            _paneBusy = true;
            _paneUse.SetPresentationEnabled(false);
            _paneFist.Visible = fx.Swing;
        }
        else
        {
            door.Breaking = true;
            door.Face.SetPresentationEnabled(false);
            door.Grip.SetPresentationEnabled(false);
        }
        LayoutFracture(fx, door == null ? _paneHalf : DoorHalf);
        StepFracture(fx, 0);
    }

    private void StopFracture(Fracture fx)
    {
        if (!fx.Active) return;
        fx.Active = fx.Root.Visible = false;
        fx.Pieces.VisibleInstanceCount = fx.Lines.VisibleInstanceCount = 0;
        fx.Crash.Stop();
        fx.Contact.Stop();
        foreach (var body in fx.Splinters)
        {
            body.Visible = false;
            body.Freeze = true;
            body.CollisionMask = 0;
        }
        if (fx.Door is { } door)
        {
            door.Breaking = false;
            ColdGlassState(door, door.Broken);
        }
        else
        {
            _paneFist.Visible = _paneBusy = false;
            ProjectPane(_paneOpen);
        }
    }

    // The impact only fills existing value-type arrays. The radial grid supplies
    // both sides of each visible fracture and all later moving triangle corners.
    private static void LayoutFracture(Fracture fx, Vector2 half)
    {
        var rng = fx.Rng;
        var hit = fx.Hit;
        fx.Count = fx.Faults = 0;
        for (int i = 0; i < FractureRays; i++)
        {
            fx.Previous[i] = hit;
            fx.Ends[i] = PaneBoundary((i + (i % 5 == 0 ? 0 : .58f * rng.NextSingle() - .29f)) / 5f, half);
        }
        void Line(Vector3 a, Vector3 b, float width, float birth, float drop)
        {
            var n = Vector3.Back.Cross(b - a).Normalized() * width;
            fx.Web[fx.Faults++] = new(a, b, n, birth, drop);
        }
        void Triangle(Vector3 a, Vector3 b, Vector3 c, float drop)
        {
            if ((b - a).Cross(c - a).LengthSquared() < 1e-12f) return;
            var at = (a + b + c) / 3;
            var radial = at - hit;
            float impulse = 1 / (1 + radial.LengthSquared() * 6);
            var velocity = radial.Normalized() * (.34f + rng.NextSingle()) * impulse;
            velocity.Z = fx.Direction * (.44f + impulse * rng.NextSingle() * 1.96f);
            if (fx.Door != null || rng.NextSingle() < .17f) velocity.Z *= -.57f;
            var spin = new Vector3(rng.NextSingle() - .5f, rng.NextSingle() - .5f, rng.NextSingle() - .5f);
            float height = fx.Root.Position.Y + at.Y - .012f;
            float ground = (velocity.Y + Mathf.Sqrt(velocity.Y * velocity.Y + 19.62f * height)) / 9.81f;
            fx.Chips[fx.Count++] = new(new Transform3D(new Basis(b - a, c - a, Vector3.Back), at),
                velocity, spin.Normalized(), spin.Length() * 24f, drop, ground);
        }
        ReadOnlySpan<float> radii = [.055f, .17f, .35f, .625f, 1f];
        ReadOnlySpan<float> onset = [0, .032f, .192f, .256f, .319f];
        for (int k = 0; k < radii.Length; k++)
        {
            for (int i = 0; i < FractureRays; i++)
            {
                var tip = fx.Ends[i].Lerp(fx.Ends[(i + 1) % FractureRays], .16f * rng.NextSingle());
                fx.Current[i] = k == 4 ? fx.Ends[i] : hit.Lerp(tip, radii[k] * (.85f + .3f * rng.NextSingle()));
            }
            for (int i = 0; i < FractureRays; i++)
            {
                int j = (i + 1) % FractureRays;
                // A short quiet pause follows the crushed centre. Loss of
                // support propagates in adjacent groups, with top corners last.
                float drop = FirstDrop + k * .097f + (k == 0 ? 0 : .046f * (i / 3 % 4)
                    + .074f * (fx.Current[i].Y / half.Y + 1)) + .019f * rng.NextSingle();
                float start = onset[k] + .011f * rng.NextSingle();
                var a = fx.Previous[i];
                var b = fx.Current[i];
                var c = fx.Current[j];
                Line(a, b, .00086f + .00075f * rng.NextSingle(), start, drop);
                if (k < 4) Line(b, c, .00069f, start + .021f, drop);
                Triangle(a, b, c, drop);
                if (k == 0) continue;
                if (rng.NextSingle() < .45f) Line(a, c, .00049f, start + .016f, drop);
                Triangle(a, c, fx.Previous[j], drop + .024f);
            }
            (fx.Previous, fx.Current) = (fx.Current, fx.Previous);
        }
    }

    private void TickFractures(float dt)
    {
        foreach (var fx in _fractures)
        {
            if (!fx.Active) continue;
            if (!ReferenceEquals(_session, _bridge?.SessionIdentity)) StopFracture(fx);
            else StepFracture(fx, dt);
        }
    }

    private void StepFracture(Fracture fx, float dt)
    {
        float age = fx.Age += dt;
        if (fx.Swing)
        {
            float t = Mathf.Clamp(age < 0 ? 1 + age / .16f : 1 - age / .27f, 0, 1);
            SwingFist(fx.Hit, t * t);
            if (age >= .27f) _paneFist.Visible = fx.Swing = false;
        }
        if (age < 0) return;
        if (!fx.Struck)
        {
            fx.Struck = true;
            fx.Contact.Play();
        }
        if (age >= FirstDrop && !fx.Released)
        {
            fx.Released = true;
            fx.Crash.Play();
            if (fx.Door != null) SaveColdGlass(fx.Door);
            else { ProjectPane(true); MarkGlassBroken(); }
        }
        if (age > 1.12f && fx.Door is { Breaking:true } door)
        {
            door.Breaking = false;
            ColdGlassState(door, true);
        }
        if (age > 3.2f) { StopFracture(fx); return; }
        if (age < 1.15f)
        {
            int visible = 0;
            for (int i = 0; i < fx.Faults; i++)
            {
                ref readonly var line = ref fx.Web[i];
                if (age <= line.Birth || age >= line.Drop) continue;
                float length = Mathf.Min(1, (age - line.Birth) / .037f);
                var along = (line.End - line.Start) * length;
                fx.Lines.SetInstanceTransform(visible++, new(new Basis(along,line.Cross,Vector3.Back), line.Start));
            }
            fx.Lines.VisibleInstanceCount = visible;
        }
        else if (fx.Lines.VisibleInstanceCount != 0) fx.Lines.VisibleInstanceCount = 0;
        if (!fx.Released) return;
        if (fx.Dropped < fx.Splinters.Length && age >= FirstDrop + .17f * fx.Dropped)
        {
            int j = fx.Dropped++;
            var body = fx.Splinters[j];
            int direction = fx.Door != null ? 1 : fx.Direction;
            body.Position = fx.Root.Position + fx.Hit + new Vector3(0, .034f * j, .065f * direction);
            body.Basis = Basis.Identity;
            if (_player != null) body.AddCollisionExceptionWith(_player);
            body.CollisionMask = 3;
            body.Freeze = false;
            body.Sleeping = false;
            body.Visible = true;
            body.LinearVelocity = GlobalBasis * new Vector3((j - 1) * .59f, .72f - .37f * j, direction * (1.4f - .36f * j));
            body.AngularVelocity = GlobalBasis * new Vector3(8f + j, 13f - 6f * j, -5f);
        }
        int count = 0;
        for (int i = 0; i < fx.Count; i++)
        {
            ref readonly var chip = ref fx.Chips[i];
            float t = age - chip.Drop;
            if (t <= 0) { fx.Pieces.SetInstanceTransform(count++, chip.Rest); continue; }
            float bounce = Mathf.Max(0, t - chip.Ground);
            if (bounce >= .34f) continue;
            float fly = t - bounce;
            var at = chip.Rest.Origin + chip.Velocity * fly + Vector3.Down * (4.905f * fly * fly);
            if (bounce > 0)
            {
                at += new Vector3(chip.Velocity.X, 0, chip.Velocity.Z) * (bounce * .38f);
                at.Y += Mathf.Max(0, bounce * (.95f - 4.905f * bounce));
            }
            var shape = new Basis(chip.Axis, (fly + bounce * .4f) * chip.Spin) * chip.Rest.Basis;
            if (bounce > 0) shape = shape.Scaled(Vector3.One * (1 - bounce / .34f));
            fx.Pieces.SetInstanceTransform(count++, new(shape, at));
        }
        fx.Pieces.VisibleInstanceCount = count;
    }
}
