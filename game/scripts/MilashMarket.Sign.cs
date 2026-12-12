using Godot;

namespace Urman.Godot;

public partial class MilashMarket
{
    private void ShellSign()
    {
        var brass = RuralPropMaterials.Surface("brass", "ffdc9a");
        var zinc = RuralPropMaterials.Surface("zinc", "abadab");
        var frame = RuralPropMaterials.Surface("enamel", "154638");
        var cabinet = new Node3D { Name = "MilashLightbox", Position = new(0, 3.32f, 4.86f) };
        AddChild(cabinet);
        var edge = new ShellBatch();
        edge.Box(frame, new(0,0,-.091f), new(4.62f,1.08f,.18f));
        foreach (float side in new[]{-1f,1f})
        {
            edge.Box(frame, new(0,side*.519f,.012f), new(4.62f,.042f,.032f));
            edge.Box(frame, new(side*2.289f,0,.012f), new(.042f,1f,.032f));
            foreach (float y in new[]{-.45f,.45f})
                edge.Bead(zinc, new(side*2.22f,y,.009f), new(.017f,.017f,.008f));
        }
        edge.Mount(cabinet,"FoldedEnamel");

        const string path = "res://assets/generated/milash/lightbox.png";
        Texture2D print;
        if (ResourceLoader.Exists(path)) print=ResourceLoader.Load<Texture2D>(path);
        else
        {
            using var pixels=Image.LoadFromFile(ProjectSettings.GlobalizePath(path));
            pixels.GenerateMipmaps();
            print=ImageTexture.CreateFromImage(pixels);
        }
        // Keep the opaque green ink dark. Light comes through the opal panel,
        // with a shallow falloff behind the retaining lip, not from point lights.
        var diffuser = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded;
            uniform sampler2D artwork : source_color, filter_linear_mipmap_anisotropic;
            void fragment() {
                vec2 uv = vec2(UV.x, 0.49 + (UV.y - 0.5) * 0.69);
                vec3 ink = texture(artwork, uv).rgb;
                vec2 rim = min(UV, 1.0 - UV) * vec2(4.54, 1.0);
                float light = mix(0.61, 1.0, smoothstep(0.0, 0.105, min(rim.x, rim.y)));
                ALBEDO = ink * vec3(1.13, 1.0, 0.80) * light;
            }
            """ }};
        diffuser.SetShaderParameter("artwork",print);
        cabinet.AddChild(new MeshInstance3D {
            Name="MilashOpalFace", Position=new(0,0,.006f),
            Mesh=new QuadMesh { Size=new(4.54f,1f) }, MaterialOverride=diffuser,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });

        var indoor = new Node3D { Name = "MilashWallLetters", Position = new(0, 2.74f, -3.69f),
            Scale = Vector3.One * .85f };
        // The deep refrigeration cabinets obstruct a wall-mounted wordmark.
        // Carry it on a steel fascia above the door line, under the ceiling.
        var mounts = new ShellBatch();
        var surface = RuralPropMaterials.Surface("enamel", "fff0cf");
        mounts.Box(surface, new(0,2.74f,-3.727f), new(3.90f,.77f,.073f));
        foreach (var side in new[]{-1f, 1f})
        {
            mounts.Box(zinc,new(side*1.72f,2.756f,-4.108f),new(.042f,.044f,.762f));
            mounts.Box(brass,new(0,2.74f+side*.383f,-3.682f),new(3.93f,.015f,.026f));
        }
        mounts.Mount(this,"IndoorSign");
        AddChild(indoor);
        ShellWordmark(indoor);
    }

    // Tubes are drawn from a fixed Cyrillic skeleton. In particular Ә has its own
    // lower bowl, open upper-left counter and crossbar, independent of OS fonts.
    private static void ShellWordmark(Node3D owner)
    {
        var work = new ShellBatch();
        var backing = RuralPropMaterials.Surface("enamel", "641628");
        var lettering = RuralPropMaterials.Surface("enamel", "ae2436");
        var red = RuralPropMaterials.Surface("enamel", "c32b22");
        var leaves = RuralPropMaterials.Surface("enamel", "437748");
        var glint = ShellGlow("ffe8ae", .03f);

        void Stroke(int letter, params Vector2[] path)
        {
            var x = -1.73f + .661f * letter;
            void Trace(Material finish, float z, float radius)
            {
                var previous = Vector3.Zero;
                for (int i = 0; i < path.Length; i++)
                {
                    var p = new Vector3(x + path[i].X, path[i].Y, z);
                    work.Bead(finish, p, Vector3.One * radius);
                    if (i > 0) work.Rod(finish, previous, p, radius);
                    previous = p;
                }
            }
            Trace(backing, .041f, .054f);
            Trace(lettering, .076f, .046f);
        }

        Stroke(0, new(-.247f, -.277f), new(-.247f, .277f), new(0, -.064f), new(.247f, .277f), new(.247f, -.277f));
        Stroke(1, new(-.223f, .277f), new(-.223f, -.277f), new(.223f, .277f), new(.223f, -.277f));
        Stroke(2, new(-.255f, -.276f), new(-.203f, -.248f), new(-.169f, -.18f), new(-.111f, .277f),
            new(.21f, .277f), new(.21f, -.277f));
        Stroke(3, new(-.19f, .207f), new(-.125f, .252f), new(-.048f, .277f), new(.045f, .275f),
            new(.126f, .247f), new(.19f, .186f), new(.226f, .092f), new(.235f, .006f), new(.225f, -.096f),
            new(.182f, -.192f), new(.112f, -.253f), new(.021f, -.277f), new(-.075f, -.271f),
            new(-.153f, -.229f), new(-.211f, -.15f), new(-.233f, -.057f), new(-.233f, -.006f), new(.229f, -.006f));
        Stroke(4, new(-.247f, .277f), new(-.247f, -.277f), new(.247f, -.277f), new(.247f, .277f));
        Stroke(4, new(0, .277f), new(0, -.277f));

        // Seven glossy rowan berries, with individual calyx dots and a pinnate leaf.
        var twig = new Vector3(1.73f, .29f, .059f);
        work.Rod(leaves, twig, new(1.35f, .147f, .059f), .012f);
        for (int i = 0; i < 3; i++)
        {
            var start = twig - new Vector3(.105f * i + .052f, .039f * i + .025f, 0);
            work.Bead(leaves, start + new Vector3(-.052f, .032f, 0), new(.072f, .028f, .017f), -.36f);
            work.Bead(leaves, start + new Vector3(-.029f, -.043f, 0), new(.064f, .025f, .017f), .93f);
        }
        for (int i = -1; i <= 1; i++)
            work.Rod(leaves, twig, new(1.73f + i * .173f, .024f, .033f), .013f);
        foreach (var (count, centre, y) in new[] { (3, 1.73f, .041f), (3, 1.674f, -.119f), (1, 1.733f, -.275f) })
        for (int i = 0; i < count; i++)
        {
            var p = new Vector3(centre + .177f * (i - (count - 1) * .5f), y, .066f);
            work.Bead(red, p, new(.084f, .084f, .065f));
            work.Bead(backing, p + new Vector3(.011f, -.031f, .06f), new(.012f, .009f, .006f));
            work.Bead(glint, p + new Vector3(-.026f, .039f, .054f), new(.013f, .009f, .004f), .53f);
        }
        work.Mount(owner, "Wordmark");
    }
}
