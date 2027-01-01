using Godot;
using System.Threading.Tasks;

namespace Urman.Godot;

// The same home sources in connected Act I and the compact entrypoint.
// Knowledge, replies and save state remain owned by RuntimeBridge.
internal partial class ArrivalPersonalProps : Node3D
{
    internal const string ChildhoodPhotoPath = "res://assets/images/arrival_marat_childhood_existing_v1.png";
    internal static readonly Rect2 ChildhoodPrint = new(142, 42, 781, 933);
    private const float FamilyBookWidth = .220f;
    private const float FamilyBookThickness = .038f;
    private const float FamilyBookDepth = .285f;
    // The portrait book is turned across the table to fit the measured clear
    // patch between the paper/phone and the front edge. Runtime still verifies
    // triangle support and visible-prop clearance before creating the volume.
    private const float FamilyBookPlacementYawDegrees = 90f;
    internal const float EnvelopeTargetLift = .004f;
    // Allow 15 mm around the paper without a tall ray box over the tablecloth.
    private static Vector3 EnvelopeTargetSize(float width, float depth) => new(width + .03f, .02f, depth + .03f);
    private static readonly Vector2 FamilyBookTablePosition = new(.712f, -2.1025f);

    internal static IEnumerable<string> FamilyBookResourcePaths()
    {
        // These are loaded by the physical album and its existing home sources,
        // not the journal reader. Preserve optional-model/texture fallbacks.
        foreach (var path in new[]
        {
            "res://assets/models/photoworlds/family-book-v1.glb",
            "res://assets/textures/painterly/urman_t01_v02_basecolor.png",
            "res://assets/textures/painterly/book_paper_fibers_v1_albedo.png",
            "res://assets/textures/photobook/backs-v1/p-water-back.svg",
            "res://assets/textures/photobook/backs-v1/p-house-back.svg",
            "res://assets/textures/photobook/p-water-front-v1.png",
            "res://assets/textures/photobook/p-house-front-v1.png",
            "res://assets/textures/photobook/p-common-front-v1.png",
            "res://assets/textures/photobook/backs-v1/p-common-back.svg",
            "res://assets/textures/photobook/backs-v1/p-cellar-back.svg",
            "res://assets/textures/photobook/backs-v1/s-hand-back.svg",
            "res://assets/textures/photobook/backs-v1/s-photographer-back.svg",
            "res://assets/textures/photobook/p-cellar-front-v1.png",
            JournalUi.SPhotographerFrontImagePath
        })
            if (ResourceLoader.Exists(path)) yield return path;
        foreach (var path in RuralPropMaterials.DynamicResourcePaths(["rubber", "plastic"])) yield return path;
    }

