using System;
using System.Linq;
using Godot;

namespace Urman.Godot;

internal partial class ArrivalPersonalProps
{
    private const float CellarPhotoStockThickness = .0014f;
    private const float CellarPhotoBackOffset = .0012f;
    private const float CellarPhotoStackGap = .001f;

    private static void BuildCellarPhotoChain(StyleBenchmarkZone house, ArrivalPersonalProps things,
        Material paper, WaterChainHomePresence presence)
    {
        const float boxWidth = .22f;
        const float boxDepth = .24f;
        const float boxSideHeight = .064f;
        const float boxBottomThickness = .008f;
        const float boxLidThickness = .010f;

        var shelfBody = house.GetNode<StaticBody3D>("FamilyPhotoShelf");
        var shelf = shelfBody.GetNode<MeshInstance3D>("Visible");
        var shelfBounds = PublicBuildingShell.Bounds(house, shelf);
        var shelfTransform = house.GlobalTransform.AffineInverse() * shelf.GlobalTransform;
        var shelfFaces = shelf.Mesh!.GetFaces().Select(face => shelfTransform * face).ToArray();
        // Leave the near end for the box. Its open lid clears the turning
        // photograph, and the cellar print can slide out onto the shelf.
        var boxCenter = new Vector2(shelfBounds.End.X - .21f, shelfBounds.End.Z - .235f);
        const float supportMargin = .003f;
        var supportPoints = new[]
        {
            boxCenter,
            boxCenter + new Vector2(-boxWidth * .5f - supportMargin, -boxDepth * .5f - supportMargin),
            boxCenter + new Vector2(-boxWidth * .5f - supportMargin, boxDepth * .5f + supportMargin),
            boxCenter + new Vector2(boxWidth * .5f + supportMargin, -boxDepth * .5f - supportMargin),
            boxCenter + new Vector2(boxWidth * .5f + supportMargin, boxDepth * .5f + supportMargin)
        };
        var supportHeights = supportPoints.Select(point => TableTopHeightAt(
            point, shelfFaces, shelfBounds.Position.Y - .01f, shelfBounds.End.Y + .01f)).ToArray();
        if (supportHeights.Any(float.IsNaN) || supportHeights.Max() - supportHeights.Min() > .002f)
            throw new InvalidOperationException("The family photo box footprint is not fully supported by the measured FamilyPhotoShelf surface.");

        var boxBaseY = supportHeights.Max();
        var boxBounds = new Aabb(
            new(boxCenter.X - boxWidth * .5f, boxBaseY, boxCenter.Y - boxDepth * .5f),
            new(boxWidth, boxSideHeight + boxLidThickness + .004f, boxDepth));
        foreach (var mesh in house.FindChildren("*", nameof(MeshInstance3D), true, false)
                     .OfType<MeshInstance3D>()
                     .Where(mesh => mesh.Mesh is not null && mesh.IsVisibleInTree()
                         && !ReferenceEquals(mesh, shelf)
                         && !(mesh.GetParent() is StaticBody3D body
                             && (body.Name == "FamilyPhotoShelfBracketRear"
                                 || body.Name == "FamilyPhotoShelfBracketFront"))))
        {
            if (OccupiedBounds(house, mesh).Any(bounds => Overlaps(boxBounds, bounds)))
                throw new InvalidOperationException($"The family photo box overlaps existing home prop {mesh.GetPath()}.");
        }

        var box = new Node3D
        {
            Name = "FamilyPhotoBoxPresentation",
            Position = new(boxCenter.X, boxBaseY, boxCenter.Y)
        };
        box.SetMeta("geometryOwner", nameof(ArrivalPersonalProps));
        box.SetMeta("presentationRole", "small family photo box seated on the authored shelf; compiled facts own its open state");
        box.SetMeta("storedSource", "Семейный альбом Гөлсинә; контактный отпечаток S-PHOTOGRAPHER остаётся в семье, разрешённая копия попадает в книгу");
        box.SetMeta("dimensionsMetres", new Vector3(boxWidth, boxSideHeight + boxLidThickness, boxDepth));
        box.SetMeta("supportMesh", shelf.GetPath().ToString());
        box.SetMeta("assetStatus", "project-original box; no unproduced photo front art is synthesized");
        things.AddChild(box);

        var wood = RuralPropMaterials.Surface("plywood", "fff5df");
        var edging = RuralPropMaterials.Surface("plywood", "ba8a65");
        var brass = RuralPropMaterials.Surface("brass");
        const float sideHeight = boxSideHeight - boxBottomThickness;
        const float sideY = boxBottomThickness + sideHeight * .5f;
        const float sideX = boxWidth * .5f - .006f;
        RuralPropGeometry.Block(box, "BoxBottom", new(boxWidth, boxBottomThickness, boxDepth),
            new(0f, boxBottomThickness * .5f, 0f), edging, .0015f);
        RuralPropGeometry.Block(box, "BoxBack", new(boxWidth - .004f, sideHeight, .008f),
            new(0f, sideY, -boxDepth * .5f + .004f), wood, .001f);
        RuralPropGeometry.Block(box, "BoxLeft", new(.008f, sideHeight, boxDepth - .008f),
            new(-sideX, sideY, .004f), wood, .001f);
        RuralPropGeometry.Block(box, "BoxRight", new(.008f, sideHeight, boxDepth - .008f),
            new(sideX, sideY, .004f), wood, .001f);
        // The sliding print crosses the front at 15–17 mm above the shelf.
        RuralPropGeometry.Block(box, "BoxFrontLip", new(boxWidth - .020f, .004f, .008f),
            new(0f, .010f, boxDepth * .5f - .004f), edging, .0008f);

        var lidPivot = new Node3D
        {
            Name = "FamilyPhotoBoxLid",
            Position = new(0f, boxSideHeight, -boxDepth * .5f + .004f)
        };
        box.AddChild(lidPivot);
        const float lidStock = boxLidThickness - .002f;
        const float lidZ = boxDepth * .5f - .004f;
        RuralPropGeometry.Block(lidPivot, "BoxLid", new(boxWidth, lidStock, boxDepth),
            new(0f, lidStock * .5f, lidZ), wood, .002f);
        // Recess the apron so its lower edge stays inside the footprint on opening.
        RuralPropGeometry.Block(lidPivot, "BoxFrontApron", new(boxWidth - .022f, .042f, .007f),
            new(0f, -.021f, boxDepth - .0115f), wood, .001f);
        foreach (var sign in new[] { -1, 1 })
        {
            var side = sign < 0 ? "Left" : "Right";
            var joint = lidPivot.Position;
            RuralPropGeometry.Part(box, side + "HingeLeaf",
                RuralPropGeometry.ChamferBox(new(.0015f, .021f, .013f), .0005f),
                joint + new Vector3(sign * .10875f, -.0105f, .003f), brass);
            RuralPropGeometry.Tube(box, side + "HingePin", joint + Vector3.Right * (sign * .103f),
                joint + Vector3.Right * (sign * .110f), .0035f, brass, 12);
        }

        // Empty photo corners and a lighter patch where a print shielded the
        // card from daylight. No photograph or caption is visible on the lid.
        RuralPropGeometry.Part(lidPivot, "LidPrintMount",
            RuralPropGeometry.ChamferBox(new(.138f, .0012f, .116f), .0003f),
            new(0f, lidStock + .0006f, lidZ), PainterlyMaterialLibrary.ForColor("b89c74", "paper", sheltered: true));
        RuralPropGeometry.Part(lidPivot, "LidUnfadedStock",
            RuralPropGeometry.ChamferBox(new(.124f, .0004f, .102f), .00015f),
            new(0f, lidStock + .0014f, lidZ), paper);
        using var corners = new SurfaceTool();
        corners.Begin(Mesh.PrimitiveType.Triangles);
        corners.SetNormal(Vector3.Up);
        foreach (var x in new[] { -1, 1 })
        foreach (var z in new[] { -1, 1 })
        {
            var tip = new Vector3(x * .071f, boxLidThickness, lidZ + z * .060f);
            var a = tip - Vector3.Right * (x * .026f);
            var b = tip - Vector3.Back * (z * .026f);
            corners.AddVertex(tip);
            corners.AddVertex(x == z ? a : b);
            corners.AddVertex(x == z ? b : a);
        }
        RuralPropGeometry.Part(lidPivot, "LidPrintCorners", corners.Commit(), Vector3.Zero, edging);

        var photographerCardY = boxBottomThickness + .001f;
        var handCardY = photographerCardY + CellarPhotoStockThickness + CellarPhotoBackOffset + CellarPhotoStackGap;
        var cellarCardY = handCardY + CellarPhotoStockThickness + CellarPhotoBackOffset + CellarPhotoStackGap;
        var handCard = BuildCellarBackCard(box, "HandPhotoCard",
            new(0f, handCardY, -.054f),
            "res://assets/textures/photobook/backs-v1/s-hand-back.svg",
            "S-HAND", paper, "authored S-HAND reverse");
        handCard.Visible = false;
        // Until the print is packaged, leave the original reverse facing up.
        if (JournalUi.PhotoBookFrontTexture("S-HAND") is { } handTexture)
        {
            AddCellarPhotoFront(handCard, handTexture.ResourcePath, handTexture, backOnUnderside: true);
            handCard.SetMeta("presentationRole", "physical S-HAND print with the family inscription underneath");
            handCard.SetMeta("assetStatus", "S-HAND front and authored reverse");
        }
        var cellarCard = BuildCellarBackCard(box, "CellarPhotoCard",
            new(0f, cellarCardY, .055f),
            "res://assets/textures/photobook/backs-v1/p-cellar-back.svg",
            "P-CELLAR", paper, "authored reverse face; project-generated front candidate attached, acceptance pending");
        cellarCard.Visible = false;
        const string cellarFrontPath = "res://assets/textures/photobook/p-cellar-front-v1.png";
        var cellarFrontTexture = ResourceLoader.Load<Texture2D>(cellarFrontPath)
            ?? throw new InvalidOperationException("The P-CELLAR front has not been packaged.");
        var cellarFront = AddCellarPhotoFront(cellarCard, cellarFrontPath, cellarFrontTexture, backOnUnderside: true);
        cellarFront.SetMeta("assetStatus", "project-generated P-CELLAR front candidate; author artistic/cultural acceptance pending");
        cellarCard.SetMeta("presentationRole", "physical two-sided P-CELLAR print; front faces up, authored reverse is on the underside");
        var photographerCard = BuildCellarBackCard(box, "PhotographerPhotoCard",
            new(0f, photographerCardY, -.010f),
            "res://assets/textures/photobook/backs-v1/s-photographer-back.svg",
            "S-PHOTOGRAPHER", paper, "Golsina's second view of the summer window, with the striped linen still on its hooks");
        const string photographerFrontPath = JournalUi.SPhotographerFrontImagePath;
        var photographerFrontTexture = ResourceLoader.Load<Texture2D>(photographerFrontPath)
            ?? throw new InvalidOperationException("The S-PHOTOGRAPHER front has not been packaged.");
        // The existing gated back overlays the front only after its caption is read.
        AddCellarPhotoFront(photographerCard, photographerFrontPath, photographerFrontTexture, backOnUnderside: false);
        photographerCard.SetMeta("presentationRole", "physical S-PHOTOGRAPHER front; authored back presentation remains caption-gated");
        photographerCard.Visible = false;
        photographerCard.GetNode<MeshInstance3D>("PhotoBack").Visible = false;

        var familySource = house.MakeInteractionBox("FamilyBoxSourceTarget", new(.27f, .20f, .29f),
            box.Position + new Vector3(0f, .060f, 0f), "765842",
            "urman.fullgame:interaction/pw-family-box-source", "Открыть семейный ящик со снимками", rayOnly: true);
        familySource.SetPresentationEnabled(false);
        var cellarSource = house.MakeInteractionBox("CellarPhotoSourceTarget", new(.20f, .12f, .15f),
            box.Position + new Vector3(0f, .030f, .055f), "cfc4a8",
            "urman.fullgame:interaction/pw-cellar-photo-source", "Найти снимок перед уборкой", rayOnly: true);
        cellarSource.SetPresentationEnabled(false);

        var npcAnchor = StyleBenchmarkInteriorFactory.GulsinaTalkAnchor;
        var familyPermission = house.MakeInteractionBox("FamilyBoxPermissionTarget", new(.62f, 1.90f, .46f),
            npcAnchor, "6f6257", "urman.fullgame:interaction/pw-family-box-permission",
            "Попросить разрешение сохранить семейный снимок", rayOnly: true);
        familyPermission.SetPresentationEnabled(false);
        var cellarPermission = house.MakeInteractionBox("CellarPhotoPermissionTarget", new(.62f, 1.90f, .46f),
            npcAnchor, "6f6257", "urman.fullgame:interaction/pw-cellar-photo-permission",
            "Попросить разрешение на снимок перед уборкой", rayOnly: true);
        cellarPermission.SetPresentationEnabled(false);

        presence.FamilyBoxSourceTarget = familySource;
        presence.FamilyBoxPermissionTarget = familyPermission;
        presence.CellarPhotoSourceTarget = cellarSource;
        presence.CellarPhotoPermissionTarget = cellarPermission;
        presence.FamilyBoxLid = lidPivot;
        presence.HandPhotoCard = handCard;
        presence.CellarPhotoCard = cellarCard;
        presence.PhotographerPhotoCard = photographerCard;
    }

