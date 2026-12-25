using Godot;

namespace Urman.Godot;

// Local rereading only. No campaign flags, solid bodies or gameplay random stream.
internal static class Superorganism
{
    internal static void Paint(Node3D wall, Vector3 at, float yaw, float roll, float width,
        string words, string ink = "751b19")
    {
        var tag = new Node3D { Name = "Chalk", Position = at, RotationDegrees = new(0, yaw, roll) };
        wall.AddChild(tag);
        Write(tag, words, width, ink);
    }

    internal static void Note(Node3D parent, Vector3 at, Vector3 tilt, float width, params string[] slips)
    {
        var paper = new Node3D { Name = "LooseNote", Position = at, RotationDegrees = tilt };
        parent.AddChild(paper);
        var height = width * .62f;
        RuralPropGeometry.Block(paper, "Paper", new(width, height, .002f), Vector3.Zero,
            new StandardMaterial3D { AlbedoColor = new("f4e3b4"), Roughness = 1 }, .0004f);
        RuralPropGeometry.Block(paper, "Tape", new(width * .29f, .036f, .002f),
            new(0, height * .48f, .002f), new StandardMaterial3D { AlbedoColor = new("c7aa72") },
            .0004f, new(0, 0, -6));
        var words = slips[System.Random.Shared.Next(slips.Length)];
        Write(paper, words, width * .91f, "282837", height * .81f);
        var read = new InteractionTarget
        {
            Name = "ReadSlip", InteractionId = "urman.fullgame:local/read-slip", Prompt = "Прочитать записку",
            CollisionLayer = 4, CollisionMask = 0, ShowPromptInPrologue = true,
            PresentationRepeatAvailable = () => true,
            PresentationGate = () => paper.IsVisibleInTree() && paper.GetViewport().GetCamera3D() is { } camera
                && paper.ToLocal(camera.GlobalPosition).Z > 0,
            PresentationRepeat = () =>
            {
                if (paper.GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
                    player.ShowRemark("Записка", words.Replace('\n', ' '));
            }
        };
        paper.AddChild(read);
        read.AddChild(new CollisionShape3D
        {
            Position = new(0, 0, .012f), Shape = new BoxShape3D { Size = new(width, height, .025f) }
        });
    }

    private static void Write(Node3D owner, string words, float width, string ink, float height = float.PositiveInfinity)
    {
        var font = UrmanUiTheme.HandBoldFont;
        const int size = 96;
        var lines = words.Split('\n');
        var longest = lines.Max(line => font.GetStringSize(line, fontSize: size).X);
        var scale = Mathf.Min(width / Mathf.Max(longest, 1), height / (size * lines.Length));
        for (var i = 0; i < lines.Length; i++)
            owner.AddChild(new Label3D
            {
                Name = $"Ink{i}", Text = lines[i], Font = font, FontSize = size, PixelSize = scale,
                Position = new(0, ((lines.Length - 1) * .5f - i) * size * scale, .004f),
                RotationDegrees = new(0, 0, i % 2 == 0 ? .8f : -.6f),
                Modulate = new Color(ink), OutlineSize = 0, Shaded = true, DoubleSided = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
    }
}
