using Godot;
using System;
using System.Linq;

namespace Urman.Godot;

public partial class MilashMarket
{
    // The shop is on layer 1. The tube is visible to ordinary cameras only.
    // Bit 21 is outside their default 20-bit mask, including photo captures.
    private const uint TubeLayer = 1u << 17, PortraitLayer = 1u << 20;
    private static readonly Vector2 TubeSize = new(.665f, .499f);
    private SubViewport? _surveillanceView;
    private MeshInstance3D _tube = null!;
    private ShaderMaterial _phosphor = null!;
    private Node3D _portrait = null!;
    private Skeleton3D _portraitRig = null!;
    private Node3D? _trackedBody;
    private Skeleton3D? _trackedRig;
    private int _portraitSpine, _trackedSpine, _leftArm, _rightArm, _head;
    private object? _feedSession;
    private double _feedElapsed;
    private bool _feeding;
    private bool _feedHeld;

    private void BuildSurveillance()
    {
        var casing = TillFinish("414744", .53f);
        var black = TillFinish("141a1b", .57f);
        var steel = TillFinish("90958b", .41f, .59f);
        var lamp = ShellGlow("f3482d", 1.5f);
        var monitor = new Node3D
        {
            Name = "SecurityMonitor", Position = new(2.07f, 2.28f, 3.28f),
            Rotation = new(.24f, Mathf.Pi + .38f, 0)
        };
        AddChild(monitor);
        TillPart(monitor, "TubeHousing", new(0, .011f, -.156f), new(.608f, .502f, .312f), casing, .041f);
        TillPart(monitor, "Cabinet", new(0, 0, .087f), new(.786f, .638f, .244f), casing, .031f);
        TillPart(monitor, "RubberBezel", new(0, .024f, .209f), new(.707f, .547f, .038f), black, .018f);
        var fittings = new ShellBatch();
        for (int i = 0; i < 13; i++)
        {
            fittings.Box(black, new(-.124f + i * .016f, -.281f, .21f), new(.006f, .026f, .004f));
            foreach (int side in new[] { -1, 1 })
                fittings.Box(black, new(side * .304f, .118f, -.243f + .016f*i), new(.004f, .12f, .008f));
        }
        for (int i = 0; i < 3; i++)
        {
            var knob = new Vector3(.162f + .05f*i, -.28f, .211f);
            fittings.Rod(black, knob, knob + Vector3.Back*.016f, .017f);
            fittings.Box(steel, knob + new Vector3(0, .008f, .017f), new(.003f,.009f,.002f), -.6f+i*.53f);
        }
        fittings.Bead(lamp, new(.332f, -.279f, .211f), new(.007f,.007f,.004f));
        fittings.Mount(monitor, "VentsAndControls");
        var plate = TillText(monitor, new(-.243f, -.281f, .211f), "МИЛӘШ 01", .00108f, new Color("f6ecd2"));
        plate.Rotation = Vector3.Zero;

        var support = new ShellBatch();
        var top = new Vector3(2.07f, 3.23f, 3.28f);
        support.Box(steel, top, new(.233f, .038f, .226f));
        support.Rod(black, top, top + Vector3.Down * .694f, .028f);
        support.Rod(steel, top + Vector3.Down * .506f, top + Vector3.Down * .585f, .038f);
        var cable = monitor.Transform * new Vector3(.22f, .14f, -.305f);
        foreach (var offset in new Vector3[] { new(-.14f,-.814f,.446f), new(-.095f,-.799f,.47f),
            new(-.041f,-.705f,.413f), new(.032f,-.504f,.084f), new(.036f,-.396f,.016f), new(.036f,0,.016f) })
        {
            support.Rod(black, cable, top + offset, .007f);
            cable = top + offset;
        }

        // Front-left corner above the fixed transom. From here the checkout,
        // the customer's side of the belt and the length of the aisles are visible.
        var eye = new Vector3(-3.946f, 3.041f, 4.266f);
        var lens = new Transform3D(Basis.Identity, eye).LookingAt(new(.35f, .69f, -.09f), Vector3.Up);
        support.Rod(steel, eye + Vector3.Up*.114f, eye + Vector3.Up*.21f, .111f);
        support.Bead(black, eye + Vector3.Up*.105f, new(.105f, .118f, .105f));
        support.Rod(casing, eye + Vector3.Up*.068f, eye - lens.Basis.Z * .057f, .041f);
        support.Rod(black, eye - lens.Basis.Z * .057f, eye - lens.Basis.Z * .074f, .032f);
        support.Bead(lamp, eye + lens.Basis.X*.041f, new(.004f,.004f,.004f));
        support.Mount(this, "CeilingHardware");
        if (DisplayServer.GetName() == "headless") return;

        _surveillanceView = new SubViewport
        {
            Name = "SecurityFeed", Size = new(288, 216), World3D = GetWorld3D(),
            GuiDisableInput = true, CanvasCullMask = 0, PositionalShadowAtlasSize = 0,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
        };
        AddChild(_surveillanceView);
        var camera = new Camera3D
        {
            Name = "SecurityLens", CullMask = 1u | PortraitLayer, Fov = 81f, Near = .19f, Far = 12.9f,
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Color, BackgroundColor = new("9aa5a3"),
                AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new("e4f0e9"), AmbientLightEnergy = .98f
            }
        };
        _surveillanceView.AddChild(camera);
        camera.GlobalTransform = GlobalTransform * lens;
        camera.Current = true;
        _phosphor = new ShaderMaterial { Shader = new Shader { Code = SecurityTubeShader } };
        _phosphor.SetShaderParameter("camera_feed", _surveillanceView.GetTexture());
        _tube = new MeshInstance3D
        {
            Name = "PhosphorScreen", Position = new(0, .024f, .229f), Layers = TubeLayer,
            Mesh = new QuadMesh { Size = TubeSize }, MaterialOverride = _phosphor,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        monitor.AddChild(_tube);
        PreparePortrait();
        TreeExiting += StopSurveillance;
    }

