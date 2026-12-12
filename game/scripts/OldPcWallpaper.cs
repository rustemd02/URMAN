using Godot;

namespace Urman.Godot;

public partial class OldPcWallpaper : Control
{
    private const string Summer = "res://assets/textures/mansur_summer.png";
    private Texture2D _summer = null!;
    private Texture2D? _alternative;
    internal void SetPhoto(Texture2D? photo)
    {
        _alternative = photo;
        if (IsInsideTree()) BabaiComputer.SetDesktopPhoto(this, photo ?? _summer);
        QueueRedraw();
    }
    internal static Texture2D LoadPhoto(string path) => ResourceLoader.Exists(path)
        ? GD.Load<Texture2D>(path)
        : ImageTexture.CreateFromImage(Image.LoadFromFile(path));

    public override void _Ready()
    {
        // A source-tree launch may precede the editor's first texture import.
        _summer = LoadPhoto(Summer);
        Resized += QueueRedraw;
    }

    public override void _Draw()
    {
        if (_summer == null || Size.X <= 0 || Size.Y <= 0) return;
        var texture = _alternative ?? _summer;
        var source = texture.GetSize();
        var crop = Size / Math.Max(Size.X/source.X,Size.Y/source.Y);
        DrawTextureRectRegion(texture,new Rect2(Vector2.Zero,Size),new Rect2((source-crop)*.5f,crop));
        // Keep white captions legible even above the sunlit part of the meadow.
        var shade = new Color("06224b40");
        DrawPolygon([new(0,0),new(Size.X*.32f,0),new(Size.X*.32f,Size.Y),new(0,Size.Y)],
            [shade,Colors.Transparent,Colors.Transparent,shade]);
    }
}
