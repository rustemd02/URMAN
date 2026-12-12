using System;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private InteractionTarget? _televisionPower;
    private object? _televisionSession;
    private Action? _televisionStandby, _televisionRemote;

    private void BuildBabaiTelevision(Node3D room)
    {
        // The solid pier to the left of the family table. The diagonal leaves
        // the kitchen passage clear and points the tube at the daybed cushion.
        var set = new Node3D
        {
            Name = "BabaiTelevision", Position = new(-2.36f, 0, -2.94f), RotationDegrees = new(0, 58, 0)
        };
        room.AddChild(set);
        DressBabaiTelevision(set);
        void Contact(string name, Vector3 size, Vector3 at)
        {
            var body = new StaticBody3D { Name = name, Position = at, CollisionLayer = 1, CollisionMask = 1 };
            body.SetMeta("collisionOwner", "house-interior-floor-furniture");
            body.AddChild(new CollisionShape3D { Name = "Contact", Shape = new BoxShape3D { Size = size } });
            set.AddChild(body);
        }
        Contact("TelevisionStandContact", new(.84f, .884f, .50f), new(0, .442f, 0));
        Contact("TelevisionCaseContact", new(.778f, .555f, .446f), new(0, 1.1615f, -.018f));

        var center = new Node3D { Name = "ScreenCenter", Position = new(0, 1.191f, .227f) };
        set.AddChild(center);
        // The shared bowed panel has metric XY UVs. Map its front face to one
        // upright 4:3 image, independent of the bezel and the status lettering.
        const float width = .548f, height = .411f;
        var glass = new StandardMaterial3D
        {
            AlbedoColor = new("172123"), Metallic = .17f, Roughness = .24f,
            Uv1Scale = new(1 / width, -1 / height, 1), Uv1Offset = new(.5f, .5f, 0),
            TextureRepeat = false, EmissionEnabled = true, Emission = new("2049a8")
        };
        var screen = RuralPropGeometry.Part(center, "Glass",
            RuralPropGeometry.BowedPanel(width, height, .006f, .041f, -.012f), new(0, 0, -.003f), glass);
        screen.SetMeta("surfaceUVContract", "4:3; local material maps metric panel UV to full image");
        // A 256 × 192 title grid on the glass. At 64 px, the longer line
        // spans 220 cells and leaves the rounded edges clear of the outline.
        var status = DiscoveryLabel(center, "NoSignal", "НЕТ\nСИГНАЛА", new(0, 0, .002f), width / 256f);
        status.Font = UrmanUiTheme.DisplayFont;
        status.LineSpacing = -8f;
        status.Modulate = new Color("e6f4f3");
        status.Shaded = false;
        status.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        status.OutlineSize = 3;
        status.OutlineModulate = new Color("182b58");
        var lamp = new StandardMaterial3D { Roughness = .34f, EmissionEnabled = true };
        RuralPropGeometry.Tube(set, "PilotLight", new(.19f, .948f, .193f), new(.19f, .948f, .203f), .0055f, lamp, 12);
        var button = RuralPropGeometry.Tube(set, "PowerSwitch", new(.25f, .948f, .193f),
            new(.25f, .948f, .209f), .015f, PainterlyMaterialLibrary.ForColor("555754", "plastic_abs", sheltered: true), 20);
        var released = button.Position;
        var powered = false;

        bool CanPress() => BabaiWindowsActive && set.IsVisibleInTree() && _lifeCue?.IsPresenting != true
            && LifePlayer() is { ModalOpen: false, InIntro: false, VehicleControlled: false, HasPhotoBookGrip: false } player
            && player.GlobalPosition.DistanceSquaredTo(center.GlobalPosition) <= 2.85f * 2.85f
            && center.ToLocal(player.GlobalPosition).Z > 0
            && room.ToLocal(player.GlobalPosition).Y is > -.25f and < BabaiHousePlan.Headroom;

        var target = new InteractionTarget
        {
            Name = "TelevisionPower", InteractionId = "urman.chapter1:local/babai/television/power",
            Position = new(0, 1.178f, .229f), CollisionLayer = 4, CollisionMask = 0,
            PresentationRepeatAvailable = () => true, PresentationGate = CanPress
        };
        _televisionPower = target;
        target.PresentationRepeat = Toggle;
        target.AddChild(new CollisionShape3D { Name = "FrontRay", Shape = new BoxShape3D { Size = new(.776f, .522f, .075f) } });
        set.AddChild(target);
        SetPower(false);
        _televisionStandby = () => { if (powered) SetPower(false); };
        if (_restDaybed is { } bed)
        {
            // The sleeping interaction keeps the whole cushion. The remote
            // only responds to its seated owner and owns no extra ray.
            var remote = DressSofaRemote(room, bed.Position + new Vector3(-.14f, -.035f, .72f));
            _televisionRemote = () =>
            {
                if (_restView is not { Current: true } view || view.Seat != bed || !IsRestingAtHome(view.Player)
                    || !target.PresentationEnabled || _lifeCue?.IsPresenting == true || GetTree().Paused
                    || _runtimeBridge is not { SessionIdentity: { } session } bridge
                    || !ReferenceEquals(session, _televisionSession)
                    || bridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None) return;
                SetPower(!powered);
                UiFoley.PlayWorld(this, remote.GlobalPosition, "ui_click", -24f, 2.8f, 1f);
            };
        }
        RefreshBabaiTelevision();

        void Toggle()
        {
            if (!CanPress() || _runtimeBridge is not { SessionIdentity: { } session } bridge
                || !ReferenceEquals(session, _televisionSession)
                || bridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None) return;
            SetPower(!powered);
            UiFoley.PlayWorld(this, button.GlobalPosition, "ui_click", -20f, 3.8f, 1f);
        }

        void SetPower(bool on)
        {
            powered = on;
            target.Prompt = on ? "Выключить телевизор" : "Включить телевизор";
            button.Position = released + Vector3.Forward * (on ? .005f : 0);
            lamp.AlbedoColor = lamp.Emission = new Color(on ? "95d676" : "b54332");
            lamp.EmissionEnergyMultiplier = on ? 1.2f : .52f;
            glass.EmissionEnergyMultiplier = on ? .78f : 0;
            status.Visible = on;
        }
    }

    private static Node3D DressSofaRemote(Node3D room, Vector3 contact)
    {
        var remote = new Node3D { Name = "TvRemote", Position = contact, RotationDegrees = new(0,51,0) };
        room.AddChild(remote);
        var shell = PainterlyMaterialLibrary.ForColor("343437","plastic_abs",sheltered:true);
        var pad = PainterlyMaterialLibrary.ForColor("99978a","rubber",sheltered:true);
        var red = PainterlyMaterialLibrary.ForColor("9e4034","rubber",sheltered:true);
        RuralPropGeometry.Block(remote,"Case",new(.054f,.022f,.178f),new(0,.010f,0),shell,.007f);
        RuralPropGeometry.Block(remote,"Standby",new(.013f,.004f,.010f),new(-.014f,.022f,-.069f),red,.001f);
        using var keys = new SurfaceTool();
        keys.Begin(Mesh.PrimitiveType.Triangles);
        var button = RuralPropGeometry.ChamferBox(new(.010f,.004f,.008f),.001f);
        for (int column=-1; column<=1; column++)
        for (int row=0; row<6; row++)
        {
            if (column == 0 && row >= 4) continue;
            var z = -.047f + .016f*row + (row >= 4 ? .018f : 0f);
            keys.AppendFrom(button,0,new(Basis.Identity,new(column*.014f,.022f,z)));
        }
        RuralPropGeometry.Part(remote,"NumberAndVolumeKeys",keys.Commit(),Vector3.Zero,pad).VisibilityRangeEnd = 8f;
        return remote;
    }

    private void RefreshBabaiTelevision()
    {
        if (_televisionPower is not { } target || !IsInstanceValid(target)) return;
        var bridge = _runtimeBridge;
        var home = BabaiWindowsActive && bridge is { SessionIdentity: not null, IsPhotoWorldPresentationDeferred: false }
            && (!bridge.IsPhotoWorldsCampaign || bridge.ActiveSceneId == "urman.fullgame:scene/pw-home");
        var session = bridge?.ProjectionSessionIdentity;
        // Switching or loading a game never powers up a set on the other side.
        if (!home || !ReferenceEquals(_televisionSession, session)) _televisionStandby?.Invoke();
        _televisionSession = session;
        target.SetPresentationEnabled(home);
    }

    private static void DressBabaiTelevision(Node3D set)
    {
        static SurfaceTool Batch()
        {
            var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            return tool;
        }
        static void Board(SurfaceTool tool, Vector3 size, Vector3 at, float edge = .003f) =>
            tool.AppendFrom(RuralPropGeometry.ChamferBox(size, edge), 0, new Transform3D(Basis.Identity, at));
        using var walnut = Batch();
        using var edging = Batch();
        using var graphite = Batch();
        using var silver = Batch();
        using var slots = Batch();
        void Slot(Vector3 size, Vector3 at) => slots.AppendFrom(RuralPropGeometry.Box(size), 0, new Transform3D(Basis.Identity, at));
        void Finish(SurfaceTool layer, string name, string color, string material)
        {
            RuralPropGeometry.Part(set, name, layer.Commit(), Vector3.Zero,
                PainterlyMaterialLibrary.ForColor(color, material, sheltered: true));
        }

        // A veneered cabinet with an open shelf above two framed doors. The
        // side boards carry the top down to the plinth and the four feet.
        Board(walnut, new(.84f, .042f, .50f), new(0, .863f, 0), .006f);
        Board(walnut, new(.81f, .040f, .468f), new(0, .094f, 0));
        Board(walnut, new(.728f, .026f, .432f), new(0, .584f, 0));
        Board(edging, new(.728f, .728f, .015f), new(0, .478f, -.224f));
        Board(edging, new(.81f, .009f, .477f), new(0, .838f, 0));
        Board(edging, new(.805f, .012f, .464f), new(0, .08f, 0));
        foreach (var side in new[] { -1, 1 })
        {
            foreach (var end in new[] { -1, 1 })
                Board(edging, new(.088f, .074f, .088f), new(side * .329f, .037f, end * .168f), .008f);
            Board(walnut, new(.034f, .728f, .452f), new(side * .381f, .478f, 0));
            Board(walnut, new(.376f, .446f, .021f), new(side * .19f, .342f, .227f));
            Board(edging, new(.324f, .393f, .006f), new(side * .19f, .342f, .239f), .0015f);
            Board(walnut, new(.303f, .371f, .007f), new(side * .19f, .342f, .243f), .002f);
            foreach (var h in new[] { .406f, .488f })
                Board(silver, new(.009f, .009f, .023f), new(side * .053f, h, .256f));
            Board(silver, new(.011f, .096f, .012f), new(side * .053f, .447f, .269f));

            // Rubber runners support a deep, tapered cabinet. The grille
            // openings and the smaller heat vents are one dark mesh.
            Board(graphite, new(.094f, .033f, .332f), new(side * .217f, .9005f, .017f));
            Board(graphite, new(.066f, .424f, .008f), new(side * .338f, 1.186f, .194f));
            for (var i = 0; i < 44; i++)
                Slot(new(.052f, .004f, .002f), new(side * .338f, .992f + i * .009f, .1985f));
            for (var i = 0; i < 16; i++)
                Slot(new(.005f, .002f, .064f), new(side * (.028f + i * .014f), 1.4395f, .117f));
        }
        Board(graphite, new(.633f, .021f, .315f), new(0, .9275f, .009f), .006f);
        var casing = PainterlyMaterialLibrary.ForColor("3b3d3c", "plastic_abs", sheltered: true);
        RuralPropGeometry.Part(set, "TubeHousing", BabaiTelevisionHousing(), new(0, 1.174f, -.078f), casing);
        RuralPropGeometry.Block(set, "SilverFascia", new(.778f, .522f, .162f), new(0, 1.178f, .110f),
            PainterlyMaterialLibrary.ForColor("a4a59e", "plastic_abs", sheltered: true), .024f);
        RuralPropGeometry.Part(set, "InnerBezel", RuralPropGeometry.BowedPanel(.584f, .442f, .028f, .045f, -.011f),
            new(0, 1.191f, .205f), casing);
        Board(graphite, new(.324f, .026f, .012f), new(0, .948f, .196f));
        Board(graphite, new(.046f, .021f, .011f), new(.19f, .948f, .195f));
        for (var i = 0; i < 6; i++)
            Board(silver, new(.029f, .012f, .008f), new((i - 2.5f) * .046f, .948f, .205f), .002f);
        Finish(walnut, "WalnutStand", "805337", "wood_furniture_interior");
        Finish(edging, "SmokedOakMoulding", "4c3326", "wood_furniture_interior");
        Finish(graphite, "SpeakersAndControlStrip", "535650", "plastic_abs");
        Finish(silver, "BrushedPullsAndKeys", "c0bdb0", "metal");
        Finish(slots, "Louvres", "1f2424", "plastic_abs");
    }

    private static ArrayMesh BabaiTelevisionHousing()
    {
        // Taper only a local copy. BevelBox is shared by other furniture.
        const float depth = .316f;
        using var arrays = RuralPropGeometry.BevelBox(new(.756f, .506f, depth), .025f).SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        for (var i = 0; i < vertices.Length; i++)
        {
            var p = vertices[i];
            var n = normals[i];
            var t = p.Z / depth + .5f;
            var sx = .53f + .47f * t;
            var sy = .64f + .36f * t;
            vertices[i] = new(p.X * sx, p.Y * sy, p.Z);
            var tilt = (n.X * p.X * .47f / sx + n.Y * p.Y * .36f / sy) / depth;
            normals[i] = new Vector3(n.X / sx, n.Y / sy, n.Z - tilt).Normalized();
        }
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        var housing = new ArrayMesh();
        housing.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return housing;
    }
}