    private void PreparePortrait()
    {
        // Keep only pieces omitted by FirstPersonController. The boots, legs
        // and coat visible in the feed are the real articulated FPS body.
        _portrait = GeneratedCharacterKitDressing.Attach(this, "aidar-cctv", "CouncilWitness", Vector3.Zero, sheltered: true);
        _portrait.Visible = false;
        GeneratedCharacterKitDressing.GroundSolesOnAnchor(_portrait);
        foreach (var animation in _portrait.FindChildren("*", nameof(AnimationPlayer), true, false).OfType<AnimationPlayer>())
        {
            animation.Stop();
            animation.QueueFree();
        }
        foreach (var mesh in _portrait.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            var name = mesh.Name.ToString();
            if (!name.StartsWith("CouncilWitness_", StringComparison.Ordinal)
                || !name.EndsWith("_LOD0", StringComparison.Ordinal)
                || name is "CouncilWitness_TrouserLeft_LOD0" or "CouncilWitness_TrouserRight_LOD0"
                    or "CouncilWitness_BootLeft_LOD0" or "CouncilWitness_BootRight_LOD0"
                    or "CouncilWitness_Body_LOD0" or "CouncilWitness_CoatHem_LOD0")
            {
                mesh.Visible = false;
                mesh.QueueFree();
                continue;
            }
            if (name == "CouncilWitness_Head_LOD0") _portraitRig = mesh.GetNode<Skeleton3D>(mesh.Skeleton);
            mesh.Layers = PortraitLayer;
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            mesh.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
            mesh.VisibilityRangeBegin = mesh.VisibilityRangeEnd = 0;
            mesh.Visible = true;
        }
        // A missing cosmetic LOD in a reduced kit must not stop loading the village.
        if (!IsInstanceValid(_portraitRig))
        {
            _portrait.Visible = false;
            return;
        }
        _portraitRig.ResetBonePoses();
        _portraitSpine = _portraitRig.FindBone("Spine");
        _head = _portraitRig.FindBone("Head");
        _leftArm = _portraitRig.FindBone("Arm.L");
        _rightArm = _portraitRig.FindBone("Arm.R");
    }

    private void UpdatePortrait(FirstPersonController player, Camera3D viewer)
    {
        if (!IsInstanceValid(_portraitRig) || _portraitSpine < 0) return;
        if (!IsInstanceValid(_trackedBody) || _trackedBody!.GetParent() != player)
        {
            _trackedBody = player.GetNodeOrNull<Node3D>("AidarLowerBody");
            _trackedRig = _trackedBody?.FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>().FirstOrDefault();
            _trackedSpine = _trackedRig?.FindBone("Spine") ?? -1;
        }
        _portrait.Visible = _trackedSpine >= 0 && IsInstanceValid(_trackedRig) && _trackedBody!.IsVisibleInTree()
            && (viewer.CullMask & PortraitLayer) == 0;
        if (!_portrait.Visible) return;
        _portrait.GlobalTransform = _trackedBody!.GlobalTransform;
        _portraitRig.SetBonePose(_portraitSpine, _trackedRig!.GetBonePose(_trackedSpine));
        float swing = .06f * Mathf.Min(3f, player.Velocity.Length()) * Mathf.Sin((float)player.BodyGroundTravelMeters * 4f);
        Pose(_leftArm, _heldTrolley != null ? -.94f : swing);
        Pose(_rightArm, _heldTrolley != null ? -.94f : -swing);
        Pose(_head, Mathf.Clamp(viewer.GlobalBasis.Z.Y * .74f, -.55f, .52f));

        void Pose(int index, float angle)
        {
            if (index >= 0) _portraitRig.SetBonePoseRotation(index, new Quaternion(Vector3.Right, angle)
                * _portraitRig.GetBoneRest(index).Basis.GetRotationQuaternion());
        }
    }

