using Godot;

namespace Urman.Godot;

public partial class MilashMarket
{
    private void ShellSign()
    {
        var plaque = new Node3D { Name = "MilashEnamelFascia", Position = new(0, 3.24f, 4.758f) };
        AddChild(plaque);
        plaque.AddChild(new MeshInstance3D
        {
            Name = "CherryEnamel", Position = new(0, 0, -.048f),
            Mesh = RuralPropGeometry.ChamferBox(new(4.56f, .97f, .096f), .031f),
            MaterialOverride = RuralPropMaterials.Surface("enamel", "771c2e")
        });
        var edge = new ShellBatch();
        var brass = RuralPropMaterials.Surface("brass", "ffdc9a");
        var zinc = RuralPropMaterials.Surface("zinc", "abadab");
        foreach (var side in new[] { -1, 1 })
        {
            edge.Box(brass, new(0, side * .418f, .005f), new(4.42f, .015f, .012f));
            edge.Box(brass, new(side * 2.203f, 0, .005f), new(.015f, .848f, .012f));
            foreach (var y in new[] { -.34f, .34f })
                edge.Bead(zinc, new(side * 2.124f, y, .004f), new(.017f, .017f, .011f));
        }
        edge.Mount(plaque, "GiltLine");
        ShellWordmark(plaque, neon: true);
        ShellLight("NeonSpill", new(0, 3.17f, 5.08f), "ffbb80", .27f, 2.40f);
        ShellLight("RowanSpill", new(1.69f, 3.18f, 5.02f), "ff5329", .19f, 1.15f);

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
        ShellWordmark(indoor, neon: false);
    }

    // Tubes are drawn from a fixed Cyrillic skeleton. In particular Ә has its own
    // lower bowl, open upper-left counter and crossbar, independent of OS fonts.
    private static void ShellWordmark(Node3D owner, bool neon)
    {
        var work = new ShellBatch();
        var backing = RuralPropMaterials.Surface("enamel", neon ? "401827" : "641628");
        var lettering = neon ? ShellGlow("ffe3a2", 1.32f) : RuralPropMaterials.Surface("enamel", "ae2436");
        var red = neon ? ShellGlow("ff381c", 1.13f) : RuralPropMaterials.Surface("enamel", "c32b22");
        var leaves = neon ? ShellGlow("9ec752", .52f) : RuralPropMaterials.Surface("enamel", "437748");
        var glint = ShellGlow("ffe8ae", neon ? 1.6f : .03f);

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
            Trace(lettering, .076f, neon ? .031f : .046f);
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
