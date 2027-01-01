using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private readonly List<StaticBody3D> _babaiWindowBodies = new();
    private readonly Dictionary<(string Part, float Width, float Height), Mesh> _babaiWindowMeshes = new();
    // BuildBabaiTextiles releases the source meshes before fitting the animated hems.
    private readonly Dictionary<StyleBenchmarkInteriorFactory.FabricCut, ArrayMesh> _babaiCurtainSources = new();
    private Material? _babaiClearWindowGlass;

    private bool BabaiWindowsActive => FacilityExteriorActive || ActiveZoneId == "house_old_pc";

    // Local +Z faces outdoors. The wall cut, not the smaller moving glass,
    // determines the size of the reveals and the sawn surround.
    private void BuildBabaiActiveWindow(Node3D parent, string name, Vector3 center, float yaw,
        float width = 1.06f, float height = 1.4f)
    {
        if (string.IsNullOrWhiteSpace(name) || width < .44f || height < .44f)
            throw new ArgumentException("A house window needs a stable name and a usable metric opening.");
        var key = "babai-window-" + name;
        if (_facilityDoors.Any(door => door.Key == key))
            throw new InvalidOperationException("Duplicate active house window: " + name);
        var root = new Node3D { Name = "BabaiActiveWindow" + name, Position = center,
            RotationDegrees = new(0, yaw, 0) };
        parent.AddChild(root);
        root.SetMeta("worldPropId", key);
        root.SetMeta("clearOpening", new Vector2(width, height));
        root.SetMeta("runtimeStateOwner", "RuntimeBridge/world.props");
        root.SetMeta("openingOutward", Vector3.Back);

        const float frame = .06f;
        var frameParts = new (Vector3 Size, Vector3 At)[]
        {
            (new(frame, height, .12f), new((-width + frame) * .5f, 0, 0)),
            (new(frame, height, .12f), new((width - frame) * .5f, 0, 0)),
            (new(width - frame * 2, frame, .12f), new(0, (-height + frame) * .5f, 0)),
            (new(width - frame * 2, frame, .12f), new(0, (height - frame) * .5f, 0)),
            // The fixed mullion leaves two genuine views but no player-width
            // passage bypassing the house's existing entrance interaction.
            (new(.038f, height - frame * 2, .12f), Vector3.Zero),
            // The through-lining covers cut log ends on all four reveals.
            // Its inside edges are outside the swept sash and hinge.
            (new(.026f, height, .26f), new((-width+.026f)*.5f, 0, .012f)),
            (new(.026f, height, .26f), new((width-.026f)*.5f, 0, .012f)),
            (new(width-.052f, .026f, .26f), new(0, (height-.026f)*.5f, .012f)),
            (new(width + .10f, .034f, .33f), new(0, -height * .5f - .017f, -.024f))
        };
        // The photograph reads this mesh's bounds. Keep its silhouette, centre
        // and contacts independent of the projecting sill and carved crest.
        var wood = PainterlyMaterialLibrary.ForColor("e1d8bd", "wood_painted_trim");
        var size = new Vector2(width, height);
        var frameMesh = BabaiWindowMesh("Frame", size, tool =>
        {
            foreach (var (dimensions, at) in frameParts) WindowBoard(tool, dimensions, at);
        });
        RuralPropGeometry.Part(root, "Babai_Window" + name + "_StructuralFrame", frameMesh, Vector3.Zero, wood);
        var attic = name.StartsWith("Attic", StringComparison.Ordinal);
        var street = name.StartsWith("Front", StringComparison.Ordinal) || name.StartsWith("UpperFront", StringComparison.Ordinal);
        FitBabaiWindowCasing(root, size, street, attic, wood);
        var frameBody = new StaticBody3D { Name = "FrameContacts", CollisionLayer = 2, CollisionMask = 0 };
        foreach (var part in frameParts)
            frameBody.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = part.Size }, Position = part.At });
        root.AddChild(frameBody);
        RegisterBabaiWindowBody(frameBody, key);

        var leafWidth = width - frame * 2 - .024f;
        var leafHeight = height - frame * 2 - .024f;
        // A full-height sash behind the radio must open toward the yard.
        // Mirroring the 100 mm hinge offset also clears the 60 mm jamb face
        // with the 65 mm swept contact. The other leaves open into the room.
        var overChest = name == "Front0";
        // The 108 mm foot fits the inner ledge (Z −189…−60 mm), clear of the outward sash.
        if (overChest) DressBabaiWindowGeranium(root, new(.255f, -height * .5f, -.127f));
        var hinge = new Node3D { Name = "SashHinge", Position = new(-leafWidth * .5f, -leafHeight * .5f, overChest ? .10f : -.10f),
            RotationDegrees = new(0, 90, 0) };
        root.AddChild(hinge);
        const float rail = .045f;
        var sash = BabaiWindowMesh(attic ? "AtticSash" : "Sash", size, tool =>
        {
            // In the hinge frame +Z runs along the leaf and +X into the room.
            // A slim putty bead follows each edge of the glass on the room side.
            foreach (var side in new[] { -1, 1 })
            {
                var stile = (leafWidth + side * (leafWidth - rail)) * .5f;
                var bar = (leafHeight + side * (leafHeight - rail)) * .5f;
                WindowBoard(tool, new(.048f, leafHeight, rail), new(0, leafHeight * .5f, stile));
                WindowBoard(tool, new(.048f, rail, leafWidth - 2*rail), new(0, bar, leafWidth * .5f));
                WindowBoard(tool, new(.013f, leafHeight - 2*rail, .012f),
                    new(.015f, leafHeight * .5f, stile - side * (rail * .5f + .005f)));
                WindowBoard(tool, new(.013f, .012f, leafWidth - 2*rail - .022f),
                    new(.015f, bar - side * (rail * .5f + .005f), leafWidth * .5f));
            }
            var transom = leafHeight * (attic ? .55f : height < 1 ? .61f : .685f);
            WindowBoard(tool, new(.041f, .033f, leafWidth - 2*rail), new(0, transom, leafWidth * .5f));
            if (!attic && width > 1 && height > 1.15f)
            {
                var span = leafHeight - rail - transom - .0165f;
                foreach (var side in new[] { -1, 1 })
                    WindowBoard(tool, new(.028f, span, .019f), new(0, leafHeight - rail - span * .5f,
                        leafWidth * .5f + side * (leafWidth - 2*rail) * .25f));
            }
        });
        RuralPropGeometry.Part(hinge, "SashJoinery", sash, Vector3.Zero, wood);
        _babaiClearWindowGlass ??= BabaiWindowGlazing();
        // Background houses use a *Window*_Glass* name for painted rooms and
        // silhouettes. Here the player can see both ways through the real room.
        var paneKey = ("Pane", width, height);
        if (!_babaiWindowMeshes.TryGetValue(paneKey, out var glazing))
            _babaiWindowMeshes[paneKey] = glazing = new QuadMesh { Size = new(leafWidth - rail * 2, leafHeight - rail * 2) };
        var pane = new MeshInstance3D { Name = "Babai_Window" + name + "_Pane",
            Mesh = glazing, Position = new(0, leafHeight * .5f, leafWidth * .5f), RotationDegrees = new(0, -90, 0),
            MaterialOverride = _babaiClearWindowGlass, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        pane.SetMeta("babaiOperableGlass", true);
        pane.SetMeta("publicInteriorGlass", true);
        pane.SetMeta("worldPropId", key);
        hinge.AddChild(pane);

        FitBabaiWindowHardware(root, hinge, new(leafWidth, leafHeight));
        if (name is "Front0" or "Front1" or "Front2" or "UpperFront0" or "UpperFront1" or "UpperRear1")
            HangBabaiCurtains(root, name, size);

        var body = new StaticBody3D { Name = "SashContact", CollisionLayer = 2, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Name = "GlazingAndJoinery",
            Shape = new BoxShape3D { Size = new(.065f, leafHeight - .012f, leafWidth) },
            Position = new(0, (leafHeight + .012f) * .5f, leafWidth * .5f) });
        hinge.AddChild(body);
        RegisterBabaiWindowBody(body, key);

        var target = new InteractionTarget { Name = "WindowUse", InteractionId = "urman.chapter1:local/" + key,
            Prompt = "Открыть окно", CollisionLayer = 4, CollisionMask = 0 };
        target.AddChild(new CollisionShape3D { Name = "SurfaceRay",
            Shape = new BoxShape3D { Size = new(.115f, leafHeight, leafWidth + .035f) } });
        var window = new FacilityDoor { Key = key, Hinge = hinge, Body = body, Target = target,
            Width = leafWidth, Height = leafHeight, RestYaw = Mathf.Pi * .5f,
            OpenYaw = Mathf.DegToRad(overChest ? 12 : 168), IsWindow = true,
            Active = () => BabaiWindowsActive && IsInstanceValid(root) && root.IsVisibleInTree() };
        if (overChest)
        {
            window.GeometryVersion = 1;
            window.LegacyAngleProjection = angle => Mathf.Pi - angle;
        }
        target.PresentationRepeatAvailable = () => FacilityDoorActive(window);
        target.PresentationGate = () => FacilityDoorActive(window);
        target.PresentationRepeat = () => _ = ToggleFacilityDoor(window);
        target.SetMeta("runtimeStateOwner", "RuntimeBridge");
        target.SetMeta("facilityTarget", true);
        root.AddChild(target);
        target.GlobalTransform = hinge.GlobalTransform * new Transform3D(Basis.Identity,
            new(0, leafHeight * .5f, leafWidth * .5f));
        _facilityDoors.Add(window);
        _facilityProjectionApplied = false;
        EnsureFacilityTick();
    }

    internal static Node3D DressBabaiWindowGeranium(Node3D frame, Vector3 at)
    {
        var pot = BuildSillGeranium(frame, at);
        BatchSquareFurniture(pot, "babai-sill-geranium");
        var flowers = new FrontageMesh();
        var stem = new Color("76954b").SrgbToLinear();
        var deep = new Color("568445").SrgbToLinear();
        var green = new Color("a5c958").SrgbToLinear();
        // Scalloped, cupped leaves face outwards on both sides of the pane.
        for (var i = 0; i < 11; i++)
        {
            var radial = RoofRadial(i * 2.4f);
            var side = radial.Cross(Vector3.Up);
            var normal = (radial + Vector3.Up * .82f).Normalized();
            var vein = side.Cross(normal);
            var hub = radial * (i < 6 ? .118f : .07f) + Vector3.Up * ((i < 6 ? .235f : .314f) + i % 3 * .022f);
            flowers.Bar(new(0,.126f,0), hub, .005f, side, stem);
            Vector3 Rim(int k)
            {
                var a = k * Mathf.Tau / 16;
                return hub + (side * Mathf.Cos(a) + vein * Mathf.Sin(a)) * (k % 2 == 0 ? .054f : .066f)
                    + normal * (.009f + .005f * Mathf.Cos(a * 3));
            }
            for (var k = 0; k < 16; k += 2)
                flowers.Quad(hub, Rim(k), Rim(k+1), Rim(k+2), normal, deep.Lerp(green, .42f + .30f * Mathf.Sin((k+1) * Mathf.Tau / 16) + .09f * (i % 3)));
        }
        var red = new Color("ed3828").SrgbToLinear();
        var coral = new Color("ff9270").SrgbToLinear();
        foreach (var head in new[] { new Vector3(-.09f,.498f,.005f), new Vector3(.099f,.462f,-.013f), new Vector3(.005f,.395f,.07f) })
        {
            flowers.Bar(new(0,.124f,0), head, .008f, Vector3.Right, stem);
            // Two overlapping rings and the crown keep a solid silhouette from below.
            for (var i = 0; i < 16; i++)
            {
                var angle = i * Mathf.Tau / (i < 9 ? 9 : 6) + head.X * 5;
                var side = new Vector3(-Mathf.Sin(angle), 0, Mathf.Cos(angle));
                var face = i == 15 ? Vector3.Up : (RoofRadial(angle) + Vector3.Up * (i < 9 ? -.12f : .92f)).Normalized();
                var tip = head + face * .038f;
                flowers.Bar(head, tip, .0025f, side, stem);
                for (var j = 0; j < 5; j++)
                {
                    var ray = side.Rotated(face, j * Mathf.Tau / 5 + i);
                    var edge = face.Cross(ray) * .015f;
                    var mid = tip + ray * .017f + face * .005f;
                    flowers.Quad(tip, mid - edge, mid + ray * .011f, mid + edge, face, red.Lerp(coral, ((i + j) % 4) * .22f));
                }
            }
        }
        var petals = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .89f,
            BacklightEnabled = true, Backlight = new Color("92745d"), MetallicSpecular = .16f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        pot.AddChild(new MeshInstance3D { Name = "ScarletBloom", Mesh = flowers.Commit(petals) });
        return pot;
    }

    private void RegisterBabaiWindowBody(StaticBody3D body, string key)
    {
        body.SetMeta("collisionOwner", "babai-active-window");
        body.SetMeta("worldPropId", key);
        _babaiWindowBodies.Add(body);
    }

    private void ProjectBabaiWindowContacts()
    {
        foreach (var body in _babaiWindowBodies)
            if (IsInstanceValid(body)) body.CollisionLayer = BabaiWindowsActive ? 2u : 0u;
    }

    // One two-sided pane per moving leaf. The front is local +Z at rest,
    // so the cooler sky reflection turns with the glass. From the room the
    // low-opacity side preserves the view outside and the winter edge frost.
    private static ShaderMaterial BabaiWindowGlazing()
    {
        var glass = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_burley, specular_schlick_ggx;
            uniform float winter;
            void fragment() {
                vec2 rim = min(UV, vec2(1.0) - UV);
                float ripple = 0.007 * sin(UV.x * 49.0 + sin(UV.y * 23.0));
                float frost = winter * (1.0 - smoothstep(0.008, 0.053 + ripple, min(rim.x, rim.y)));
                float grazing = 1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0);
                float sheen = grazing * grazing * grazing;
                vec3 tint = FRONT_FACING ? vec3(0.080, 0.146, 0.158) : vec3(0.54, 0.66, 0.69);
                float density = FRONT_FACING ? 0.21 + 0.43 * sheen : 0.085 + 0.12 * sheen;
                ALBEDO = mix(tint, vec3(0.86, 0.91, 0.90), frost);
                ROUGHNESS = mix(0.16, 0.79, frost);
                SPECULAR = mix(0.54, 0.12, frost);
                ALPHA = mix(density, 0.43, frost);
            }
            """ } };
        glass.SetShaderParameter("winter", VillageSeason.Winter ? 1f : 0f);
        return glass;
    }

    // Equal openings share immutable meshes. The fixed frame, relief and
    // hardware never enter the moving batch or the interaction's bounds.
    private Mesh BabaiWindowMesh(string part, Vector2 size, Action<SurfaceTool> bake)
    {
        var key = (part, size.X, size.Y);
        if (_babaiWindowMeshes.TryGetValue(key, out var existing)) return existing;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        bake(tool);
        tool.Index();
        return _babaiWindowMeshes[key] = tool.Commit();
    }

    private static void WindowBoard(SurfaceTool tool, Vector3 size, Vector3 at, float pitch = 0)
    {
        var axes = new Basis(Vector3.Right, pitch) * Basis.FromScale(size);
        TimberHomeStyle.AppendChamferedBox(tool, new(axes, at), TimberHomeStyle.TrimEdgeChamfer);
    }

    private void FitBabaiWindowCasing(Node3D root, Vector2 size, bool street, bool attic, Material cream)
    {
        var x = size.X * .5f;
        var y = size.Y * .5f;
        var dressed = street && size.X >= 1;
        var style = attic ? "Loft" : dressed ? "Street" : "Yard";
        var reach = dressed ? .105f : .067f;
        var cap = x + reach + (dressed ? .044f : .023f);
        var paint = PainterlyMaterialLibrary.ForColor("668780", "wood_painted_trim");
        var trim = BabaiWindowMesh(style + "Casing", size, tool =>
        {
            // The through-lining finishes at +142 mm. Bed the outer casing in
            // that face and return the inner casing onto the plaster at -101.
            foreach (var side in new[] { -1, 1 })
            {
                var stile = side * (x + (reach - .022f) * .5f);
                WindowBoard(tool, new(reach + .022f, size.Y, .048f), new(stile, 0, .159f));
                WindowBoard(tool, new(.024f, size.Y, .024f), new(side * (x - .011f), 0, .191f));
                WindowBoard(tool, new(.016f, size.Y, .021f), new(side * (x + reach - .009f), 0, .190f));
                foreach (var end in new[] { -1, 1 })
                    WindowBoard(tool, new(reach + .032f, .061f, .040f), new(stile, end * (y - .045f), .196f));
                WindowBoard(tool, new(.074f, size.Y, .026f), new(side * (x + .014f), 0, -.113f));
                WindowBoard(tool, new(.015f, size.Y, .015f), new(side * (x + .041f), 0, -.131f));
            }
            WindowBoard(tool, new(size.X + .122f, .064f, .032f), new(0, y + .031f, -.115f));
            WindowBoard(tool, new(size.X + .15f, .016f, .046f), new(0, y + .070f, -.120f));
            WindowBoard(tool, new(size.X + .086f, .054f, .025f), new(0, -y - .060f, -.113f));
            WindowBoard(tool, new(size.X + .10f, .019f, .021f), new(0, -y - .017f, -.194f));

            // A drip nose and weather cap slope away from the glass.
            WindowBoard(tool, new(2 * cap - .032f, .082f, .051f), new(0, y + .040f, .159f));
            WindowBoard(tool, new(2 * cap - .017f, .018f, .032f), new(0, y + .009f, .194f));
            WindowBoard(tool, new(2 * cap, .031f, .132f), new(0, y + .095f, .197f), .085f);
            WindowBoard(tool, new(2 * cap - .012f, .046f, .219f), new(0, -y - .026f, .166f), .094f);
            WindowBoard(tool, new(2 * cap - .016f, .024f, .021f), new(0, -y - .048f, .259f));
            if (!dressed)
                WindowBoard(tool, new(size.X + .075f, .049f, .044f), new(0, -y - .071f, .157f));

            // T1/T2: the street crown is pierced above a full weather cap.
            // Each wing has three feet. The narrow service windows leave off
            // the crest, while the loft picks up the pitch of the gable.
            foreach (var side in new[] { -1, 1 })
            {
                if (attic)
                {
                    SawnWindowBand(tool, new(0, y, .177f), side, .032f,
                        (0,.145f,.190f), (.065f,.138f,.166f), (x-.054f,.101f,.130f), (x+.035f,.101f,.123f));
                }
                else if (dressed)
                {
                    SawnWindowBand(tool, new(0, y, .177f), side, .034f,
                        (0,.102f,.289f), (.026f,.103f,.267f), (.047f,.132f,.225f), (.078f,.143f,.196f),
                        (.117f,.154f,.190f), (.168f,.175f,.208f), (.218f,.180f,.214f), (.258f,.166f,.201f),
                        (.303f,.124f,.174f), (.329f,.102f,.154f), (.355f,.102f,.148f), (.390f,.128f,.157f),
                        (.438f,.147f,.174f), (.480f,.152f,.181f), (.515f,.133f,.173f), (.545f,.103f,.151f),
                        (.568f,.103f,.143f), (.594f,.103f,.171f), (.609f,.103f,.186f), (.633f,.103f,.135f));
                    // Scallops and the two pendant ends are sawn from the
                    // same apron, with a solid bearing under the sill.
                    SawnWindowBand(tool, new(0, -y, .156f), side, .041f,
                        (0,-.176f,-.044f), (.042f,-.157f,-.044f), (.078f,-.124f,-.044f),
                        (.123f,-.111f,-.044f), (.193f,-.109f,-.044f), (.24f,-.124f,-.044f),
                        (.265f,-.14f,-.044f), (.294f,-.12f,-.044f), (.346f,-.102f,-.044f),
                        (.455f,-.095f,-.044f), (.495f,-.104f,-.044f), (.528f,-.132f,-.044f),
                        (.545f,-.183f,-.044f), (.574f,-.217f,-.044f), (.604f,-.183f,-.044f),
                        (.620f,-.123f,-.044f), (.633f,-.102f,-.044f));
                }
            }
        });
        RuralPropGeometry.Part(root, "WindowCasing", trim, Vector3.Zero, cream);

        var inset = BabaiWindowMesh(style + "Rebate", size, tool =>
        {
            // Narrow lines of older paint remain down in the recessed fields.
            WindowBoard(tool, new(size.X + .04f, .031f, .010f), new(0, y + .050f, .187f));
            foreach (var side in new[] { -1, 1 })
                WindowBoard(tool, new(dressed ? .028f : .018f, size.Y - .155f, .009f),
                    new(side * (x + reach * .43f), 0, .186f));
            if (dressed)
                WindowBoard(tool, new(size.X - .043f, .015f, .009f), new(0, -y - .077f, .180f));
        });
        RuralPropGeometry.Part(root, "WindowRebate", inset, Vector3.Zero, paint).CastShadow =
            GeometryInstance3D.ShadowCastingSetting.Off;
    }

    // Extrude the two measured saw lines along +Z. Their open spaces really
    // show the siding behind the board, including when viewed from the side.
    private static void SawnWindowBand(SurfaceTool tool, Vector3 at, int side, float depth,
        params (float X, float Bottom, float Top)[] cuts)
    {
        var along = Vector3.Right * side;
        var front = Vector3.Back * (depth * .5f);
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outside)
        {
            var n = (c - a).Cross(b - a).Normalized();
            if (n.Dot(outside) < 0) { (b, d) = (d, b); n = -n; }
            tool.SetNormal(n);
            void Emit(Vector3 p)
            {
                tool.SetUV(Mathf.Abs(n.Z) > .5f ? new(p.X, p.Y) : new(p.Z, p.X * n.Y - p.Y * n.X));
                tool.AddVertex(p);
            }
            Emit(a); Emit(b); Emit(c); Emit(a); Emit(c); Emit(d);
        }
        for (var i = 1; i < cuts.Length; i++)
        {
            var (a, lowA, highA) = cuts[i - 1];
            var (b, lowB, highB) = cuts[i];
            var p = at + along * a + Vector3.Up * lowA;
            var q = at + along * b + Vector3.Up * lowB;
            var r = at + along * b + Vector3.Up * highB;
            var s = at + along * a + Vector3.Up * highA;
            Face(p + front, q + front, r + front, s + front, Vector3.Back);
            Face(p - front, q - front, r - front, s - front, Vector3.Forward);
            Face(p - front, q - front, q + front, p + front, Vector3.Down);
            Face(s - front, r - front, r + front, s + front, Vector3.Up);
            if (i == cuts.Length - 1) Face(q - front, r - front, r + front, q + front, along);
        }
    }

    private void FitBabaiWindowHardware(Node3D root, Node3D hinge, Vector2 leaf)
    {
        var metal = PainterlyMaterialLibrary.ForColor("89754e", "metal", sheltered: true);
        var pins = new[] { leaf.Y * .19f, leaf.Y * .81f };
        var handleY = leaf.Y * .46f;
        var fixedParts = BabaiWindowMesh("FixedHardware", leaf, tool =>
        {
            var pin = RuralPropGeometry.Lathe("BabaiSashPin",
                [new(0,-.049f), new(.009f,-.046f), new(.009f,-.04f), new(.007f,-.038f),
                 new(.007f,.038f), new(.009f,.04f), new(.009f,.046f), new(0,.049f)], 10);
            foreach (var y in pins)
            {
                tool.AppendFrom(pin, 0, new(Basis.Identity, new(0, y, 0)));
                WindowBoard(tool, new(.041f, .079f, .008f), new(-.053f, y, -.028f));
                foreach (var end in new[] { -1, 1 })
                    WindowBoard(tool, new(.047f, .017f, .027f), new(-.024f, y + end * .027f, -.012f));
            }
            WindowBoard(tool, new(.035f, .066f, .013f), new(leaf.X + .053f, handleY, -.031f));
        });
        var movingParts = BabaiWindowMesh("MovingHardware", leaf, tool =>
        {
            foreach (var y in pins)
            {
                WindowBoard(tool, new(.011f, .029f, .065f), new(.028f, y, .030f));
                WindowBoard(tool, new(.033f, .029f, .014f), new(.016f, y, 0));
            }
            // Both pulls are bedded on the lock stile, not over the glass.
            var grip = RuralPropGeometry.Lathe("BabaiSashGrip",
                [new(0,-.059f), new(.008f,-.057f), new(.0105f,-.052f), new(.008f,-.040f), new(.007f,0),
                 new(.008f,.040f), new(.0105f,.052f), new(.008f,.057f), new(0,.059f)], 10);
            var lockZ = leaf.X - .023f;
            foreach (var side in new[] { -1, 1 })
            {
                WindowBoard(tool, new(.008f, .137f, .028f), new(side * .027f, handleY, lockZ));
                foreach (var end in new[] { -1, 1 })
                    WindowBoard(tool, new(.039f, .018f, .017f), new(side * .049f, handleY + end * .050f, lockZ));
                tool.AppendFrom(grip, 0, new(Basis.Identity, new(side * .067f, handleY, lockZ)));
            }
        });
        foreach (var part in new[] {
            RuralPropGeometry.Part(root, "FixedHingeStraps", fixedParts, hinge.Position, metal),
            RuralPropGeometry.Part(hinge, "SashHardware", movingParts, Vector3.Zero, metal) })
        {
            part.VisibilityRangeEnd = 16;
            part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
    }

    private void HangBabaiCurtains(Node3D root, string name, Vector2 size)
    {
        var top = size.Y * .5f + .132f;
        var rod = size.X * .5f + .207f;
        var fabricX = size.X * .5f + .096f;
        var supports = BabaiWindowMesh("CurtainPole", new(size.X, 0), tool =>
        {
            var pole = RuralPropGeometry.Lathe(FormattableString.Invariant($"BabaiCurtainPole{rod:R}"),
                [new(0,-rod-.024f), new(.019f,-rod-.017f), new(.021f,-rod-.006f), new(.012f,-rod),
                 new(.012f,rod), new(.021f,rod+.006f), new(.019f,rod+.017f), new(0,rod+.024f)], 10);
            tool.AppendFrom(pole, 0, new(new Basis(Vector3.Back, Mathf.Pi * .5f), Vector3.Zero));
            foreach (var side in new[] { -1, 1 })
                WindowBoard(tool, new(.026f, .029f, .117f), new(side * (rod - .028f), -.011f, .045f));
        });
        var wood = PainterlyMaterialLibrary.ForColor("66513f", "wood_prop", sheltered: true);
        RuralPropGeometry.Part(root, "CurtainPole", supports, new(0, top, -.20f), wood);
        // Keep the side folds outside the 78-degree swing. The short matching
        // pelmets in the front room stop above the sash, even at their hem.
        foreach (var side in new[] { -1, 1 })
            StyleBenchmarkInteriorFactory.DrapedFabric(root, side < 0 ? "LeftPanel" : "RightPanel",
                side * fabricX, .207f, top, -size.Y * .5f + .035f, -.20f, .020f, 3, false,
                name == "UpperRear1" ? "bfa67f" : VillageSeason.Winter ? "78908a" : "b6b190", _babaiCurtainSources);
        if (name is "Front1" or "Front2")
            StyleBenchmarkInteriorFactory.DrapedFabric(root, "GatheredLinen", 0, size.X + .122f,
                top, size.Y * .5f + .012f, -.211f, .012f, 6, false, "d9c9a7", _babaiCurtainSources);
    }
}