    private void StopSurveillance()
    {
        if (!_feeding) return;
        _feeding = false;
        _feedHeld = false;
        _feedSession = null;
        _feedElapsed = 0;
        _portrait.Visible = false;
        _phosphor.SetShaderParameter("online", false);
        _surveillanceView!.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
    }

    private bool TubeInView(Camera3D viewer, out float distanceSquared)
    {
        distanceSquared = 0f;
        if ((viewer.CullMask & TubeLayer) == 0) return false;
        var face = _tube.GlobalTransform;
        var view = viewer.GetCameraTransform();
        var offset = view.Origin - face.Origin;
        distanceSquared = offset.LengthSquared();
        if (face.Basis.Z.Dot(offset) <= 0f) return false;
        if (viewer.IsPositionInFrustum(face.Origin)) return true;

        // A visible sliver must keep playing even with the centre off screen.
        // Reject only if all four corners lie outside the same clip plane.
        // This also covers a close-up where no corner is itself on screen.
        var local = view.AffineInverse() * face;
        var projection = viewer.GetCameraProjection();
        int outside = 63;
        for (int i = 0; i < 4; i++)
        {
            var p = local * new Vector3((i & 1) == 0 ? -TubeSize.X * .5f : TubeSize.X * .5f,
                (i & 2) == 0 ? -TubeSize.Y * .5f : TubeSize.Y * .5f, 0);
            var c = projection * new Vector4(p.X, p.Y, p.Z, 1f);
            outside &= (c.X < -c.W ? 1 : 0) | (c.X > c.W ? 2 : 0)
                | (c.Y < -c.W ? 4 : 0) | (c.Y > c.W ? 8 : 0)
                | (c.Z < -c.W ? 16 : 0) | (c.Z > c.W ? 32 : 0);
            if (outside == 0) return true;
        }
        return false;
    }

    private void TickSurveillance(double delta)
    {
        if (_surveillanceView == null) return;
        if (!ReferenceEquals(_feedSession, _session)) StopSurveillance();
        if (_session == null || !Active || _player is not { VehicleControlled: false, SessionTransitionActive: false } player
            || !ContainsPoint(player.GlobalPosition) || !_tube.IsVisibleInTree())
        {
            StopSurveillance();
            return;
        }
        // A modal can temporarily replace the player's camera. Keep the CRT
        // texture, but cancel any pending capture and hide the camera-only rig.
        if (player.UiModalOpen)
        {
            if (_feeding && !_feedHeld)
            {
                _feedHeld = true;
                _portrait.Visible = false;
                _surveillanceView.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            }
            return;
        }
        if (GetViewport().GetCamera3D() is not { } viewer
            || !TubeInView(viewer, out var distanceSquared))
        {
            StopSurveillance();
            return;
        }
        // The rear aisle is still inside the shop. Reduce capture frequency
        // instead of blanking the CRT while it remains in sight.
        var interval = distanceSquared <= 25f ? .125 : distanceSquared <= 46f ? .25 : .5;
        if (_feedHeld)
        {
            _feedHeld = false;
            _feedElapsed = 0;
        }
        else if (_feeding)
        {
            _feedElapsed += delta;
            if (_feedElapsed < interval) return;
            // A close approach or a stalled frame must not queue catch-up renders.
            _feedElapsed %= interval;
        }
        UpdatePortrait(player, viewer);
        _surveillanceView.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        if (_feeding) return;
        _feedSession = _session;
        _feeding = true;
        _phosphor.SetShaderParameter("online", true);
    }

    private const string SecurityTubeShader = """
        shader_type spatial;
        render_mode unshaded, cull_back, fog_disabled;
        uniform sampler2D camera_feed : source_color, filter_linear, repeat_disable;
        uniform bool online = false;
        void fragment() {
            vec2 p = UV * 2.0 - 1.0;
            float r2 = dot(p,p);
            vec2 uv = 0.5 + p*(0.483 + 0.019*r2);
            float edge = length(max(abs(p)-vec2(0.90,0.87), vec2(0.0))*vec2(1.33,1.0));
            float mask = 1.0 - smoothstep(0.108,0.13,edge);
            vec3 phosphor = vec3(0.011,0.018,0.016);
            if (online) {
                vec3 rgb = texture(camera_feed, uv).rgb;
                float lum = dot(rgb, vec3(0.30,0.59,0.11));
                vec3 color = mix(vec3(lum), rgb, 0.37) * vec3(0.80,1.05,0.91);
                float scan = sin(uv.y*678.584) * (1.0 - smoothstep(0.003,0.009,fwidth(uv.y)));
                phosphor += color * (1.15 - .20*r2 + .075*scan);
                float led = 1.0 - smoothstep(.013,.019,length((uv-vec2(.071,.087))*vec2(1.333,1.0)));
                phosphor = mix(phosphor,vec3(1.,.04,.02),led);
            }
            float glint = 1.0 - smoothstep(.0,.11,abs(p.y+.81+.08*p.x-.1*p.x*p.x));
            ALBEDO = mix(vec3(.006),phosphor + vec3(.022)*glint,mask);
        }
        """;
}