    internal static ArrivalPersonalProps Build(StyleBenchmarkZone house, bool photoWorlds)
    {
        var table = house.FindChildren("*", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().Single(mesh => mesh.Name == "HouseInterior_TableTop_LOD0");
        var support = PublicBuildingShell.Bounds(house, table);
        // The right-hand end is clear of the papers and tea invitation.
        var photoAt = new Vector3(support.End.X - .57f, support.End.Y + .006f, support.End.Z - .24f);
        var phoneAt = photoAt + new Vector3(.31f, .006f, 0);
        var things = new ArrivalPersonalProps { Name = "ArrivalPersonalThings" };
        house.AddChild(things);
        var arrivalPhoto = new Node3D
        {
            Name = "ArrivalPhotoAtHome",
            Position = photoAt,
            RotationDegrees = new(-90f, 0f, -8f)
        };
        things.AddChild(arrivalPhoto);
        Box(arrivalPhoto, "PhotoPaper", new(.194f, .230f, .004f), Vector3.Zero, "d8cdb2", "paper");
        var photograph = ResourceLoader.Load<Texture2D>(ChildhoodPhotoPath)
            ?? throw new InvalidOperationException("The authored arrival photograph has not been packaged.");
        // Keep the untouched archival scan in the reader. The world print maps
        // its paper rectangle, excluding the scanner's black surround.
        arrivalPhoto.AddChild(new MeshInstance3D
        {
            Name = "MaratChildhoodPhotograph", Position = new(0, 0, .0025f),
            Mesh = new QuadMesh { Size = new(.180f, .215f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = photograph, Roughness = 1f,
                Uv1Offset = new(ChildhoodPrint.Position.X / 1024f, ChildhoodPrint.Position.Y / 1024f, 0f),
                Uv1Scale = new(ChildhoodPrint.Size.X / 1024f, ChildhoodPrint.Size.Y / 1024f, 1f),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            }
        });
        var photoTargetSize = photoWorlds ? new Vector3(.24f, .14f, .28f) : new Vector3(.38f, .24f, .32f);
        house.MakeInteractionBox("ArrivalPhotoTarget", photoTargetSize,
            photoAt + Vector3.Up * .06f, "665b49", "urman.chapter1:interaction/view-arrival-photo",
            "Посмотреть фотографию Марата",
            documentId: "urman.chapter1:document/arrival-photo-evidence",
            rayOnly: true);
        var phone = new Node3D { Name = "ArrivalPhone", Position = phoneAt };
        things.AddChild(phone);
        Box(phone, "Case", new(.080f, .016f, .158f), Vector3.Zero, "252b2b", "metal");
        Box(phone, "Screen", new(.070f, .002f, .139f), new(0f, .009f, 0f), "bac8c4");
        Box(phone, "Speaker", new(.018f, .002f, .003f), new(0f, .0105f, -.062f), "222928");
        Box(phone, "Message", new(.052f, .002f, .034f), new(-.004f, .011f, -.019f), "738f81");
        Box(phone, "MessageLine", new(.037f, .002f, .004f), new(-.003f, .0122f, -.019f), "d7e2d7");
        foreach (var reply in new[] { false, true })
            house.MakeInteractionBox(reply ? "ArrivalMotherReplyTarget" : "ArrivalPhoneTarget", new(.34f, .24f, .32f),
                phoneAt + Vector3.Up * .06f, "252b2b",
                reply ? "urman.chapter1:interaction/arrival-answer-mother" : "urman.chapter1:interaction/view-arrival-message",
                reply ? "Ответить маме" : "Сообщение от мамы",
                dialogueId: reply ? "urman.chapter1:dialogue/arrival_mother_reply" : "",
                documentId: reply ? "" : "urman.chapter1:document/arrival-mother-message", rayOnly: true);
        return things;
    }

    internal static void AddFamilyBook(StyleBenchmarkZone house, bool photoWorlds)
    {
        foreach (var job in AddFamilyBookJobs(house, photoWorlds)) job();
    }

    internal static IEnumerable<Action> AddFamilyBookJobs(StyleBenchmarkZone house, bool photoWorlds)
    {
        Node3D book = null!;
        ShaderMaterial paper = null!;
        ArrivalPersonalProps things = null!;
        Aabb support = default;
        Aabb bookBounds = default;
        float clothTop = 0;
        yield return StyleBenchmarkZone.HouseBuildJob("family-book/physical-album", () =>
        {
            // The old-PC presentation imports a second copy of the modular kit after
            // this room has been built. Resolve the actual household table by its
            // owning furniture group, not by a recursive name match across both kits.
            var table = house.GetNode<Node3D>("GeneratedHouseInteriorAct1")
                .FindChildren("*", nameof(MeshInstance3D), true, false)
                .OfType<MeshInstance3D>().Single(mesh => mesh.Name == "HouseInterior_TableTop_LOD0");
            support = PublicBuildingShell.Bounds(house, table);
            var faceTransform = house.GlobalTransform.AffineInverse() * table.GlobalTransform;
            var faces = table.Mesh!.GetFaces().Select(face => faceTransform * face).ToArray();
            // The local .220 × .285 portrait footprint is yawed 90° in the room,
            // so its room-space X/Z extents are .285 × .220.
            var footprint = new[]
            {
                new Vector2(FamilyBookTablePosition.X - FamilyBookDepth * .5f, FamilyBookTablePosition.Y - FamilyBookWidth * .5f),
                new Vector2(FamilyBookTablePosition.X + FamilyBookDepth * .5f, FamilyBookTablePosition.Y - FamilyBookWidth * .5f),
                new Vector2(FamilyBookTablePosition.X - FamilyBookDepth * .5f, FamilyBookTablePosition.Y + FamilyBookWidth * .5f),
                new Vector2(FamilyBookTablePosition.X + FamilyBookDepth * .5f, FamilyBookTablePosition.Y + FamilyBookWidth * .5f),
                FamilyBookTablePosition
            };
            var supportHeights = footprint.Select(point => TableTopHeightAt(
                point, faces, support.Position.Y - .01f, support.End.Y + .01f)).ToArray();
            if (supportHeights.Any(float.IsNaN)
                || supportHeights.Max() - supportHeights.Min() > .002f)
                throw new InvalidOperationException("The family book footprint is not fully supported by the measured TableTop surface.");

            const float clothSurfaceOffset = .004f;
            const float clearance = .001f;
            clothTop = supportHeights.Max() + clothSurfaceOffset;
            bookBounds = new Aabb(
                new(FamilyBookTablePosition.X - FamilyBookDepth * .5f,
                    clothTop + clearance, FamilyBookTablePosition.Y - FamilyBookWidth * .5f),
                new(FamilyBookDepth, FamilyBookThickness, FamilyBookWidth));
            foreach (var mesh in house.FindChildren("*", nameof(MeshInstance3D), true, false)
                         .OfType<MeshInstance3D>()
                         .Where(mesh => mesh.Mesh is not null && mesh.IsVisibleInTree()
                             && mesh.Name != "HouseInterior_TableTop_LOD0" && mesh.Name != "TeaTablecloth"))
            {
                if (OccupiedBounds(house, mesh).Any(bounds => Overlaps(bookBounds, bounds)))
                    throw new InvalidOperationException($"The family book footprint overlaps existing home prop {mesh.GetPath()}.");
            }

            book = new Node3D
            {
                Name = "FamilyTukayBookPresentation",
                Position = new(FamilyBookTablePosition.X,
                    clothTop + clearance + FamilyBookThickness * .5f, FamilyBookTablePosition.Y),
                RotationDegrees = new(0f, FamilyBookPlacementYawDegrees, 0f)
            };
            book.SetMeta("geometryOwner", nameof(ArrivalPersonalProps));
            book.SetMeta("presentationRole", "closed family literary volume; muted cloth cover and visible page block; no invented cover text");
            book.SetMeta("dimensionsMetres", new Vector3(FamilyBookWidth, FamilyBookThickness, FamilyBookDepth));
            book.SetMeta("supportMesh", table.GetPath().ToString());

            things = house.GetNodeOrNull<ArrivalPersonalProps>("ArrivalPersonalThings")
                ?? throw new InvalidOperationException("Home props must be built before the family book is placed.");
            things.AddChild(book);
            var cloth = (StandardMaterial3D)RuralPropMaterials.Surface("cloth", "674b45").Duplicate();
            cloth.ResourceName = "FamilyBook_ClothMetric80mm";
            cloth.Uv1Scale = new(12.5f, 12.5f, 1f);
            cloth.SetMeta("surfaceTileMetres", .08f);
            paper = (ShaderMaterial)PainterlyMaterialLibrary.ForColor("d6ccb3", "paper", sheltered: true).Duplicate();
            const string paperTexturePath = "res://assets/textures/painterly/book_paper_fibers_v1_albedo.png";
            if (ResourceLoader.Exists(paperTexturePath)
                && ResourceLoader.Load<Texture2D>(paperTexturePath) is { } paperTexture)
            {
                paper.SetShaderParameter("albedo_texture", paperTexture);
                paper.SetShaderParameter("has_albedo_texture", true);
                paper.SetShaderParameter("authored_uv_texture", true);
                paper.SetShaderParameter("texture_scale", new Vector2(12.5f, 12.5f));
                // The shared shader amplifies pale albedo; keep the book's quiet ivory tint.
                paper.SetShaderParameter("texture_strength", .10f);
                paper.SetMeta("sourceTexture", paperTexturePath);
                paper.SetMeta("surfaceTileMetres", .08f);
            }
            AddBookPart(book, "LowerClothBoard", new(FamilyBookWidth, .004f, FamilyBookDepth),
                new(0f, -.017f, 0f), cloth, .0015f);
            var pageBlock = RuralPropGeometry.Part(book, "RecessedPageBlock",
                RuralPropGeometry.BevelBox(new(FamilyBookWidth - .010f, .028f, FamilyBookDepth - .010f), .001f),
                Vector3.Zero, paper);
            pageBlock.SetMeta("visualOnly", true);
            var upperClothBoard = new MeshInstance3D
            {
                Name = "UpperClothBoard",
                Position = new(0f, .0162f, 0f),
                RotationDegrees = new(-90f, 0f, 0f),
                Mesh = RuralPropGeometry.BowedPanel(FamilyBookWidth, FamilyBookDepth, .004f, .0015f, .0008f),
                MaterialOverride = cloth
            };
            upperClothBoard.SetMeta("visualOnly", true);
            book.AddChild(upperClothBoard);
            AddBookPart(book, "ClothSpine", new(.020f, .030f, FamilyBookDepth),
                new(-FamilyBookWidth * .5f + .010f, 0f, 0f), cloth, .004f);
            ReplaceWithAuthoredFamilyBook(book, cloth, paper);
            PainterlyMaterialLibrary.DressFamilyBookCover(book);

        });
        if (!photoWorlds) yield break;
        yield return StyleBenchmarkZone.HouseBuildJob("family-book/arrival-targets", () =>
        {

            book.AddChild(new FamilyBookTablePresence { Name = "PhotoWorldFamilyBookTablePresence" });

            // Before the handoff the book is in Aidar's hands. Let him aim at the
            // clear part of the real worktop, not at the outline of an absent book.
            // The open cloth is L-shaped. The photograph and tea tray occupy
            // the right corner, the writing pad and lamp the left end.
            var edge = support.End.Z;
            var patchCentre = new Vector3(.67f, clothTop + .044f, edge - .17f);
            var target = house.MakeInteractionBox("PhotoWorldFamilyBookTarget", new(.44f, .086f, .34f),
                patchCentre, "674b45", "urman.fullgame:interaction/pw-book-handoff",
                "Открыть альбом", rayOnly: true);
            target.AddChild(new CollisionShape3D
            {
                Name = "OpenTablecloth", Position = new Vector3(-.125f, patchCentre.Y, edge - .51f) - patchCentre,
                Shape = new BoxShape3D { Size = new(1.15f, .086f, 1.02f) }
            });
            target.AfterDispatch = async () =>
            {
                var tree = house.GetTree();
                if (tree.GetFirstNodeInGroup("runtime_bridge") is RuntimeBridge bridge
                    && tree.GetFirstNodeInGroup("journal_ui") is JournalUi journal)
                {
                    var session = bridge.SessionIdentity;
                    if (book.GetNodeOrNull<FamilyBookTablePresence>("PhotoWorldFamilyBookTablePresence") is { } presence)
                    {
                        // The book is already opening. Don't advertise a second J press as it lands.
                        presence.AddToGroup("placing_family_book");
                        try
                        {
                            if (!await presence.PlaceForArrivalAsync(bridge)) return false;
                        }
                        finally
                        {
                            if (GodotObject.IsInstanceValid(presence)) presence.RemoveFromGroup("placing_family_book");
                        }
                    }
                    if (!GodotObject.IsInstanceValid(house) || !house.IsInsideTree()
                        || !GodotObject.IsInstanceValid(bridge) || !bridge.IsInsideTree()
                        || !GodotObject.IsInstanceValid(journal) || !journal.IsInsideTree()
                        || session is null || !ReferenceEquals(session, bridge.SessionIdentity)) return false;
                    journal.OpenPhotoBook(bridge, "P-FOREST", physicalOpen: true);
                }
                return await Task.FromResult(true);
            };

            house.MakeInteractionBox("PhotoWorldForestEntryTarget", new(.30f, .08f, .24f),
                book.Position, "4f5148",
                "urman.fullgame:interaction/pw-enter-forest", "Открыть лесной снимок", rayOnly: true);

        });
        WaterChainHomePresence waterChain = null!;
        Vector3 waterEnvelopePosition = default;
        foreach (var job in FindPhotoEnvelopePositionJobs(house, bookBounds, .165f, .115f,
                     FamilyBookPlacementYawDegrees + 104f, position => waterEnvelopePosition = position,
                     role: "water-print", preferred: new Vector2(.28f, -2.06f), clothLift: .004f)) yield return job;
        yield return StyleBenchmarkZone.HouseBuildJob("family-book/water-envelope",
            () => waterChain = BuildWaterChain(house, things, paper, waterEnvelopePosition));
        foreach (var job in BuildHomePrinterJobs(house, things, paper)) yield return job;
        foreach (var job in BuildHousePhotoChainJobs(house, things, paper, waterChain, bookBounds)) yield return job;
        yield return StyleBenchmarkZone.HouseBuildJob("family-book/cellar-photo-box",
            () => BuildCellarPhotoChain(house, things, paper, waterChain));
        yield return StyleBenchmarkZone.HouseBuildJob("home-blue-mitten", () => HomeMittenPresence.Attach(house));
    }

    // Both envelopes retain their measured stock and clearance. The photograph
    // appears on the upper face only once the player has found this original.
    private static void AddEnvelopePrintFace(Node3D print, Texture2D texture, Vector2 size, bool front)
    {
        var face = new MeshInstance3D
        {
            Name = front ? "PrintFront" : "PrintBack",
            Visible = false,
            Position = Vector3.Up * (front ? .0012f : -.0012f),
            RotationDegrees = front ? new(-90f, 0f, 180f) : new(90f, 0f, 0f),
            Mesh = new QuadMesh { Size = size },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = texture,
                Roughness = 1f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps
            }
        };
        face.SetMeta("visualOnly", true);
        face.SetMeta("assetSource", texture.ResourcePath);
        print.AddChild(face);
    }

    // Both prints slide along +Z. Their image plane is at 5.8 mm, so the
    // folded pocket clears the entire stroke, including the wider yard print.
    private static MeshInstance3D AddEnvelopePocket(Node3D envelope, Material paper, float width, float depth, string tint)
    {
        var stock = (ShaderMaterial)paper.Duplicate();
        stock.SetShaderParameter("base_color", Color.FromHtml(tint));
        stock.SetShaderParameter("texture_strength", .24f);
        stock.SetShaderParameter("vertex_pigment", true);
        RuralPropGeometry.Block(envelope, "EnvelopeBody", new(width, .006f, depth), Vector3.Zero, stock, .001f)
            .SetMeta("visualOnly", true);

        using var folds = new SurfaceTool();
        folds.Begin(Mesh.PrimitiveType.Triangles);
        void Panel(Vector3 outward, float tone, params Vector3[] corners)
        {
            void Vertex(Vector3 point, Vector3 normal)
            {
                folds.SetNormal(normal);
                folds.SetUV(new(point.X, point.Z));
                folds.SetColor(new(tone, tone, tone));
                folds.AddVertex(point);
            }
            for (var i = 2; i < corners.Length; ++i)
            {
                var a = corners[0];
                var b = corners[i - 1];
                var c = corners[i];
                if ((b - a).Cross(c - a).Dot(outward) > 0f) (b, c) = (c, b);
                var normal = (c - a).Cross(b - a).Normalized();
                Vertex(a, normal);
                Vertex(b, normal);
                Vertex(c, normal);
            }
        }

        var x = width * .5f - .001f;
        var z = depth * .5f - .001f;
        var corner = new Vector3(x, .0065f, -z);
        var tip = new Vector3(0f, .0072f, .014f);
        var throat = new Vector3(0f, .008f, .033f);
        var crease = Vector3.Back * .003f;
        Panel(Vector3.Up, 1f, corner, new(-x, corner.Y, -z), tip);
        Panel(Vector3.Forward, .60f, corner, new(-x, corner.Y, -z), new(-x, .003f, -z), new(x, .003f, -z));
        foreach (var side in new[] { -1, 1 })
        {
            var start = new Vector3(side * x, corner.Y, -z);
            var lip = new Vector3(side * x, .0065f, z);
            var sideNormal = Vector3.Right * side;
            Panel(sideNormal, .56f, start, lip, new(lip.X, .003f, z), new(start.X, .003f, -z));
            Panel(Vector3.Up, .39f, start, tip, tip + crease, start + crease);
            Panel(Vector3.Up, side < 0 ? .70f : .83f, start + crease, tip + crease, throat - crease, lip - crease);
            Panel(Vector3.Up, .47f, lip - crease, throat - crease, throat, lip);
            Panel(Vector3.Back, .27f, lip, throat, throat + Vector3.Down * .0005f, lip + Vector3.Down * .0005f);
        }
        var flap = RuralPropGeometry.Part(envelope, "EnvelopeFlap", folds.Commit(), Vector3.Zero, stock);
        flap.SetMeta("visualOnly", true);
        return flap;
    }

    // The family envelope with the second print of the old footbridges lies one
    // spot behind the book patch: the grandmother names the place, the player
    // finds the print, she allows the copy, the page is mounted and the open
    // print leads into W02. Windows between those affordances are presentation
    // only; the compiled reactions stay owned by content.
    private static WaterChainHomePresence BuildWaterChain(StyleBenchmarkZone house, ArrivalPersonalProps things,
        Material paper, Vector3 envelopePosition)
    {
        const float envelopeWidth = .165f;
        const float envelopeDepth = .115f;
        // The current family print belongs on the reachable front worktop,
        // beside the book, rather than on the dark tray behind the system unit.
        const float envelopeYawDegrees = FamilyBookPlacementYawDegrees + 104f;
        var support = house.GetNode<Node3D>("GeneratedHouseInteriorAct1")
            .FindChildren("*", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().Single(mesh => mesh.Name == "HouseInterior_TableTop_LOD0");
        var supportTop = PublicBuildingShell.Bounds(house, support).End.Y;

        var yaw = Mathf.DegToRad(envelopeYawDegrees);
        var right = new Vector2(Mathf.Cos(yaw), -Mathf.Sin(yaw));
        var forward = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
        var halfWidth = envelopeWidth * .5f + .006f;
        var halfDepth = envelopeDepth * .5f + .006f;
        var footprint = new List<Vector2> { new(envelopePosition.X, envelopePosition.Z) };
        foreach (var signX in new[] { -1f, 1f })
        foreach (var signZ in new[] { -1f, 1f })
            footprint.Add(new Vector2(envelopePosition.X, envelopePosition.Z)
                + right * (signX * halfWidth) + forward * (signZ * halfDepth));

        var faceTransform = house.GlobalTransform.AffineInverse() * support.GlobalTransform;
        var faces = support.Mesh!.GetFaces().Select(face => faceTransform * face).ToArray();
        var heights = footprint.Select(point => TableTopHeightAt(
            point, faces, supportTop - .01f, supportTop + .01f)).ToArray();
        if (heights.Any(float.IsNaN) || heights.Max() - heights.Min() > .002f)
            throw new InvalidOperationException("The family envelope footprint is not fully supported by the measured tabletop.");

        var envelopeBounds = new Aabb(
            new(footprint.Min(point => point.X), envelopePosition.Y - .004f, footprint.Min(point => point.Y)),
            new(footprint.Max(point => point.X) - footprint.Min(point => point.X), .012f,
                footprint.Max(point => point.Y) - footprint.Min(point => point.Y)));
        foreach (var mesh in house.FindChildren("*", nameof(MeshInstance3D), true, false)
                     .OfType<MeshInstance3D>()
                     .Where(mesh => mesh.Mesh is not null && mesh.IsVisibleInTree()
                         && mesh.Name != "HouseInterior_TableTop_LOD0" && mesh.Name != "TeaTablecloth"
                         && mesh.Name != "HouseInterior_TableTray_LOD0"
                         && mesh.Name != "HouseInterior_TableTray_LOD1"))
        {
            if (OccupiedBounds(house, mesh).Any(bounds => Overlaps(envelopeBounds, bounds)))
                throw new InvalidOperationException($"The family envelope footprint overlaps existing home prop {mesh.GetPath()}.");
        }

        var envelope = new Node3D
        {
            Name = "FamilyWaterEnvelope",
            Position = envelopePosition,
            RotationDegrees = new(0f, envelopeYawDegrees, 0f)
        };
        envelope.SetMeta("geometryOwner", nameof(ArrivalPersonalProps));
        envelope.SetMeta("presentationRole", "family envelope holding the second print of the old footbridges");
        envelope.SetMeta("assetStatus", "family envelope with the P-WATER album front and authored reverse");
        things.AddChild(envelope);
        var flap = AddEnvelopePocket(envelope, paper, envelopeWidth, envelopeDepth, "be9b69");
        flap.AddChild(new Label3D
        {
            Name = "FamilyEnvelopeLabel", Text = "Семейные\nснимки", Font = UrmanUiTheme.HandFont,
            Position = new(0f, .0077f, -.031f), RotationDegrees = new(-90f, 0f, 180f),
            FontSize = 42, PixelSize = .00032f, Width = 400, OutlineSize = 0,
            Shaded = true, DoubleSided = false, Modulate = Color.FromHtml("4f4032")
        });

        var print = new Node3D { Name = "FamilyWaterPrint", Position = new(0f, .0046f, .024f) };
        print.SetMeta("visualOnly", true);
        envelope.AddChild(print);
        var printPaper = new MeshInstance3D
        {
            Name = "PrintPaper",
            Mesh = RuralPropGeometry.BevelBox(new(.126f, .0014f, .090f), .0004f),
            MaterialOverride = paper
        };
        printPaper.SetMeta("visualOnly", true);
        print.AddChild(printPaper);
        if (JournalUi.PhotoBookFrontTexture("P-WATER") is { } waterFront)
            AddEnvelopePrintFace(print, waterFront, new(.120f, .080f), front: true);
        const string printBackPath = "res://assets/textures/photobook/backs-v1/p-water-back.svg";
        if (ResourceLoader.Exists(printBackPath)
            && ResourceLoader.Load<Texture2D>(printBackPath) is { } backTexture)
            AddEnvelopePrintFace(print, backTexture, new(.116f, .080f), front: false);

        var envelopePose = things.Transform * envelope.Transform;
        var source = house.MakeInteractionBox("WaterPhotoSourceTarget", EnvelopeTargetSize(envelopeWidth, envelopeDepth),
            envelopePose.Origin + Vector3.Up * EnvelopeTargetLift, "cfc4a8", "urman.fullgame:interaction/pw-water-photo-source",
            "Достать снимок мостков", rayOnly: true);
        source.Basis = envelopePose.Basis;
        // On a return visit the print is already pulled out. Cover it and the
        // envelope close to the paper so aiming at the cloth beyond them misses.
        var repeatCenter = envelopePose * new Vector3(0f, .012f, .032f);
        var entry = house.MakeInteractionBox("WaterRiverEntryTarget", new(.30f, .036f, .26f),
            repeatCenter, "8fa694", "urman.fullgame:interaction/pw-enter-river",
            "Снова открыть «Дети у мостков»", rayOnly: true);
        var npcAnchor = StyleBenchmarkInteriorFactory.GulsinaTalkAnchor;
        var talk = house.MakeInteractionBox("WaterPlaceTalkTarget", new(.62f, 1.90f, .46f),
            npcAnchor, "6f6257", "urman.fullgame:interaction/pw-water-place-talk",
            "Спросить о мостках",
            dialogueId: "urman.fullgame:dialogue/pw-water-place", rayOnly: true);
        var permission = house.MakeInteractionBox("WaterPhotoPermissionTarget", new(.62f, 1.90f, .46f),
            npcAnchor, "6f6257", "urman.fullgame:interaction/pw-water-photo-permission",
            "Попросить снимок мостков",
            dialogueId: "urman.fullgame:dialogue/pw-water-photo-permission", rayOnly: true);
        // The same әби keeps the later family-file question. Only one of the
        // three boxes at this anchor is projected at a time, so the ray never
        // has to choose between the water chain and the common file.
        var filePermission = house.MakeInteractionBox("CommonFilePermissionTarget", new(.62f, 1.90f, .46f),
            npcAnchor, "6f6257", "urman.fullgame:interaction/pw-common-file-permission",
            "Спросить про снимок Марата",
            dialogueId: "urman.fullgame:dialogue/pw-common-file-permission", rayOnly: true);

        var presence = new WaterChainHomePresence
        {
            Name = "PhotoWorldWaterChainPresence",
            SourceTarget = source,
            RiverEntryTarget = entry,
            TalkTarget = talk,
            PermissionTarget = permission,
            CommonFilePermissionTarget = filePermission,
            TeaTarget = house.GetNodeOrNull<InteractionTarget>("GulsinaNpc"),
            Print = print
        };
        things.AddChild(presence);
        return presence;
    }

    // The return conversation reveals the envelope. Its original stays
    // tucked in until the player examines it at the table.
    private static IEnumerable<Action> BuildHousePhotoChainJobs(StyleBenchmarkZone house, ArrivalPersonalProps things,
        Material paper, WaterChainHomePresence presence, Aabb bookBounds)
    {
        const float envelopeWidth = .165f;
        const float envelopeDepth = .115f;
        const string backPath = "res://assets/textures/photobook/backs-v1/p-house-back.svg";
        const float envelopeYawDegrees = FamilyBookPlacementYawDegrees + 104f;
        Vector3 envelopePosition = default;
        // The nearest patch to the album is underneath the tea tray. Keep
        // the two envelopes separate on the near edge of the tablecloth.
        foreach (var job in FindPhotoEnvelopePositionJobs(house, bookBounds, envelopeWidth, envelopeDepth,
                     envelopeYawDegrees, position => envelopePosition = position,
                     preferred: new Vector2(-.13f, -2.06f), clothLift: .004f)) yield return job;
        yield return StyleBenchmarkZone.HouseBuildJob("family-book/house-envelope", () =>
        {
            var envelope = new Node3D
            {
                Name = "FamilyHousePhotoEnvelope",
                Position = envelopePosition,
                RotationDegrees = new(0f, envelopeYawDegrees, 0f),
                Visible = false
            };
            envelope.SetMeta("geometryOwner", nameof(ArrivalPersonalProps));
            envelope.SetMeta("presentationRole", "family envelope with the yard print");
            envelope.SetMeta("assetStatus", "P-HOUSE album front and authored reverse, artistic acceptance pending");
            things.AddChild(envelope);

            AddEnvelopePocket(envelope, paper, envelopeWidth, envelopeDepth, "669fcc");
            var print = new Node3D { Name = "HousePhotoPrint", Position = new(0f, .0046f, .024f) };
            print.SetMeta("visualOnly", true);
            envelope.AddChild(print);
            var printPaper = new MeshInstance3D
            {
                Name = "PrintPaper",
                Mesh = RuralPropGeometry.BevelBox(new(.150f, .0014f, .100f), .0004f),
                MaterialOverride = paper
            };
            printPaper.SetMeta("visualOnly", true);
            print.AddChild(printPaper);

            if (JournalUi.PhotoBookFrontTexture("P-HOUSE") is { } houseFront)
                AddEnvelopePrintFace(print, houseFront, new(.141f, .094f), front: true);
            var backTexture = ResourceLoader.Load<Texture2D>(backPath)
                ?? throw new InvalidOperationException("The authored P-HOUSE back has not been packaged.");
            AddEnvelopePrintFace(print, backTexture, new(.150f, .100f), front: false);

            var envelopePose = things.Transform * envelope.Transform;
            var entryTargetPosition = envelopePose * new Vector3(0f, .06f, presence.PrintOutLocalZ);
            house.MakeInteractionBox("HousePhotoEntryTarget", new(.30f, .16f, .26f),
                entryTargetPosition, "8fa694", "urman.fullgame:interaction/pw-enter-house",
                "Открыть снимок двора", rayOnly: true);

            var source = house.MakeInteractionBox("HousePhotoSourceTarget", EnvelopeTargetSize(envelopeWidth, envelopeDepth),
                envelopePose.Origin + Vector3.Up * EnvelopeTargetLift, "cfc4a8",
                "urman.fullgame:interaction/pw-house-photo-source", "Узнать старый снимок собственного двора",
                rayOnly: true);
            source.Basis = envelopePose.Basis;
            source.SetPresentationEnabled(false);
            var npcAnchor = StyleBenchmarkInteriorFactory.GulsinaTalkAnchor;
            var homeTalk = house.MakeInteractionBox("FirstWorldHomeTalkTarget", new(.62f, 1.90f, .46f),
                npcAnchor, "6f6257", "urman.fullgame:interaction/pw-first-world-home-talk",
                "Поговорить о первом возвращении из снимка",
                dialogueId: "urman.fullgame:dialogue/pw-first-world-home", rayOnly: true);
            homeTalk.SetPresentationEnabled(false);
            var permission = house.MakeInteractionBox("HousePhotoPermissionTarget", new(.62f, 1.90f, .46f),
                npcAnchor, "6f6257", "urman.fullgame:interaction/pw-house-photo-permission",
                "Попросить семейную копию снимка двора",
                dialogueId: "urman.fullgame:dialogue/pw-house-photo-permission", rayOnly: true);
            permission.SetPresentationEnabled(false);

            presence.HomeReturnTarget = homeTalk;
            presence.HousePhotoSourceTarget = source;
            presence.HousePhotoPermissionTarget = permission;
            presence.HousePhotoEnvelope = envelope;
            presence.HousePhotoPrint = print;
        });
    }

    private static IEnumerable<Action> FindPhotoEnvelopePositionJobs(StyleBenchmarkZone house, Aabb bookBounds,
        float envelopeWidth, float envelopeDepth, float envelopeYawDegrees, Action<Vector3> placed,
        string role = "house-print", Vector2? preferred = null, float clothLift = 0f)
    {
        var marginX = envelopeWidth * .5f + .01f;
        var marginZ = envelopeDepth * .5f + .01f;
        var yaw = Mathf.DegToRad(envelopeYawDegrees);
        var right = new Vector2(Mathf.Cos(yaw), -Mathf.Sin(yaw));
        var forward = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
        var extentX = Math.Abs(right.X) * marginX + Math.Abs(forward.X) * marginZ;
        var extentZ = Math.Abs(right.Y) * marginX + Math.Abs(forward.Y) * marginZ;
        var footprint = new[]
        {
            Vector2.Zero, -right * marginX - forward * marginZ, -right * marginX + forward * marginZ,
            right * marginX - forward * marginZ, right * marginX + forward * marginZ
        };
        foreach (var job in FindFreeTablePatchJobs(house, bookBounds, role, new(extentX, extentZ),
                     new(extentX, extentZ), footprint, .003f + clothLift, .020f,
                     preferred ?? FamilyBookTablePosition, position => placed(position + Vector3.Up * clothLift))) yield return job;
    }

    // The house does not move while these construction jobs run. Snapshot its
    // visible contacts once per search, before creating that search's prop.
    // A later search takes a fresh snapshot, so prior props still block the
    // envelope exactly as before. Candidate order, full triangle support, margins,
    // strict overlap and nearest-preferred-patch tie breaking remain unchanged.
    private static IEnumerable<Action> FindFreeTablePatchJobs(StyleBenchmarkZone house, Aabb bookBounds, string role,
        Vector2 lowInset, Vector2 highInset, Vector2[] footprint, float bottomOffset,
        float height, Vector2 preferred, Action<Vector3> placed)
    {
        Aabb support = default;
        Vector3[] faces = [];
        MeshInstance3D[] meshes = [];
        // The book can still be carried/hidden while this frozen world builds.
        // Its measured table footprint must remain reserved in every route/load.
        var occupied = new List<Aabb> { bookBounds };
        yield return StyleBenchmarkZone.HouseBuildJob("family-book/" + role + "/support", () =>
        {
            var table = house.GetNode<Node3D>("GeneratedHouseInteriorAct1")
                .FindChildren("*", nameof(MeshInstance3D), true, false)
                .OfType<MeshInstance3D>().Single(mesh => mesh.Name == "HouseInterior_TableTop_LOD0");
            support = PublicBuildingShell.Bounds(house, table);
            var transform = house.GlobalTransform.AffineInverse() * table.GlobalTransform;
            faces = table.Mesh!.GetFaces().Select(face => transform * face).ToArray();
            meshes = house.FindChildren("*", nameof(MeshInstance3D), true, false)
                .OfType<MeshInstance3D>()
                .Where(mesh => mesh.Mesh is not null && mesh.IsVisibleInTree()
                    && mesh.Name != "HouseInterior_TableTop_LOD0" && mesh.Name != "TeaTablecloth").ToArray();
        });
        const int boundsBatchSize = 16;
        for (var offset = 0; offset < meshes.Length; offset += boundsBatchSize)
        {
            var first = offset;
            yield return StyleBenchmarkZone.HouseBuildJob("family-book/" + role + "/bounds", () =>
            {
                for (var i = first; i < Math.Min(first + boundsBatchSize, meshes.Length); i++)
                    occupied.AddRange(OccupiedBounds(house, meshes[i]));
            });
        }

        var chosen = Vector3.Zero;
        var found = false;
        var bestDistance = float.PositiveInfinity;
        const float gridStep = .06f;
        const int candidatesPerJob = 16;
        var candidates = new List<Vector2>(candidatesPerJob);
        void Evaluate(Vector2 candidate)
        {
            var points = footprint.Select(offset => candidate + offset).ToArray();
            var heights = points.Select(point => TableTopHeightAt(
                point, faces, support.Position.Y - .01f, support.End.Y + .01f)).ToArray();
            if (heights.Any(float.IsNaN) || heights.Max() - heights.Min() > .002f) return;
            var bounds = new Aabb(
                new(points.Min(point => point.X), heights.Max() + bottomOffset, points.Min(point => point.Y)),
                new(points.Max(point => point.X) - points.Min(point => point.X), height,
                    points.Max(point => point.Y) - points.Min(point => point.Y)));
            if (occupied.Any(other => Overlaps(bounds, other))) return;
            var distance = candidate.DistanceSquaredTo(preferred);
            if (distance >= bestDistance) return;
            bestDistance = distance;
            chosen = new(candidate.X, heights.Max() + .004f, candidate.Y);
            found = true;
        }
        for (var x = support.Position.X + lowInset.X; x <= support.End.X - highInset.X; x += gridStep)
        for (var z = support.Position.Z + lowInset.Y; z <= support.End.Z - highInset.Y; z += gridStep)
        {
            candidates.Add(new(x, z));
            if (candidates.Count < candidatesPerJob) continue;
            var batch = candidates.ToArray();
            candidates.Clear();
            yield return StyleBenchmarkZone.HouseBuildJob("family-book/" + role + "/candidates", () =>
            {
                foreach (var candidate in batch) Evaluate(candidate);
            });
        }
        if (candidates.Count > 0)
        {
            var batch = candidates.ToArray();
            yield return StyleBenchmarkZone.HouseBuildJob("family-book/" + role + "/candidates", () =>
            {
                foreach (var candidate in batch) Evaluate(candidate);
            });
        }
        yield return StyleBenchmarkZone.HouseBuildJob("family-book/" + role + "/placement", () =>
        {
            if (!found) throw new InvalidOperationException($"No supported free table patch remains for {role}.");
            placed(chosen);
        });
    }

    // Left of the CRT on the upstairs desktop. The 36 cm case occupies
    // [-.772,-.412] along the desk, clear of the monitor at -.315 and
    // the edge at -.84. Even with the tray extended it has 23 cm to spare.
    private static IEnumerable<Action> BuildHomePrinterJobs(StyleBenchmarkZone house, ArrivalPersonalProps things,
        Material paper)
    {
        const float bodyWidth = .36f;
        const float bodyDepth = .30f;
        const float bodyHeight = .15f;
        yield return StyleBenchmarkZone.HouseBuildJob("family-book/printer-geometry", () =>
        {
            var printer = new Node3D
            {
                Name = "HomeDeskPrinter",
                Position = StyleBenchmarkInteriorFactory.OnPcDesk(-.592f, 0, -.09f),
                Basis = StyleBenchmarkInteriorFactory.PcBasis
            };
            printer.SetMeta("geometryOwner", nameof(ArrivalPersonalProps));
            printer.SetMeta("presentationRole", "desk printer that turns the authored P-COMMON print into paper");
            printer.SetMeta("assetStatus", "project-original procedural printer; the sheet reuses the authored p-common back artwork");
            things.AddChild(printer);

            var body = new MeshInstance3D
            {
                Name = "PrinterBody",
                Position = new(0f, bodyHeight * .5f, 0f),
                Mesh = RuralPropGeometry.BevelBox(new(bodyWidth, bodyHeight, bodyDepth), .004f),
                MaterialOverride = RuralPropMaterials.Surface("plastic", "c9bfa6")
            };
            body.SetMeta("visualOnly", true);
            printer.AddChild(body);

            var lid = new MeshInstance3D
            {
                Name = "PrinterLidSeam",
                Position = new(0f, bodyHeight + .001f, -.008f),
                Mesh = RuralPropGeometry.BevelBox(new(bodyWidth - .04f, .006f, bodyDepth - .06f), .0015f),
                MaterialOverride = RuralPropMaterials.Surface("plastic", "b3a98f")
            };
            lid.SetMeta("visualOnly", true);
            printer.AddChild(lid);

            var slot = new MeshInstance3D
            {
                Name = "PrinterOutputSlot",
                Position = new(0f, .052f, bodyDepth * .5f),
                Mesh = RuralPropGeometry.BevelBox(new(bodyWidth - .10f, .022f, .012f), .001f),
                MaterialOverride = RuralPropMaterials.Surface("rubber", "3f3a33")
            };
            slot.SetMeta("visualOnly", true);
            printer.AddChild(slot);

            var outputTray = new MeshInstance3D
            {
                Name = "PrinterOutputTray",
                Position = new(0f, .044f, bodyDepth * .5f + .06f),
                Mesh = RuralPropGeometry.BevelBox(new(bodyWidth - .08f, .006f, .12f), .002f),
                MaterialOverride = RuralPropMaterials.Surface("plastic", "bdb397")
            };
            outputTray.SetMeta("visualOnly", true);
            printer.AddChild(outputTray);

            var led = new MeshInstance3D
            {
                Name = "PrinterPowerLed",
                Position = new(.12f, .052f, bodyDepth * .5f + .001f),
                Mesh = new BoxMesh { Size = new(.008f, .004f, .002f) },
                MaterialOverride = PainterlyMaterialLibrary.ForColor("86a86b")
            };
            led.SetMeta("visualOnly", true);
            printer.AddChild(led);

            var sheet = new Node3D { Name = "PrinterSheet", Position = new(0f, .049f, .075f), Visible = false };
            printer.AddChild(sheet);
            var sheetPaper = new MeshInstance3D
            {
                Name = "PrinterSheetPaper",
                Mesh = RuralPropGeometry.BevelBox(new(.148f, .0014f, .100f), .0004f),
                MaterialOverride = paper
            };
            sheetPaper.SetMeta("visualOnly", true);
            sheet.AddChild(sheetPaper);
            const string sheetFrontPath = "res://assets/textures/photobook/p-common-front-v1.png";
            var sheetFrontTexture = ResourceLoader.Load<Texture2D>(sheetFrontPath)
                ?? throw new InvalidOperationException("The P-COMMON front has not been packaged.");
            var front = new MeshInstance3D
            {
                Name = "PrinterSheetFront",
                Position = new(0f, .0011f, 0f),
                RotationDegrees = new(-90f, 0f, 180f),
                Mesh = new QuadMesh { Size = new(.140f, .094f) },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoTexture = sheetFrontTexture,
                    Roughness = 1f,
                    TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps
                }
            };
            front.SetMeta("visualOnly", true);
            front.SetMeta("assetSource", sheetFrontPath);
            front.SetMeta("assetStatus", "project-generated P-COMMON front candidate; author artistic/cultural acceptance pending");
            sheet.AddChild(front);

            const string sheetBackPath = "res://assets/textures/photobook/backs-v1/p-common-back.svg";
            if (ResourceLoader.Exists(sheetBackPath)
                && ResourceLoader.Load<Texture2D>(sheetBackPath) is { } backTexture)
            {
                var backMaterial = new StandardMaterial3D
                {
                    AlbedoTexture = backTexture,
                    Roughness = 1f,
                    TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps
                };
                var back = new MeshInstance3D
                {
                    Name = "PrinterSheetBack",
                    Position = new(0f, -.0011f, 0f),
                    RotationDegrees = new(90f, 0f, 0f),
                    Mesh = new QuadMesh { Size = new(.140f, .094f) },
                    MaterialOverride = backMaterial
                };
                back.SetMeta("visualOnly", true);
                back.SetMeta("assetSource", sheetBackPath);
                back.SetMeta("assetStatus", "authored P-COMMON reverse face on the underside of the printed sheet");
                sheet.AddChild(back);
            }

            var entryPosition = things.Transform * printer.Transform * new Vector3(0f, .08f, .215f);
            var entry = house.MakeInteractionBox("CommonPhotoEntryTarget", new(.18f, .14f, .22f),
                entryPosition, "8fa694", "urman.fullgame:interaction/pw-enter-common",
                "Открыть общий кадр", rayOnly: true);
            entry.SetPresentationEnabled(false);

            printer.AddChild(new HomePrinterPresence
            {
                Name = "HomePrinterPresence",
                Sheet = sheet,
                EntryTarget = entry,
                SheetInLocalZ = .075f,
                SheetOutLocalZ = .215f
            });
        });
    }

    private static void ReplaceWithAuthoredFamilyBook(Node3D book, Material cloth, Material paper)
    {
        const string modelPath = "res://assets/models/photoworlds/family-book-v1.glb";
        if (!ResourceLoader.Exists(modelPath)
            || ResourceLoader.Load<PackedScene>(modelPath) is not { } model) return;
        var authored = model.Instantiate<Node3D>();
        foreach (var mesh in authored.FindChildren("*", nameof(MeshInstance3D), true, false)
                     .OfType<MeshInstance3D>())
        {
            var materialName = mesh.Mesh?.GetSurfaceCount() > 0
                ? mesh.Mesh.SurfaceGetMaterial(0)?.ResourceName : null;
            if (materialName == "cloth") mesh.MaterialOverride = cloth;
            else if (materialName == "paper") mesh.MaterialOverride = paper;
            mesh.SetMeta("visualOnly", true);
            mesh.SetMeta("surfaceUVContract", "metres; texture repeat set by material");
        }
        // The table owns only the measured closed footprint. Pose clips stay idle
        // until a presentation owner supplies room for opening or inspection.
        foreach (var player in authored.FindChildren("*", nameof(AnimationPlayer), true, false)
                     .OfType<AnimationPlayer>())
        {
            player.Autoplay = string.Empty;
            player.Stop();
        }
        foreach (var old in book.GetChildren())
        {
            book.RemoveChild(old);
            old.Free();
        }
        book.AddChild(authored);
        book.SetMeta("assetSource", modelPath);
    }

    private static void AddBookPart(Node3D book, string name, Vector3 size, Vector3 at,
        Material material, float bevel)
    {
        var part = new MeshInstance3D
        {
            Name = name,
            Position = at,
            Mesh = RuralPropGeometry.BevelBox(size, bevel),
            MaterialOverride = material
        };
        part.SetMeta("visualOnly", true);
        book.AddChild(part);
    }

    private static float TableTopHeightAt(Vector2 point, Vector3[] faces, float bottom, float top)
    {
        var from = new Vector3(point.X, top, point.Y);
        var to = new Vector3(point.X, bottom, point.Y);
        var highest = float.NegativeInfinity;
        for (var index = 0; index + 2 < faces.Length; index += 3)
        {
            var intersection = Geometry3D.SegmentIntersectsTriangle(from, to,
                faces[index], faces[index + 1], faces[index + 2]);
            if (intersection.VariantType != Variant.Type.Nil)
                highest = Math.Max(highest, intersection.AsVector3().Y);
        }
        return float.IsNegativeInfinity(highest) ? float.NaN : highest;
    }

    private static IEnumerable<Aabb> OccupiedBounds(Node3D house, MeshInstance3D mesh)
    {
        if (!mesh.HasMeta("roomMemberBounds"))
        {
            yield return PublicBuildingShell.Bounds(house, mesh);
            yield break;
        }
        var members = mesh.GetMeta("roomMemberBounds").AsVector3Array();
        var local = house.GlobalTransform.AffineInverse() * mesh.GlobalTransform;
        for (int i = 0; i < members.Length; i += 2)
            yield return local * new Aabb(members[i], members[i+1]);
    }

    private static bool Overlaps(Aabb first, Aabb second) =>
        first.Position.X < second.End.X && first.End.X > second.Position.X
        && first.Position.Y < second.End.Y && first.End.Y > second.Position.Y
        && first.Position.Z < second.End.Z && first.End.Z > second.Position.Z;

    private static void Box(Node3D parent, string name, Vector3 size, Vector3 at, string color, string surface = "")
    {
        var mesh = new MeshInstance3D
        {
            Name = name, Position = at, Mesh = new BoxMesh { Size = size },
            MaterialOverride = PainterlyMaterialLibrary.ForColor(color, surface)
        };
        mesh.SetMeta("visualOnly", true);
        parent.AddChild(mesh);
    }
}
