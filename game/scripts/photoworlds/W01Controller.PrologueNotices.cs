using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    /// <summary>
    /// A lived-in village noticeboard. The paper layer suggests a long history
    /// without dates, named people, or a single story tying every notice together.
    /// Call after BuildPrologueStop.
    /// </summary>
    private void BuildPrologueNotices()
    {
        if (_stop?.GetNodeOrNull<Node3D>("Shelter") is not { } shelter) return;
        if (shelter.GetNodeOrNull<Node3D>("LayeredNotices") is not null) return;

        var board = new Node3D { Name = "LayeredNotices" };
        shelter.AddChild(board);

        StandardMaterial3D Surface(string color, float roughness = .96f, float metallic = 0f)
            => new()
            {
                AlbedoColor = Color.FromHtml(color),
                Roughness = roughness,
                Metallic = metallic,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };

        MeshInstance3D Block(string name, Vector3 size, Vector3 at, Material material,
            Vector3? rotation = null, Node3D? parent = null)
        {
            var mesh = new MeshInstance3D
            {
                Name = name,
                Mesh = new BoxMesh { Size = size },
                Position = at,
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            if (rotation is { } euler) mesh.Rotation = euler;
            (parent ?? board).AddChild(mesh);
            return mesh;
        }

        // A faded fibreboard backing and a mismatched timber surround sit over
        // the shelter's original painted concrete wall.
        Block("NoticeboardBacking", new Vector3(3.2f, 1.78f, .075f),
            new Vector3(0f, 1.405f, -.402f), Surface("594b3d"));
        var surround = Surface("725c46");
        var wornPaint = Surface("87918d");
        Block("NoticeboardTopRail", new Vector3(3.28f, .075f, .09f),
            new Vector3(0f, 2.29f, -.385f), surround);
        Block("NoticeboardBottomRail", new Vector3(3.28f, .07f, .09f),
            new Vector3(0f, .52f, -.385f), surround);
        Block("NoticeboardLeftRail", new Vector3(.075f, 1.81f, .09f),
            new Vector3(-1.64f, 1.405f, -.385f), surround);
        Block("NoticeboardRightRail", new Vector3(.075f, 1.81f, .09f),
            new Vector3(1.64f, 1.405f, -.385f), surround);
        Block("OldPaintGhost", new Vector3(.47f, .032f, .004f),
            new Vector3(-1.18f, .72f, -.359f), wornPaint, new Vector3(0f, 0f, -.11f));

        var printed = UrmanUiTheme.DisplayRegularFont;
        var heading = UrmanUiTheme.DisplayFont;
        var hand = UrmanUiTheme.HandFont;

        Node3D Poster(string name, Vector2 center, Vector2 size, float depth, float lean,
            string paperColor, string headline, string body, bool handwritten, bool old,
            string? footer = null)
        {
            var sheet = new Node3D
            {
                Name = name,
                Position = new Vector3(center.X, center.Y, depth),
                Rotation = new Vector3(0f, 0f, lean)
            };
            board.AddChild(sheet);
            var paper = Surface(paperColor);
            Block("Paper", new Vector3(size.X, size.Y, old ? .011f : .008f),
                Vector3.Zero, paper, parent: sheet);

            // Slightly uneven ink rules and one broad, visibly faded fold.
            var fadedInk = Surface(old ? "a99b7c" : "a69b83");
            Block("Rule", new Vector3(size.X * .82f, .009f, .0025f),
                new Vector3(0f, size.Y * .29f, .007f), fadedInk,
                new Vector3(0f, 0f, -.008f), sheet);
            if (old)
            {
                Block("Fold", new Vector3(size.X * .88f, .006f, .002f),
                    new Vector3(0f, -size.Y * .15f, .0075f), fadedInk, parent: sheet);
                Block("WaterStain", new Vector3(size.X * .11f, size.Y * .34f, .0015f),
                    new Vector3(size.X * .37f, -size.Y * .24f, .007f), Surface("c5b794"), parent: sheet);
                // Soft, irregular-looking remnants where a previous sheet tore away.
                Block("TornCorner", new Vector3(size.X * .15f, .025f, .0015f),
                    new Vector3(-size.X * .34f, size.Y * .47f, .007f), Surface("877457"),
                    new Vector3(0f, 0f, -.055f), sheet);
            }

            var headingLabel = new Label3D
            {
                Name = "Headline",
                Text = headline,
                Position = new Vector3(0f, size.Y * .33f, .012f),
                RotationDegrees = new Vector3(0f, 180f, 0f),
                Font = handwritten ? UrmanUiTheme.HandBoldFont : heading,
                FontSize = handwritten ? 51 : old ? 48 : 54,
                PixelSize = handwritten ? .00079f : .00083f,
                Width = Mathf.RoundToInt(size.X * (handwritten ? 940f : 900f)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                OutlineSize = 0,
                Shaded = false,
                DoubleSided = false,
                Modulate = old ? new Color(.30f, .27f, .22f) : new Color(.18f, .18f, .16f),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            };
            sheet.AddChild(headingLabel);

            var copy = new Label3D
            {
                Name = handwritten ? "HandwrittenCopy" : "PrintedCopy",
                Text = body,
                Position = new Vector3(0f, size.Y * .005f, .0125f),
                RotationDegrees = new Vector3(0f, 180f, 0f),
                Font = handwritten ? hand : printed,
                FontSize = handwritten ? 43 : old ? 39 : 40,
                PixelSize = handwritten ? .00069f : .00070f,
                Width = Mathf.RoundToInt(size.X * 880f),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                OutlineSize = 0,
                Shaded = false,
                DoubleSided = false,
                Modulate = old ? new Color(.35f, .31f, .25f) : new Color(.25f, .23f, .20f),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            };
            sheet.AddChild(copy);

            if (!string.IsNullOrWhiteSpace(footer))
            {
                sheet.AddChild(new Label3D
                {
                    Name = "MarginalNote",
                    Text = footer,
                    Position = new Vector3(size.X * .30f, -size.Y * .37f, .013f),
                    RotationDegrees = new Vector3(0f, 180f, handwritten ? -5f : 0f),
                    Font = handwritten ? hand : printed,
                    FontSize = 31,
                    PixelSize = .00062f,
                    Width = Mathf.RoundToInt(size.X * .47f * 760f),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    OutlineSize = 0,
                    Shaded = false,
                    DoubleSided = false,
                    Modulate = old ? new Color(.39f, .33f, .25f) : new Color(.35f, .31f, .25f)
                });
            }

            var pin = Surface(old ? "796846" : "777b76", .54f, .46f);
            foreach (var side in new[] { -.39f, .39f })
            {
                var tack = new MeshInstance3D
                {
                    Name = "Thumbtack",
                    Mesh = new SphereMesh { Radius = .022f, Height = .036f, RadialSegments = 7, Rings = 4 },
                    Position = new Vector3(size.X * side, size.Y * .44f, .025f),
                    MaterialOverride = pin,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                sheet.AddChild(tack);
            }
            return sheet;
        }

        // Old notices sit against the board; newer requests overlap them,
        // creating a believable accumulation instead of a uniform UI grid.
        Poster("OldTatarSearch", new Vector2(-1.12f, 1.56f), new Vector2(.88f, 1.32f),
            -.345f, -.035f, "c4b38c",
            "ЭЗЛӘҮ",
            "Абыем югалды.\nУрманга киткән иде.\nӨйгә кайтмады.\n\nТатарская АССР",
            true, true, "сораштырабыз");
        Poster("OldForestSearch", new Vector2(-.34f, 1.80f), new Vector2(.84f, .83f),
            -.327f, .042f, "d2c49f",
            "РОЗЫСК",
            "Ушёл в лес за дровами.\nДомой не вернулся.\nСпросить у лесной дороги.",
            false, true, "у сторожки спрашивали");
        Poster("HandwrittenFamilyNotice", new Vector2(-.32f, .91f), new Vector2(.91f, .65f),
            -.302f, -.055f, "e3d8b8",
            "Ищем отца",
            "Урман юлы белән\nавыл ягына чыккан.\nӨйгә кайтмады.",
            true, false, "Күрсәгез, хәбәр итегез");
        Poster("WeatheredBrotherNotice", new Vector2(.47f, 1.60f), new Vector2(.94f, 1.22f),
            -.291f, .028f, "d8ccae",
            "ПРОПАЛ БРАТ",
            "Последний раз его видели\nу старой лесной дороги.\n\nКто знает, где он,\nпередайте семье.",
            false, true, "пока не нашли");
        Poster("RecentSearchNotice", new Vector2(1.14f, 1.83f), new Vector2(.74f, .79f),
            -.276f, -.064f, "f0e9d8",
            "ИЩЕМ МАТЬ",
            "Из дома вышла одна.\nИскать начали у родника.\n\nЕсли встретите,\nпожалуйста, позвоните.",
            false, false, "семья ждёт");
        Poster("WoodForSale", new Vector2(.98f, 1.06f), new Vector2(.73f, .67f),
            -.264f, .047f, "e8dfc9",
            "УТЫН САТАМ",
            "Каен утыны.\nӨйгә китерәбез.\n\nБерёзовые дрова\nс доставкой.",
            true, false);
        Poster("EverydayRepairs", new Vector2(-1.16f, 1.98f), new Vector2(.78f, .54f),
            -.252f, .019f, "ece3cd",
            "РЕМОНТ ПЕЧЕЙ",
            "Кладка и чистка труб.\nСпросить в деревне.",
            false, false);
        Poster("SmallHandwrittenSearch", new Vector2(.03f, 1.31f), new Vector2(.67f, .68f),
            -.245f, -.04f, "eee2c3",
            "КТО ВИДЕЛ?",
            "Дустыбызны эзлибез.\nУрман янында югалды.",
            true, false, "очень ждём");
        Poster("FoundDogNotice", new Vector2(1.23f, 1.27f), new Vector2(.65f, .59f),
            -.23f, .035f, "d7c89e",
            "ТАБЫЛГАН ЭТ",
            "Муены ак, үзе кара.\nКибет янында көтә.",
            true, true);
    }
}