    private static MeshInstance3D AddCellarPhotoFront(Node3D card, string path, Texture2D texture, bool backOnUnderside)
    {
        var back = card.GetNode<MeshInstance3D>("PhotoBack");
        var front = new MeshInstance3D
        {
            Name = "PhotoFront",
            Position = Vector3.Up * (CellarPhotoBackOffset - .0002f),
            Basis = back.Basis,
            Mesh = back.Mesh,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = texture,
                Roughness = 1f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps
            }
        };
        front.SetMeta("visualOnly", true);
        front.SetMeta("assetSource", path);
        card.AddChild(front);
        if (backOnUnderside)
        {
            back.Position = Vector3.Down * CellarPhotoBackOffset;
            back.RotationDegrees = new(90f, 0f, 0f);
        }
        return front;
    }

    private static Node3D BuildCellarBackCard(Node3D parent, string name, Vector3 position,
        string backPath, string photoId, Material paper, string assetStatus)
    {
        var texture = ResourceLoader.Load<Texture2D>(backPath)
            ?? throw new InvalidOperationException($"The authored {photoId} back has not been packaged.");
        var card = new Node3D { Name = name, Position = position };
        card.SetMeta("presentationRole", $"physical {photoId} photo card; authored back only");
        card.SetMeta("assetStatus", assetStatus);
        card.SetMeta("photoId", photoId);
        parent.AddChild(card);
        var stock = RuralPropGeometry.Part(card, "PhotoStock",
            RuralPropGeometry.BevelBox(new(.150f, CellarPhotoStockThickness, .100f), .0004f), Vector3.Zero, paper);
        stock.SetMeta("visualOnly", true);
        var back = new MeshInstance3D
        {
            Name = "PhotoBack",
            Position = Vector3.Up * CellarPhotoBackOffset,
            RotationDegrees = new(-90f, 0f, 180f),
            Mesh = new QuadMesh { Size = new(.150f, .100f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = texture,
                Roughness = 1f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps
            }
        };
        back.SetMeta("visualOnly", true);
        back.SetMeta("assetSource", backPath);
        back.SetMeta("assetStatus", assetStatus);
        card.AddChild(back);
        return card;
    }
}
