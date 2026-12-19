using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Interiors of the two enterable square buildings (design:
    // docs/production/act1_square_interiors_design_2026-09-29.md). The shell is
    // hollow: real wall thickness, real window and door openings, floors and
    // ceilings with collision. Presentation and physics only - no runtime state.

    private sealed record Opening(float X, float Sill, float Width, float Height, bool Door = false, bool Boarded = false, bool Lit = false);

    private static Material Mat(string color, string surface = "") => PainterlyMaterialLibrary.ForColor(color, surface, sheltered: true);

    // Both sides of the actual pane have faces. Draw just the near face
    // so the view from the hall and the street sees one layer of glass.
    private static readonly Material SquareGlass = new ShaderMaterial {
        Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_back, depth_draw_never, specular_schlick_ggx;
            float grain(vec2 cell) {
                vec3 p = fract(cell.xyx * vec3(0.1031,0.1030,0.0973));
                p += dot(p,p.yzx+33.33);
                return fract((p.x+p.y)*p.z);
            }
            void fragment() {
                vec2 edge = clamp(min(UV,1.0-UV),vec2(0.0),vec2(0.5));
                float streak = grain(vec2(floor(UV.x*161.0),2.0));
                float speck = grain(floor(UV*497.0));
                float putty = exp2(-min(edge.x,edge.y)*56.0);
                float deposit = putty*(0.49+0.29*streak+0.22*speck);
                float graze = pow(1.0-clamp(dot(NORMAL,VIEW),0.0,1.0),3.0);
                ALBEDO = mix(vec3(0.021,0.065,0.09),vec3(0.42,0.45,0.39),deposit);
                SPECULAR = 0.64;
                ROUGHNESS = 0.11+0.38*deposit;
                ALPHA = 0.16+0.32*graze+0.37*deposit;
            }
            """ }
    };

    // A box with collision, placed in `parent` space.
    private static MeshInstance3D SBox(Node3D parent, StaticBody3D? body, string name, Vector3 size, Vector3 at, Material material,
        Vector3? rotation = null, bool shadow = true)
    {
        // The imported flags, keyboard and bellows are integral to their parent meshes.
        bool integrated = parent.Name == "HouseOfCulture" &&
            ((name.StartsWith("FlagBand", StringComparison.Ordinal) && size.X == .9f)
             || (name == "PianoKeys" && size.X == 1.3f) || (name == "AccordionBellows" && size.X == .3f));
        var prop = CivicPropLibrary.Fit(parent, name, ref size, ref at, ref rotation);
        var mesh = new MeshInstance3D
        {
            // The glass edge falloff needs face UVs in [0,1]. Chamfered
            // meshes have signed metric UVs, which overflowed exp2 at night.
            Name = name, Mesh = integrated ? null : prop ?? RuralPropGeometry.InteriorBox(size,
                ReferenceEquals(material, SquareGlass) ? "glass" : material.GetMeta("surface", "").AsString()),
            Position = at, MaterialOverride = prop is null ? material : null,
            RotationDegrees = rotation ?? Vector3.Zero,
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(mesh);
        body?.AddChild(new CollisionShape3D { Name = name + "Shape", Position = at, RotationDegrees = rotation ?? Vector3.Zero, Shape = new BoxShape3D { Size = size } });
        return mesh;
    }

    private static readonly string[] SquareShellWallNames = ["FrontWall", "BackWall", "EastWall", "WestWall"];
    private static readonly string[] SquareShellRoofNames = ["RoofFront", "RoofBack", "GableLeft", "GableRight"];

    /// <summary>
    /// Builds camera occlusion from the three enterable square shells' actual
    /// wall segments and pitched roof pieces. SWall already leaves real holes
    /// for doors and windows; transparent glazing and moving door hinges are
    /// deliberately not turned into occluders.
    /// </summary>
    private static void AttachSquareShellOccluder(Node3D building)
    {
        if (building.GetNodeOrNull<OccluderInstance3D>("SquareShellOccluder") is not null) return;

        var points = new List<Vector3>();
        var includedWalls = 0;
        var includedRoofPieces = 0;
        foreach (var name in SquareShellWallNames.Concat(SquareShellRoofNames))
        {
            var root = building.GetNodeOrNull<Node3D>(name);
            if (root is null) continue;
            var isRoof = SquareShellRoofNames.Contains(name, StringComparer.Ordinal);
            var meshes = root.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().ToList();
            if (root is MeshInstance3D rootMesh && !meshes.Contains(rootMesh)) meshes.Insert(0, rootMesh);
            foreach (var mesh in meshes)
            {
                var meshName = mesh.Name.ToString();
                if (!isRoof && !meshName.EndsWith("Core", StringComparison.Ordinal)
                    && !meshName.EndsWith("Skin", StringComparison.Ordinal)) continue;
                if (mesh.Mesh is not { } source || source.GetSurfaceCount() != 1
                    || HasDoorHingeAncestor(mesh, root) || !IsOpaqueSquareShellSurface(mesh)
                    || !TryGetRelativeTransform(mesh, building, out var meshToBuilding)) continue;

                var faces = source.GetFaces();
                if (faces.Length == 0 || faces.Length % 3 != 0) continue;
                foreach (var vertex in faces) points.Add(meshToBuilding * vertex);
                if (isRoof) includedRoofPieces++;
                else includedWalls++;
            }
        }

        var triangleCount = points.Count / 3;
        if (triangleCount == 0) return;
        var occluder = new ArrayOccluder3D();
        occluder.SetArrays(points.ToArray(), Enumerable.Range(0, points.Count).ToArray());
        var instance = new OccluderInstance3D { Name = "SquareShellOccluder", Occluder = occluder };
        instance.SetMeta("sourceGeometry", "actual outer wall segments with window/door openings plus pitched roof and gables");
        instance.SetMeta("dynamicDoorsExcluded", true);
        instance.SetMeta("transparentGlazingExcluded", true);
        instance.SetMeta("sourceTriangleCount", triangleCount);
        building.AddChild(instance);
        building.SetMeta("squareShellOccluderWalls", includedWalls);
        building.SetMeta("squareShellOccluderRoofPieces", includedRoofPieces);
        GD.Print($"act1-square-occlusion|{building.Name}|walls={includedWalls}|roof={includedRoofPieces}|triangles={triangleCount}");
    }

    private static bool HasDoorHingeAncestor(Node node, Node stopAt)
    {
        for (var parent = node.GetParent(); parent is not null && parent != stopAt; parent = parent.GetParent())
            if (parent.Name.ToString().EndsWith("Hinge", StringComparison.Ordinal)) return true;
        return false;
    }

    private static bool IsOpaqueSquareShellSurface(MeshInstance3D mesh)
    {
        if (mesh.MaterialOverlay is not null || mesh.Transparency > 0f) return false;
        var material = mesh.GetActiveMaterial(0);
        if (material is BaseMaterial3D
            {
                Transparency: BaseMaterial3D.TransparencyEnum.Disabled,
                HeightmapEnabled: false,
                NextPass: null
            }) return true;
        if (material is not ShaderMaterial { Shader: { } shader }) return false;

        var code = shader.Code;
        return !code.Contains("render_mode blend", StringComparison.Ordinal)
            && !code.Contains("ALPHA", StringComparison.Ordinal)
            && !code.Contains("discard", StringComparison.Ordinal);
    }

    private static StaticBody3D SBody(Node3D parent, string name)
    {
        var body = new StaticBody3D { Name = name, CollisionLayer = 2, CollisionMask = 0 };
        body.SetMeta("collisionOwner", "act1-square-interior");
        parent.AddChild(body);
        return body;
    }

    // A wall run with openings. Local x runs along the wall (centred), +z is the
    // outward face. `outer` = exterior skin material, `inner` = room-side material.
    private static Node3D SWall(Node3D building, string name, Vector3 origin, float yaw, float length, float height, float thick,
        Material outer, Material inner, Material trim, IReadOnlyList<Opening> openings)
    {
        var wall = new Node3D { Name = name, Position = origin, RotationDegrees = new Vector3(0, yaw, 0) };
        building.AddChild(wall);
        var body = SBody(wall, name + "Body");
        var skin = Mathf.Min(.10f, thick * .4f);
        void Seg(string tag, float x0, float x1, float y0, float y1)
        {
            if (x1 - x0 < .01f || y1 - y0 < .01f) return;
            var cx = (x0 + x1) * .5f; var cy = (y0 + y1) * .5f;
            var core = SBox(wall, null, tag + "Core", new(x1 - x0, y1 - y0, thick - skin), new(cx, cy, -skin * .5f), inner);
            // P2 / VIS-101: a two-tone wall measures its painted dado from this room's floor.
            // The building is not in the tree yet, so the floor height is set deferred.
            if (inner is ShaderMaterial { } toned && toned.GetShaderParameter("dado_height").AsSingle() > 0f)
                Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(core) && core.IsInsideTree() && GodotObject.IsInstanceValid(wall) && wall.IsInsideTree())
                        PainterlyMaterialLibrary.SetGroundContact(core, wall.GlobalPosition.Y);
                }).CallDeferred();
            SBox(wall, null, tag + "Skin", new(x1 - x0, y1 - y0, skin), new(cx, cy, thick * .5f - skin * .5f), outer);
            body.AddChild(new CollisionShape3D { Name = tag + "Shape", Position = new(cx, cy, 0), Shape = new BoxShape3D { Size = new(x1 - x0, y1 - y0, thick) } });
        }
        var ordered = openings.OrderBy(o => o.X).ToList();
        // Columns: openings sharing an x-range are stacked windows.
        var columns = new List<(float X0, float X1, List<Opening> Items)>();
        foreach (var opening in ordered)
        {
            var x0 = opening.X - opening.Width * .5f; var x1 = opening.X + opening.Width * .5f;
            var hit = columns.FindIndex(c => Mathf.Abs(c.X0 - x0) < .05f && Mathf.Abs(c.X1 - x1) < .05f);
            if (hit >= 0) columns[hit].Items.Add(opening); else columns.Add((x0, x1, new List<Opening> { opening }));
        }
        var cursor = -length * .5f; var index = 0;
        foreach (var column in columns.OrderBy(c => c.X0))
        {
            Seg("Pier" + index, cursor, column.X0, 0, height);
            var y = 0f;
            foreach (var item in column.Items.OrderBy(o => o.Sill))
            {
                Seg($"Sill{index}_{item.Sill:0.0}", column.X0, column.X1, y, item.Sill);
                y = item.Sill + item.Height;
                var cx = item.X;
                if (item.Door)
                {
                    SBox(wall, null, $"DoorPostL{index}", new(.09f, item.Height, thick + .04f), new(column.X0 + .045f, item.Sill + item.Height * .5f, 0), trim);
                    SBox(wall, null, $"DoorPostR{index}", new(.09f, item.Height, thick + .04f), new(column.X1 - .045f, item.Sill + item.Height * .5f, 0), trim);
                    SBox(wall, null, $"DoorHead{index}", new(item.Width, .09f, thick + .04f), new(cx, item.Sill + item.Height - .045f, 0), trim);
                }
                else
                {
                    SBox(wall, body, $"Glass{index}_{item.Sill:0.0}", new(item.Width - .02f, item.Height - .02f, .03f), new(cx, item.Sill + item.Height * .5f, 0), SquareGlass, shadow: false);
                    SBox(wall, null, $"Mullion{index}_{item.Sill:0.0}", new(.05f, item.Height, .06f), new(cx, item.Sill + item.Height * .5f, 0), trim);
                    SBox(wall, null, $"Transom{index}_{item.Sill:0.0}", new(item.Width, .05f, .06f), new(cx, item.Sill + item.Height * .62f, 0), trim);
                    foreach (var (fx, fy, fw, fh) in new[] { (cx, item.Sill + .035f, item.Width, .07f), (cx, item.Sill + item.Height - .035f, item.Width, .07f),
                        (column.X0 + .035f, item.Sill + item.Height * .5f, .07f, item.Height), (column.X1 - .035f, item.Sill + item.Height * .5f, .07f, item.Height) })
                    {
                        SBox(wall, null, $"FrameO{index}_{fx:0.0}_{fy:0.0}", new(fw, fh, thick * .5f + .04f), new(fx, fy, thick * .25f + .02f), trim);
                        SBox(wall, null, $"FrameI{index}_{fx:0.0}_{fy:0.0}", new(fw, fh, thick * .5f + .03f), new(fx, fy, -thick * .25f - .015f), trim);
                    }
                    SBox(wall, null, $"SillO{index}_{item.Sill:0.0}", new(item.Width + .24f, .045f, .21f),
                        new(cx, item.Sill - .032f, thick * .5f + .085f), PainterlyMaterialLibrary.ForColor("90948c", "zinc_sheet"), new(5f, 0, 0));
                    if (VillageSeason.Winter && SquareShellWallNames.Contains(name))
                        SBox(wall, null, $"SillSnow{index}_{item.Sill:0.0}", new(item.Width + .14f, .032f, .13f),
                            new(cx, item.Sill + .004f, thick * .5f + .106f),
                            PainterlyMaterialLibrary.ForColor("e6ebef", "snow_roof"), new(5f, 0, 0), shadow: false);
                    SBox(wall, null, $"SillI{index}_{item.Sill:0.0}", new(item.Width + .1f, .05f, .22f), new(cx, item.Sill - .02f, -thick * .5f - .07f), Mat("efe9dc", "wood_painted_trim"));
                    if (item.Boarded)
                        for (var plank = 0; plank < 3; plank++)
                            SBox(wall, null, $"Board{index}_{item.Sill:0.0}_{plank}", new(item.Width + .3f, .17f, .04f),
                                new(cx, item.Sill + item.Height * (.2f + plank * .3f), thick * .5f + .06f), Mat("6e5a45", "wood"), new(0, 0, plank == 1 ? -8 : 5));
                    // `Lit` marks a room whose own lamps are on; it must not place an
                    // opaque emissive pane in the reveal (the old WarmPane made the lit
                    // DK window read as a solid slab from inside). Every window keeps the
                    // one shared transparent SquareGlass glaze; the real OmniLights in
                    // the room supply the warm view from the street.
                }
            }
            Seg($"Head{index}", column.X0, column.X1, y, height);
            cursor = column.X1; index++;
        }
        Seg("PierLast", cursor, length * .5f, 0, height);
        return wall;
    }

    private static void SSlab(Node3D building, string name, Vector3 size, Vector3 at, Material material)
    {
        var body = SBody(building, name + "Body");
        body.SetMeta("footstepSurface","herringbone_parquet");
        SBox(building, body, name, size, at, material);
    }

    /// <summary>
    /// P2 / VIS-101: skirting and a two-step cornice along the inside of a civic hall, so the
    /// floor and ceiling lines are finished joinery. The run is split around openings by the
    /// caller passing only unbroken sides; visual only, no collision.
    /// </summary>
    private static void AddHallTrim(Node3D room, string prefix, float halfX, float halfZ, float ceiling,
        bool front = true, bool back = true, bool left = true, bool right = true)
    {
        var skirt = Mat("6b5645", "wood_painted_trim");
        var cornice = Mat("efe8d5", "plaster");
        void Long(string name, float z, float y, float height, float depth, Material material)
        {
            SBox(room, null, prefix + name, new(halfX * 2f, height, depth), new(0, y, z - Math.Sign(z) * depth * .5f), material, shadow: false);
        }
        void Short(string name, float x, float y, float height, float depth, float inset, Material material)
        {
            SBox(room, null, prefix + name, new(depth, height, halfZ * 2f - inset * 2f), new(x - Math.Sign(x) * depth * .5f, y, 0), material, shadow: false);
        }
        if (front) Long("SkirtFront", halfZ, .07f, .14f, .03f, skirt);
        if (back) Long("SkirtBack", -halfZ, .07f, .14f, .03f, skirt);
        if (left) Short("SkirtLeft", -halfX, .07f, .14f, .03f, .03f, skirt);
        if (right) Short("SkirtRight", halfX, .07f, .14f, .03f, .03f, skirt);
        foreach (var (step, height, depth, y) in new[] { ("Upper", .05f, .12f, ceiling - .025f), ("Lower", .07f, .07f, ceiling - .085f) })
        {
            if (front) Long("Cornice" + step + "Front", halfZ, y, height, depth, cornice);
            if (back) Long("Cornice" + step + "Back", -halfZ, y, height, depth, cornice);
            if (left) Short("Cornice" + step + "Left", -halfX, y, height, depth, .12f, cornice);
            if (right) Short("Cornice" + step + "Right", halfX, y, height, depth, .12f, cornice);
        }
    }

    private static OmniLight3D SLight(Node3D parent, Vector3 at, float energy = 1.1f, float range = 8f, string color = "ffd9a0") =>
        AddSquareLight(parent, at, energy, range, color);

    private static OmniLight3D AddSquareLight(Node3D parent, Vector3 at, float energy, float range, string color)
    {
        var light = new OmniLight3D { Name = "RoomLamp", Position = at, LightColor = Color.FromHtml(color), LightEnergy = energy, OmniRange = range,
            ShadowEnabled = GraphicsQuality.Preset == "high", LightSize = .25f };
        // P2: room lamps cast soft furniture shadows on high (GraphicsQuality.Apply toggles the group).
        light.AddToGroup(GraphicsQuality.SoftShadowLampGroup);
        parent.AddChild(light);
        // A visible fitting so the light has a source.
        SBox(parent, null, "LampFitting", new(.42f, .07f, .42f), at + Vector3.Up * .12f, Mat("f0ead6", "plastic_abs"), shadow: false);
        return light;
    }

    // Handwritten/enamel lettering is generated pigment on a real measured carrier.
    // Metadata preserves exact author text for inspection/accessibility; no new clue is inferred from bitmap text.
    private static void SLabel(Node3D parent, string text, Vector3 at, float yaw, int fontSize, Color color, float pixel = .005f)
    {
        var lines = text.Split('\n');
        var width = Mathf.Clamp(lines.Max(l => l.Length) * fontSize * pixel * .43f, .13f, 2.6f);
        var height = Mathf.Clamp(Mathf.Max(lines.Length * fontSize * pixel * 1.1f,width/2.2f), .075f, .8f);
        CivicSurfaceLibrary.Sign(parent,text,at,yaw,new(width,height));
    }

    private static void SPicture(Node3D parent, string name, Vector3 at, float yaw, Vector2 size, string? image, string fallback, string? caption = null)
    {
        Material pigment;
        if (image is not null && ResourceLoader.Exists(image))
            pigment = new StandardMaterial3D { AlbedoTexture = ResourceLoader.Load<Texture2D>(image), Roughness = .86f };
        else if (name.StartsWith("TukayPortrait",StringComparison.Ordinal) || name == "StageTukay")
            pigment = CivicSurfaceLibrary.Face("tukay_portrait_v1_basecolor.png");
        else if (name.StartsWith("Map_",StringComparison.Ordinal) || name == "UpperMap")
            pigment = CivicSurfaceLibrary.Face("classroom_map_v1_basecolor.png");
        else if (name.StartsWith("Drawing",StringComparison.Ordinal))
        {
            var i = int.Parse(name[7..]);
            pigment = CivicSurfaceLibrary.Face("children_drawings_v1_atlas.png",2,2,i == 5 ? 3 : i % 3);
        }
        else if (name == "MuseumTowel") pigment = CivicSurfaceLibrary.Face("museum_towel_v1_basecolor.png");
        else if (name == "HonourBoard") pigment = CivicSurfaceLibrary.Face("craft_details_v1_atlas.png",2,4,5);
        else if (name == "StaffNotice") pigment = CivicSurfaceLibrary.Face("staff_window.jpg");
        else if (name == "CanteenMenu") pigment = CivicSurfaceLibrary.Face("club_school_posters.jpg",1,2,1);
        else if (name == "ConcertBill") pigment = CivicSurfaceLibrary.Face("club_school_posters.jpg",1,2,0);
        else if (name == "MuseumEmptyFrame") pigment = RuralPropMaterials.Surface("plywood"); // An intentionally empty frame, not a missing painting.
        else throw new InvalidOperationException("Uninventoried civic picture: " + name);
        var frame = CivicSurfaceLibrary.FramedFace(parent,name,at,yaw,size,pigment);
        if (caption is not null) SLabel(frame,caption,new(0,-size.Y*.5f-.09f,.015f),0,20,new(.15f,.13f,.1f));
    }

    // A real folded sheet with metric UVs. A textile map can be assigned to
    // the existing material without ever baking lighting or folds into albedo.
    private static void SCurtain(Node3D parent, string name, Vector3 centre, float width, float height, Material material)
    {
        const int columns = 64;
        const int rows = 24;
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        void Vertex(int x, int y)
        {
            var u = x / (float)columns;
            var v = y / (float)rows;
            var fold = Mathf.Sin(u * Mathf.Pi * 10f) * (.064f + .021f * (1 - v))
                + Mathf.Sin(u * Mathf.Pi * 20f) * .009f;
            var hem = Mathf.Pow(1 - v, 5) * .045f * Mathf.Pow(Mathf.Sin(u * Mathf.Pi * 5), 2);
            surface.SetUV(new Vector2(u * width * 1.25f, v * height));
            surface.AddVertex(new Vector3((u - .5f) * width, (v - .5f) * height + hem, fold));
        }
        for (var y = 0; y < rows; y++)
        for (var x = 0; x < columns; x++)
        {
            Vertex(x, y); Vertex(x + 1, y); Vertex(x + 1, y + 1);
            Vertex(x, y); Vertex(x + 1, y + 1); Vertex(x, y + 1);
        }
        surface.Index(); surface.GenerateNormals();
        parent.AddChild(new MeshInstance3D { Name = name, Position = centre,
            Mesh = surface.Commit(), MaterialOverride = material });
    }

    private static void SDesk(Node3D room, StaticBody3D body, string name, Vector3 at, float yaw, float w = 1.2f, float d = .6f, float h = .74f)
    {
        var desk = RuralPropModels.Desk(room,name,at,yaw,w,d,h);
        RuralPropGeometry.AttachMemberContacts(desk, body);
        BatchSquareFurniture(desk, $"desk:{w:R}:{d:R}:{h:R}");
        if (room.Name == "OldSchool") CivicPropLibrary.DressDesk(desk, name, h);
    }

    private static void SChair(Node3D room, string name, Vector3 at, float yaw, string color = "8a6a48")
    {
        if (name == "SewingChair" && room.Name == "HouseOfCulture" && at.Z == 4.05f)
            (at.Z, yaw) = (1.31f, 180f);
        BatchSquareFurniture(RuralPropModels.Chair(room,name,at,yaw), "chair");
    }

    private static void SShelf(Node3D room, StaticBody3D body, string name, Vector3 at, float yaw, float w, float h, float d = .32f, string[]? spines = null)
    {
        var shelf = new Node3D { Name = name, Position = at, RotationDegrees = new Vector3(0, yaw, 0) };
        room.AddChild(shelf);
        var bounds = new Vector3(w, h, d);
        var furnished = CivicPropLibrary.FurnishShelf(shelf, bounds);
        body.AddChild(new CollisionShape3D
        {
            Name = name + "Shape", Position = shelf.Position + Vector3.Up * (h * .5f),
            RotationDegrees = shelf.RotationDegrees, Shape = new BoxShape3D { Size = bounds }
        });
        if (furnished) return;
        var wood = Mat("7d6548", "wood_furniture");
        SBox(shelf, null, "Back", new(w, h, .02f), new(0, h * .5f, -d * .5f + .01f), wood);
        foreach (var x in new[] { -w * .5f + .015f, w * .5f - .015f }) SBox(shelf, null, "Side", new(.03f, h, d), new(x, h * .5f, 0), wood);
        var shelves = Mathf.Max(3, (int)(h / .38f));
        var palette = spines ?? new[] { "8a3b34", "3f5f7a", "d1b46a", "4c6b48", "6b4f7a", "c8c0a8" };
        var rng = new RandomNumberGenerator { Seed = TimberHomeStyle.StableHash(name) };
        for (var level = 0; level <= shelves; level++)
        {
            SBox(shelf, null, "Board", new(w, .03f, d), new(0, level * (h - .03f) / shelves + .015f, 0), wood);
            if (level == shelves) break;
            var x = -w * .5f + .06f;
            while (x < w * .5f - .1f)
            {
                var bw = rng.RandfRange(.03f, .07f); var bh = rng.RandfRange(.2f, .32f);
                SBox(shelf, null, "Book", new(bw, bh, d * .7f), new(x + bw * .5f, level * (h - .03f) / shelves + .03f + bh * .5f, .02f), Mat(palette[rng.RandiRange(0, palette.Length - 1)], "cloth"), shadow: false);
                x += bw + .004f;
            }
        }
    }

    // A local, presentation-only inspection: a short thought and, optionally, a sound.
    private void SquareLook(Node3D parent, string name, string prompt, Vector3 at, Vector3 size, string thought, string? sound = null)
    {
        var target = FacilityTarget(name, "urman.chapter1:local/square/" + name, prompt, parent, at, size);
        target.PresentationRepeatAvailable = () => FacilityExteriorActive;
        target.PresentationRepeat = () =>
        {
            if (GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player) return;
            if (sound is not null) UiFoley.PlayWorld(this, target.GlobalPosition, sound);
            player.NotifyTraversal(thought);
        };
    }

    /// <summary>
    /// A hinged leaf for a real SWall opening, built by the shared
    /// <see cref="FacilityManualDoor"/> so hinge pins, handles, the 12 mm floor
    /// gap, the full-leaf sweep and its 2 mm collision margin stay the same as
    /// the mosque/bath/public doors. The wall's local +z is its outward face:
    /// `swing` is +1 when the leaf opens outward and -1 when it opens into the
    /// room. The pivot sits on the swing face beyond the DoorPost trim
    /// ((thickness + .04) / 2 deep), offset by the leaf's 65 mm half-thickness
    /// and the same 6 mm air those doors use, so the sweep never cuts its own
    /// jamb. `hingeSide` is -1 for the left jamb and +1 for the right jamb;
    /// `leafWidth` defaults to the clear opening less a 20 mm closing gap.
    /// </summary>
    private FacilityDoor SquareInteriorDoor(Node3D wall, string name, string key,
        float openingX, float openingWidth, float openingHeight, float thickness,
        float swing, float hingeSide, float leafWidth = 0f)
    {
        const float doorPost = .09f;
        var clear = openingWidth - doorPost * 2f;
        var width = leafWidth > 0f ? leafWidth : clear - .02f;
        var hingeX = hingeSide < 0f
            ? openingX - openingWidth * .5f + doorPost
            : openingX + openingWidth * .5f - doorPost;
        var hingeZ = swing * (thickness * .5f + .02f + .0325f + .006f);
        var rest = hingeSide < 0f ? 90f : -90f;
        return FacilityManualDoor(wall, name, key, new(hingeX, 0, hingeZ), width, openingHeight - .018f,
            rest, (hingeSide < 0f ? -swing : swing) * 95f);
    }

    /// <summary>
    /// A real wall switch beside the entrance, wired to the room's existing
    /// lamps. Purely a presentation action: no world.props key, no journal and
    /// no save state, so a new session always starts with the lights on. `at`
    /// is the plate centre on the room face; the room lies toward -Z of the
    /// plate (both square entrances face the interior this way).
    /// </summary>
    private void SquareLightSwitch(Node3D building, string name, string key, Vector3 at,
        IReadOnlyList<VisualInstance3D> lamps)
    {
        SBox(building, null, name + "Plate", new(.10f, .13f, .025f), at, Mat("f2efe7", "plastic_abs"), shadow: false);
        var lever = SBox(building, null, name + "Lever", new(.022f, .052f, .018f),
            at + new Vector3(0, 0, -.0235f), Mat("d8d2c4", "plastic_abs"), shadow: false);
        lever.Rotation = new(-.2f, 0, 0);
        var on = true;
        var target = FacilityTarget(name, "urman.chapter1:local/square/" + key, "Выключить свет", building,
            at + new Vector3(0, 0, -.085f), new(.34f, .34f, .22f));
        target.SetMeta("lightSwitchPolicy", "presentation-only room lamps; no save owner, no story state");
        target.PresentationRepeatAvailable = () => FacilityExteriorActive;
        target.PresentationRepeat = () =>
        {
            if (GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player) return;
            on = !on;
            foreach (var lamp in lamps)
                if (GodotObject.IsInstanceValid(lamp)) lamp.Visible = on;
            lever.Rotation = new(on ? -.2f : .2f, 0, 0);
            target.Prompt = on ? "Выключить свет" : "Включить свет";
            UiFoley.PlayWorld(this, target.GlobalPosition, "ui_click");
            player.NotifyTraversal(on ? "Свет включён." : "Свет выключен.");
        };
    }
}
