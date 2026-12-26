using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class MilashMarket
{
    // Local +Z faces the street. The two leaves run behind the fixed sidelights.
    private const float ShellDoorHalf = 1.075f;
    private const float ShellDoorTrack = 4.525f;
    private readonly AnimatableBody3D[] _shellLeaves = new AnimatableBody3D[2];
    private Area3D _shellBeam = null!;
    private float _shellTravel;
    private float _shellHold;
    private ShaderMaterial _fieldTile = null!, _borderTile = null!;
    private bool? _shopNight;

    private ShaderMaterial ShopSurface(string name)
    {
        var material = new ShaderMaterial {
            Shader = GD.Load<Shader>($"res://assets/materials/act1/milash_{name}.gdshader")
        };
        material.SetShaderParameter("world_to_shop", GlobalTransform.AffineInverse());
        return material;
    }

    private void UpdateShopLight()
    {
        bool night = VillageSeason.IsNight(_bridge?.CurrentZoneId == "kara_urman_night");
        if (_shopNight == night) return;
        _shopNight = night;
        _fieldTile.SetShaderParameter("daylight", night ? 0f : 1f);
        _borderTile.SetShaderParameter("daylight", night ? 0f : 1f);
    }

    // One instance buffer per material and shape. All dimensions below are metres.
    private sealed class ShellBatch
    {
        private readonly BoxMesh _box = new() { Size = Vector3.One };
        private readonly CylinderMesh _rod = new() { Height = 1, BottomRadius = 1, TopRadius = 1, RadialSegments = 12, Rings = 1 };
        private readonly SphereMesh _bead = new() { Radius = 1, Height = 2, RadialSegments = 16, Rings = 8 };
        private readonly Dictionary<(Material Finish, Mesh Shape), List<Transform3D>> _groups = new();

        private void Add(Material finish, Mesh shape, Vector3 at, Vector3 size, Basis rotation)
        {
            if (!_groups.TryGetValue((finish, shape), out var pieces))
                _groups[(finish, shape)] = pieces = new();
            pieces.Add(new Transform3D(rotation * Basis.FromScale(size), at));
        }

        internal void Box(Material finish, Vector3 at, Vector3 size, float roll = 0, float pitch = 0)
            => Add(finish, _box, at, size, Basis.FromEuler(new Vector3(pitch, 0, roll)));

        internal void Bead(Material finish, Vector3 at, Vector3 radii, float roll = 0)
            => Add(finish, _bead, at, radii, new Basis(Vector3.Back, roll));

        internal void Rod(Material finish, Vector3 a, Vector3 b, float radius)
        {
            var delta = b - a;
            var y = delta.Normalized();
            var x = y.Cross(Mathf.Abs(y.Z) < .96f ? Vector3.Back : Vector3.Right).Normalized();
            Add(finish, _rod, (a + b) * .5f, new(radius, delta.Length(), radius), new Basis(x, y, x.Cross(y)));
        }

        internal void Mount(Node3D owner, string name, bool shadow = false)
        {
            int index = 0;
            foreach (var (key, pieces) in _groups)
            {
                var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = key.Shape, InstanceCount = pieces.Count };
                for (int i = 0; i < pieces.Count; i++) batch.SetInstanceTransform(i, pieces[i]);
                owner.AddChild(new MultiMeshInstance3D { Name = name + ++index, Multimesh = batch,
                    MaterialOverride = key.Finish, CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On
                        : GeometryInstance3D.ShadowCastingSetting.Off });
            }
        }
    }

    private static StandardMaterial3D ShellGlow(string color, float power) => new()
    {
        AlbedoColor = new Color(color), EmissionEnabled = true, Emission = new Color(color),
        EmissionEnergyMultiplier = power, Roughness = .28f
    };

    private void ShellLight(string name, Vector3 at, string color, float energy, float range)
        => AddChild(new OmniLight3D
        {
            Name = name, Position = at, LightColor = new Color(color), LightEnergy = energy, OmniRange = range,
            LightSize = .24f, LightSpecular = .24f, ShadowEnabled = false,
            DistanceFadeEnabled = true, DistanceFadeBegin = 17f, DistanceFadeLength = 9f
        });

    private static void ShellContact(CollisionObject3D owner, string name, Vector3 at, Vector3 size)
        => owner.AddChild(new CollisionShape3D { Name = name + "Contact", Position = at, Shape = new BoxShape3D { Size = size } });

    private static void ShellPanel(Node3D owner, string name, Vector3 at, Vector3 size, Material finish, bool shadow = true)
        => owner.AddChild(new MeshInstance3D
        {
            Name = name, Position = at, Mesh = new BoxMesh { Size = size }, MaterialOverride = finish,
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
        });

    private sealed record ShellParts(StaticBody3D Wall, ShellBatch Trim, Material Glass,
        Material Green, Material Ivory, Material Zinc);

    private IEnumerable<Action> BuildShellJobs()
    {
        // Both builders execute each action before advancing. Keep the loaded
        // finishes and one ordered trim batch only for the life of this build.
        ShellParts shell = null!;
        void Walls() => shell = BuildShell();
        void Windows() => ShellWindows(shell.Wall, shell.Trim, shell.Glass, shell.Zinc);
        void WindowPrints() => ShellWindowPrints(shell.Trim);
        void Entry() => ShellEntry(shell.Trim, shell.Glass, shell.Green, shell.Zinc);
        void Roof() => ShellRoof(shell.Green, shell.Ivory, shell.Zinc);
        void Floor() => ShellFinishes(shell.Trim, shell.Green, shell.Ivory);
        void Ceiling() => ShellCeiling(shell.Trim, shell.Ivory);
        void Details() => VillageDetails(shell.Trim, shell.Green, shell.Ivory, shell.Zinc);
        void MountTrim() => shell.Trim.Mount(this, "MarketTrim");

        yield return Walls;
        yield return Windows;
        yield return WindowPrints;
        yield return Entry;
        yield return Roof;
        yield return Floor;
        yield return Ceiling;
        yield return Details;
        yield return MountTrim;
        yield return ShellSign;
    }

    private ShellParts BuildShell()
    {
        var wall = new StaticBody3D { Name = "MarketWalls", CollisionLayer = 2, CollisionMask = 0 };
        var floor = new StaticBody3D { Name = "MarketFloor", CollisionLayer = 2, CollisionMask = 0 };
        floor.SetMeta("footstepSurface", "interior_floor");
        AddChild(wall);
        AddChild(floor);
        ShellContact(floor, "Slab", new(0, -.375f, 0), new(8.7f, .75f, 9.3f));
        ShellPanel(this, "Plinth", new(0, -.382f, 0), new(8.7f, .736f, 9.3f), RuralPropMaterials.Surface("concrete", "948a77"));
        var plaster = ShopSurface("plaster");
        plaster.SetShaderParameter("lime", GD.Load<Texture2D>("res://assets/textures/painterly/aged_plaster_v3_albedo.png"));
        var green = RuralPropMaterials.Surface("steel", "215747");
        var ivory = RuralPropMaterials.Surface("steel", "f9eccd");
        var zinc = RuralPropMaterials.Surface("zinc", "d7dad5");
        var glass = ShopSurface("glass");
        glass.SetShaderParameter("winter_frontage", Winter);
        void Solid(string name, Vector3 at, Vector3 size)
        {
            ShellPanel(this, name, at, size, plaster);
            ShellContact(wall, name, at, size);
            // Use only opaque wall segments. Leave every window, the sliding
            // entrance and the breakable pane open to the visibility system.
            AddChild(new OccluderInstance3D {
                Name = name + "Occlusion", Position = at,
                Occluder = new BoxOccluder3D { Size = size - Vector3.One * .025f }
            });
        }

        Solid("BackWall", new(0, 1.625f, -4.57f), new(8.7f, 3.25f, .16f));
        Solid("EastWall", new(4.27f, 1.625f, 0), new(.16f, 3.25f, 8.98f));
        // The small return window lights the cart bay without cutting through the bakery.
        Solid("WestWall", new(-4.27f, 1.625f, -1.02f), new(.16f, 3.25f, 6.94f));
        Solid("WestCorner", new(-4.27f, 1.625f, 4.32f), new(.16f, 3.25f, .34f));
        Solid("WestSill", new(-4.27f, .365f, 3.30f), new(.16f, .73f, 1.7f));
        Solid("WestLintel", new(-4.27f, 2.825f, 3.30f), new(.16f, .85f, 1.7f));
        Solid("FrontAddressPier", new(3.50f, 1.625f, 4.57f), new(1.70f, 3.25f, .16f));
        Solid("FrontCorner", new(-4.20f, 1.625f, 4.57f), new(.30f, 3.25f, .16f));
        Solid("WindowSill", new(-3.35f, .365f, 4.57f), new(1.4f, .73f, .16f));
        Solid("FrontLintel", new(-.70f, 2.825f, 4.57f), new(6.7f, .85f, .16f));
        ShellPanel(this, "CeilingSlab", new(0, 3.355f, 0), new(8.7f, .17f, 9.3f), plaster);
        AddChild(new OccluderInstance3D {
            Name = "SlabOcclusion", Position = new(0,3.355f,0),
            Occluder = new BoxOccluder3D { Size = new(8.66f,.14f,9.26f) }
        });
        ShellContact(wall, "Ceiling", new(0, 3.345f, 0), new(8.7f, .19f, 9.3f));

        return new ShellParts(wall, new ShellBatch(), glass, green, ivory, zinc);
    }

    private void ShellWindows(StaticBody3D wall, ShellBatch trim, Material glass, Material zinc)
    {
        var timber = PainterlyMaterialLibrary.ForColor("4e796b", "wood_painted_trim");
        var beading = PainterlyMaterialLibrary.ForColor("d4cba7", "wood_painted_trim");
        void Window(string name, float x, float width, float bottom, bool side = false, bool display = false)
        {
            Vector3 At(float along, float y, float outwards = 0) => side
                ? new(-4.299f - outwards, y, along) : new(along, y, 4.608f + outwards);
            Vector3 Size(float w, float h, float d) => side ? new(d, h, w) : new(w, h, d);
            var height = 2.40f - bottom;
            var centre = At(x, bottom + height * .5f);
            if (display)
            {
                // Only the large pane below the transom can break. Its fixed frame
                // and the upper light remain supported and keep their contacts.
                const float bar = 2.025f, top = bar - .0225f;
                var sill = bottom + .08f;
                var upper = At(x, (top + 2.40f) * .5f);
                ShellPanel(this, name + "Transom", upper, Size(width, 2.40f - top, .018f), glass, false);
                ShellContact(wall, name + "Transom", upper, Size(width, 2.40f - top, .052f));
                ShellContact(wall, name + "Sill", At(x, bottom + .04f), Size(width, .08f, .074f));
                foreach (int s in new[] { -1, 1 })
                    ShellContact(wall, name + "Jamb" + s, At(x + s * (width * .5f - .031f), (top + sill) * .5f),
                        Size(.062f, top - sill, .074f));
                BuildDisplayGlass(At(x, (top + sill) * .5f), new(width - .124f, top - sill));
            }
            else
            {
                ShellPanel(this, name, centre, Size(width, height, .018f), glass, false);
                ShellContact(wall, name, centre, Size(width, height, .052f));
            }
            // The original painted timber surround and glazing stops stay in
            // front of the new door track. Keep the rear edge at z=4.571.
            foreach (int sign in new[] { -1, 1 })
            {
                trim.Box(timber, At(x + sign * (width * .5f - .031f), centre.Y), Size(.062f, height, .074f));
                trim.Box(timber, At(x, centre.Y + sign * (height * .5f - .04f)), Size(width - .124f, .08f, .074f));
                trim.Box(beading, At(x + sign * (width * .5f - .059f), centre.Y, .024f),
                    Size(.021f, height - .143f, .035f));
                trim.Box(beading, At(x, centre.Y + sign * (height * .5f - .078f), .024f),
                    Size(width - .139f, .021f, .035f));
            }
            trim.Box(timber, At(x, 2.025f), Size(width - .124f, .045f, .056f));
            trim.Box(beading, At(x, 2.025f, .029f), Size(width - .139f, .018f, .015f));
            if (bottom == 0) return;
            if (!display) trim.Box(timber, centre, Size(.044f, height - .16f, .055f));
            trim.Box(zinc, At(x, bottom - .025f, .059f), Size(width + .05f, .047f, .18f));
            if (Winter) trim.Box(PainterlyMaterialLibrary.ForColor("e5eaec", "snow_roof"),
                At(x, bottom + .018f, .091f), Size(width, .04f, .105f));
        }
        Window("ReturnGlazing", 3.30f, 1.70f, .73f, true);
        Window("DisplayGlazing", -3.35f, 1.40f, .73f, display: true);
        Window("WestSidelight", -1.8625f, 1.575f, 0);
        Window("EastSidelight", 1.8625f, 1.575f, 0);
    }

    private void ShellFinishes(ShellBatch trim, Material green, Material ivory)
    {
        // Separate tile pieces have 3 mm joints. Both inlaid stripes and field are flush with y=0.
        var tile = _fieldTile = ShopSurface("tile");
        var accent = _borderTile = ShopSurface("tile");
        accent.SetShaderParameter("border", true);
        UpdateShopLight();
        var grout = TillFinish("514e47", .93f);
        trim.Box(grout, new(0, -.009f, 0), new(8.39f, .010f, 9.30f));
        const float dx = 8.38f / 16, dz = 9.14f / 18;
        for (int i = 0; i < 16; i++)
        for (int j = 0; j < 18; j++)
        {
            var x = (i - 7.5f) * dx;
            var z = -4.49f + (j + .5f) * dz;
            bool stripe = j is >= 2 and <= 14 && i is 2 or 6 or 9 or 13;
            var side = Math.Sign(x);
            trim.Box(tile, new(x + (stripe ? side * .045f : 0), -.002f, z),
                new(dx - (stripe ? .093f : .003f), .004f, dz - .003f));
            if (stripe) trim.Box(accent, new(x - side * (dx - .09f) * .5f, -.002f, z),
                new(.086f, .004f, dz - .003f));
        }
        foreach (var s in new[] { -1, 1 })
        {
            trim.Box(green, new(s * 4.18f, .059f, 0), new(.02f, .118f, 8.98f));
            trim.Box(ivory, new(s * 4.175f, 3.20f, 0), new(.03f, .10f, 8.98f));
            trim.Box(ivory, new(0, 3.20f, s * 4.475f), new(8.38f, .10f, .03f));
        }
        trim.Box(green, new(0, .059f, -4.48f), new(8.38f, .118f, .02f));
    }

    private void ShellCeiling(ShellBatch trim, Material ivory)
    {
        // A 14 by 15 suspended grid. Twelve recessed louvred luminaires share four light sources.
        var panel = ShopSurface("ceiling");
        var rail = TillFinish("777c75", .53f, .25f);
        var tube = ShellGlow("fff4db", 3.2f);
        for (int x = 0; x < 14; x++)
        for (int z = 0; z < 15; z++)
        {
            var at = new Vector3((x - 6.5f) * .6f, 3.26f, (z - 7) * .6f);
            var light = x is 2 or 6 or 11 && z is 2 or 5 or 9 or 12;
            trim.Box(light ? rail : panel, at, new(.582f, .02f, .582f));
            if (!light) continue;
            foreach (float offset in new[] { -.18f, 0, .18f })
                trim.Box(tube, at + new Vector3(offset, -.016f, 0), new(.157f, .012f, .552f));
            for (int slat = -3; slat <= 3; slat++)
                trim.Box(ivory, at + new Vector3(0, -.029f, slat * .084f), new(.56f, .014f, .012f));
        }
        for (int i = 1; i < 14; i++)
            trim.Box(rail, new((i - 7) * .6f, 3.255f, 0), new(.018f, .014f, 8.98f));
        for (int j = 1; j < 15; j++)
            trim.Box(rail, new(0, 3.256f, (j - 7.5f) * .6f), new(8.38f, .014f, .018f));
        foreach (int i in new[] { -1, 1 })
        foreach (int j in new[] { -1, 1 })
            ShellLight($"Fluorescent{i}_{j}", new(i * 2.70f, 2.96f, j * 1.2f),
                i < 0 ? "ffdda6" : "fff2cf", 1.18f, 3.85f);
    }

    private void ShellRoof(Material green, Material ivory, Material zinc)
    {
        var exterior = new ShellBatch();
        var roof = RuralPropMaterials.Surface("steel", "325c4d");
        var snow = PainterlyMaterialLibrary.ForColor("e5eaec", "snow_roof");
        var fascia = RuralPropMaterials.Surface("enamel", "783335");
        // The ridge runs into the lot, with the two gables built up from vertical, folded sheet.
        const float ridge = 4.82f, pitch = .33f, run = 4.59f;
        var angle = Mathf.Atan(pitch);
        var slope = run / Mathf.Cos(angle);
        foreach (int s in new[] { -1, 1 })
        {
            float roll = -s * angle;
            var centre = new Vector3(s * run * .5f, ridge - run * pitch * .5f, 0);
            Vector3 normal = new(s * Mathf.Sin(angle), Mathf.Cos(angle), 0);
            exterior.Box(roof, centre, new(slope + .04f, .115f, 9.81f), roll);
            for (int i = -10; i <= 10; i++)
                exterior.Box(green, centre + normal * .067f + Vector3.Back * (i * .465f),
                    new(slope, .026f, .024f), roll);
            if (Winter) exterior.Box(snow, centre + normal * .117f, new(slope + .02f, .12f, 9.82f), roll);
            foreach (int gable in new[] { -1, 1 })
            {
                exterior.Box(roof, centre + Vector3.Back * (gable * 4.916f), new(slope + .04f, .166f, .043f), roll);
                exterior.Box(ivory, centre + Vector3.Back * (gable * 4.94f) - normal * .036f,
                    new(slope + .02f, .042f, .012f), roll);
            }
            for (int i = -36; i <= 36; i++)
            {
                float x = i * .119f, height = ridge - .016f - Mathf.Abs(x) * pitch - 3.24f;
                exterior.Box(ivory, new(x, 3.24f + height * .5f, s * 4.585f), new(.119f, height, .138f));
                exterior.Box(ivory, new(x + .055f, 3.24f + height * .5f, s * 4.66f), new(.013f, height, .015f));
            }
            // Folded corners and rainwater channels run down each eave, draining at the rear.
            exterior.Box(green, new(s * 4.338f, 1.67f, 4.643f), new(.114f, 3.36f, .078f));
            exterior.Box(green, new(s * 4.34f, 1.67f, -4.64f), new(.10f, 3.36f, .075f));
            exterior.Box(green, new(s * 4.48f, 3.225f, 0), new(.29f, .16f, 9.8f));
            exterior.Rod(zinc, new(s * 4.60f, 3.27f, -4.89f), new(s * 4.60f, 3.27f, 4.89f), .065f);
            var drop = new Vector3(s * 4.42f, 0, -4.22f);
            exterior.Rod(zinc, drop + Vector3.Up * .18f, drop + Vector3.Up * 2.95f, .049f);
            exterior.Rod(zinc, drop + Vector3.Up * 2.93f, new(s * 4.6f, 3.24f, -4.22f), .049f);
            exterior.Rod(zinc, drop + Vector3.Up * .2f, drop + new Vector3(0, .065f, -.2f), .049f);
            for (int j = 0; j < 3; j++)
                exterior.Box(green, drop + Vector3.Up * (.38f + j * 1.14f), new(.15f, .042f, .11f));
            exterior.Box(green, new(s * 4.361f, .14f, 0), new(.024f, .28f, 9.3f));
            exterior.Box(green, new(s * 3.5f, .14f, 4.666f), new(1.70f, .28f, .032f));
            // Two triangular wall brackets leave the ramp free of posts.
            exterior.Box(green, new(s * 2.72f, 2.266f, 4.68f), new(.09f, .64f, .06f));
            exterior.Rod(green, new(s * 2.72f, 1.96f, 4.70f), new(s * 2.72f, 2.49f, 5.67f), .035f);
        }
        exterior.Rod(Winter ? snow : roof, new(0, ridge + (Winter ? .14f : .035f), -4.94f),
            new(0, ridge + (Winter ? .14f : .035f), 4.94f), .096f);
        exterior.Box(green, new(0, 2.56f, 5.27f), new(5.82f, .126f, 1.31f), pitch: .046f);
        exterior.Box(fascia, new(0, 2.53f, 5.928f), new(5.86f, .149f, .04f));
        exterior.Box(ivory, new(0, 2.49f, 5.951f), new(5.84f, .019f, .01f));
        if (Winter) exterior.Box(snow, new(0, 2.666f, 5.27f), new(5.83f, .087f, 1.31f), pitch: .046f);
        var lamps = ShellGlow("ffedc8", 1.08f);
        foreach (int side in new[] { -1, 1 })
        {
            float x = side*1.27f;
            exterior.Box(zinc, new(x,2.453f,5.39f), new(1.21f,.071f,.17f));
            exterior.Box(lamps, new(x,2.402f,5.39f), new(1.12f,.038f,.133f));
            AddChild(new SpotLight3D {
                Name=side<0 ? "PorchLeft" : "PorchRight",
                Position=new(x,2.37f,5.39f), RotationDegrees=new(-94,0,0),
                LightColor=new Color("ffe6be"), LightEnergy=.78f, LightSpecular=0,
                LightVolumetricFogEnergy=0, SpotRange=3.85f, SpotAngle=54f,
                SpotAngleAttenuation=1.35f, ShadowEnabled=false,
                DistanceFadeEnabled=true, DistanceFadeBegin=17f, DistanceFadeLength=9f });
        }
        exterior.Mount(this, "StandingSeam", shadow: true);
    }

    private void ShellEntry(ShellBatch trim, Material glass, Material green, Material zinc)
    {
        var rubber = RuralPropMaterials.Surface("rubber", "282e2e");
        var aluminium = new StandardMaterial3D { AlbedoColor = new("f4f6f5"), Metallic = .17f, Roughness = .24f };
        ShellDoorDrive(trim, aluminium, rubber, zinc);
        trim.Box(zinc, new(0, .003f, ShellDoorTrack), new(4.45f, .006f, .072f));
        // Flush rubber runners on the indoor side of the track.
        trim.Box(rubber, new(0, .003f, 3.83f), new(2.22f, .006f, 1.20f));
        for (int i = 0; i < 36; i++)
            trim.Box(green, new(0, .007f, 3.27f + i * .032f), new(2.15f, .002f, .011f));
        var amber = ShellGlow("ffca28", .12f);
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1;
            var leaf = new AnimatableBody3D
            {
                Name = i == 0 ? "SlidingLeft" : "SlidingRight", CollisionLayer = 2, CollisionMask = 0,
                SyncToPhysics = false, Position = new(side * ShellDoorHalf * .5f, 0, ShellDoorTrack)
            };
            AddChild(leaf);
            _shellLeaves[i] = leaf;
            ShellContact(leaf, "Door", new(0, 1.145f, 0), new(ShellDoorHalf, 2.266f, .052f));
            ShellPanel(leaf, "Glass", new(0, 1.145f, 0), new(ShellDoorHalf - .09f, 2.11f, .014f), glass, false);
            var frame = new ShellBatch();
            foreach (var s in new[] { -1, 1 })
            {
                frame.Box(aluminium, new(s * (ShellDoorHalf * .5f - .026f), 1.145f, 0), new(.052f, 2.266f, .052f));
                frame.Box(aluminium, new(0, 1.145f + s * 1.083f, 0), new(ShellDoorHalf - .104f, .10f, .052f));
                frame.Box(rubber, new(s * (ShellDoorHalf * .5f - .055f), 1.145f, 0), new(.006f, 2.066f, .026f));
                frame.Box(rubber, new(0, 1.145f + s * 1.030f, 0), new(ShellDoorHalf - .116f, .006f, .026f));
                frame.Box(zinc, new(0, .155f, s * .013f), new(ShellDoorHalf - .116f, .086f, .010f));
                ShellDoorStickers(frame, side, s, aluminium, rubber, amber);
            }
            frame.Mount(leaf, "DoorFrame");
        }

        // A trolley or dropped object in the doorway keeps the leaves apart.
        _shellBeam = new Area3D { Name = "DoorSafetyBeam", CollisionMask = 3, CollisionLayer = 0,
            Monitoring = true, Monitorable = false };
        AddChild(_shellBeam);
        ShellContact(_shellBeam, "Presence", new(0, 1.14f, ShellDoorTrack), new(2.02f, 2.12f, .86f));
    }

    private static bool AtShellEntrance(Vector3 localPlayer)
    {
        // Detect a diagonal arrival at the apron, and keep the opening clear
        // for the basket ahead of a customer leaving the shop.
        var dz = localPlayer.Z - ShellDoorTrack;
        return localPlayer.Y is > -1.45f and < 2.35f && dz is > -2.45f and < 2.96f
            && Mathf.Abs(localPlayer.X) < (Mathf.Abs(dz) < 1.1f ? 2.29f : 1.85f);
    }

    internal void RestoreAutomaticEntrance(Vector3 feet)
    {
        if (!AtShellEntrance(ToLocal(feet))) return;
        _shellHold = 1.65f;
        _shellTravel = 1f;
        ApplyShellTravel();
    }

    private void TickShell(double delta, Vector3 localPlayer)
    {
        TickEntranceBell(localPlayer, (float)delta);
        bool approach = AtShellEntrance(localPlayer);
        if (_heldTrolley is { } cart)
        {
            var p = cart.Body.Position;
            approach |= Mathf.Abs(p.X) < 1.64f && Mathf.Abs(p.Z - ShellDoorTrack) < 2.2f;
        }
        if (approach) _shellHold = 1.65f;
        else _shellHold = Mathf.Max(0, _shellHold - (float)delta);
        if (_shellTravel == 0 && _shellHold == 0) return;
        if (_shellHold == 0)
            foreach (var body in _shellBeam.GetOverlappingBodies())
                if (body != _shellLeaves[0] && body != _shellLeaves[1])
                {
                    _shellHold = .45f;
                    break;
                }
        var previous = _shellTravel;
        _shellTravel = Mathf.MoveToward(_shellTravel, _shellHold > 0 ? 1f : 0f, (float)delta * (_shellHold > 0 ? 2.85f : .91f));
        if (_shellTravel == previous) return;
        ApplyShellTravel();
    }

    private void ApplyShellTravel()
    {
        float offset = ShellDoorHalf * .5f + 1.105f * _shellTravel * _shellTravel * (3 - 2 * _shellTravel);
        _shellLeaves[0].Position = new(-offset, 0, ShellDoorTrack);
        _shellLeaves[1].Position = new(offset, 0, ShellDoorTrack);
    }
}
