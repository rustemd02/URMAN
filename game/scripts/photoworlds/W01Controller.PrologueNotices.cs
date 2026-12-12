using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private const string NoticesTexturePath = "res://assets/textures/prologue/stop_notices_v2.png";
    private MeshInstance3D? _noticeSheet;

    private void BuildPrologueNotices()
    {
        if (_stop?.GetNodeOrNull<Node3D>("Shelter") is not { } shelter) return;
        if (shelter.GetNodeOrNull<Node3D>("LayeredNotices") is not null) return;

        var board = new Node3D { Name = "LayeredNotices" };
        shelter.AddChild(board);

        var frame = new StandardMaterial3D
        {
            AlbedoColor = new Color("594a39"), Roughness = .96f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        void Rail(string name, Vector3 size, Vector3 at)
        {
            board.AddChild(new MeshInstance3D
            {
                Name = name, Mesh = new BoxMesh { Size = size }, Position = at,
                MaterialOverride = frame, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        Rail("NoticeboardBacking", new Vector3(2.48f, 1.38f, .075f), new Vector3(0f, 1.61f, -.402f));
        Rail("NoticeboardTopRail", new Vector3(2.55f, .075f, .09f), new Vector3(0f, 2.29f, -.385f));
        Rail("NoticeboardBottomRail", new Vector3(2.55f, .07f, .09f), new Vector3(0f, .93f, -.385f));
        Rail("NoticeboardLeftRail", new Vector3(.075f, 1.4f, .09f), new Vector3(-1.24f, 1.61f, -.385f));
        Rail("NoticeboardRightRail", new Vector3(.075f, 1.4f, .09f), new Vector3(1.24f, 1.61f, -.385f));

        if (LoadNoticeArt() is { } art)
        {
            var imageMaterial = new StandardMaterial3D
            {
                AlbedoTexture = art, Roughness = .98f, MetallicSpecular = .07f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            };
            board.AddChild(_noticeSheet = new MeshInstance3D
            {
                Name = "PrintedNoticeSheet", Mesh = new QuadMesh { Size = new Vector2(2.39f, 1.32f) },
                Position = new Vector3(0f, 1.61f, -.348f), MaterialOverride = imageMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        else GD.PushWarning($"Could not load prologue notice art: {NoticesTexturePath}");

    }

    private static Texture2D? LoadNoticeArt()
    {
        if (ResourceLoader.Exists(NoticesTexturePath)
            && ResourceLoader.Load<Texture2D>(NoticesTexturePath) is { } imported)
            return imported;

        // The game can launch before Godot has generated the .import sidecar.
        var sourcePath = ProjectSettings.GlobalizePath(NoticesTexturePath);
        var image = Image.LoadFromFile(sourcePath);
        if (image.IsEmpty()) return null;
        image.Convert(Image.Format.Rgba8);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
