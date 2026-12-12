using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // SC03 / A043, P008–P009. A small planting kept by this household.
    // The particular flowers and the winter seed tray are art choices.
    private static void BuildBabaiFrontGarden(Node3D owner, StaticBody3D fence)
    {
        // The middle post is visible straight ahead from the porch seat.
        // Leave both gate returns and the full walk along the house clear.
        var post = fence.GetNode<CollisionShape3D>("UpperFencePost1");
        var origin = post.GlobalPosition - Vector3.Up * .575f;
        var garden = new FrontageMesh();
        var winter = VillageSeason.Winter;
        var summer = VillageSeason.Summer;
        var x = Vector3.Right;
        var y = Vector3.Up;
        var z = Vector3.Back;
        static Color Paint(string code) => new Color(code).SrgbToLinear();
        var larch = Paint("946f51");
        var board = Paint("745540");
        var snow = Paint("e1e9ed");
        var earth = Paint("514032");

        // Two courses of old boards and three short pegs. The top is level,
        // with the bottom buried across the actual slope under the fence.
        const float centre = -.278f, halfLength = 1.01f;
        var low = 0f;
        var high = 0f;
        foreach (var side in new[] { -.45f, -.10f })
        for (var i = -2; i <= 2; i++)
        {
            var h = AgentBAct1HeightField.CollisionGround(origin.X + side, origin.Z + halfLength * i * .5f) - origin.Y;
            low = Mathf.Min(low, h);
            high = Mathf.Max(high, h);
        }
        var bottom = low - .045f;
        var rim = high + .31f;
        var height = rim - bottom;
        for (var row = 0; row < 2; row++)
        {
            var at = x * centre + y * (bottom + height * (.25f + .5f * row));
            var timber = row == 0 ? board : larch;
            foreach (var side in new[] { -1f, 1f })
            {
                garden.Box(at + x * (.168f * side), x * .014f, y * (height * .25f - .001f), z * halfLength, timber);
                garden.Box(at + z * ((halfLength + .014f) * side), x * .182f, y * (height * .25f - .001f), z * .014f, timber);
            }
        }
        foreach (var along in new[] { -.917f, .14f, .924f })
            garden.Box(new(-.474f, bottom + height * .5f + .013f, along), x * .014f, y * (height * .5f + .013f), z * .032f, board);
        AddBabaiFenceContact(fence, "RaisedBedContact", origin + new Vector3(centre, bottom + height * .5f, 0),
            Basis.Identity, new(.364f, height, 2 * (halfLength + .028f)));

        // Low at both ends, with the snow caught on the inside of the boards.
        var fill = winter ? snow : earth;
        Vector3 Soil(int strip, int step)
        {
            var bulge = strip == 0 ? Mathf.Sin(step * Mathf.Pi / 12) : 0;
            var depth = winter ? .092f + .026f * Mathf.Cos(step * 2.2f) : .016f;
            return new(centre + strip * .155f, rim - .026f + depth * bulge, halfLength * (step / 6f - 1));
        }
        for (var i = 0; i < 12; i++)
        for (var j = -1; j < 1; j++)
        {
            var a = Soil(j, i);
            var b = Soil(j, i + 1);
            var c = Soil(j + 1, i);
            garden.Quad(a, b, Soil(j + 1, i + 1), c, (b - a).Cross(c - a).Normalized(), fill);
        }

        // Separate clumps leave a gap below the post. Cut stems persist in
        // winter. The last seed heads replace the summer flush in autumn.
        var stem = Paint(summer ? "517044" : "846143");
        var leaf = Paint(summer ? "749547" : "b6823f");
        var bloom = Paint("bf5359");
        var cream = Paint("f4d9b2");
        var pollen = Paint("ce8c32");
        for (var i = 0; i < 14; i++)
        {
            var side = i < 7 ? -1 : 1;
            var along = side * (.25f + i % 7 * .11f);
            var p = new Vector3(centre + .055f * Mathf.Sin(i * 3.6f), rim - .04f, along);
            var heightScale = .48f + .52f * Mathf.Sin(i * 2.71f);
            var h = winter ? .14f + heightScale * .24f : .31f + heightScale * (side < 0 ? .50f : .31f);
            var elbow = p + y * (h * .52f) + z * (.046f * Mathf.Sin(i * 5f));
            var tip = p + y * h + RoofRadial(i * 1.45f) * .064f;
            garden.Bar(p, elbow, .012f, x, stem);
            garden.Bar(elbow, tip, .009f, z, stem);
            if (!winter)
            {
                for (var k = 0; k < (summer ? 6 : 3); k++)
                {
                    var foot = k < 3 ? p.Lerp(elbow, .32f + k * .23f) : elbow.Lerp(tip, .22f * (k - 2));
                    var outwards = RoofRadial(i + k * 2.40f);
                    var across = outwards.Cross(y) * .035f;
                    var mid = foot + outwards * .068f + y * .065f;
                    var end = foot + outwards * .122f + y * (summer ? .084f : .008f);
                    garden.Quad(foot, mid + across, end, mid - across, (y - outwards * .7f).Normalized(), k % 2 == 0 ? leaf : stem);
                }
            }
            if (!summer || i % 4 == 2)
            {
                garden.Box(tip, x * .016f, y * .022f, z * .015f, winter ? board : stem);
                if (winter && i % 3 == 0) garden.Box(tip + y * .026f, x * .023f, y * .008f, z * .022f, snow);
                continue;
            }
            var face = new Vector3(-.75f, .68f, .42f * Mathf.Sin(i)).Normalized();
            var acrossHead = face.Cross(y).Normalized();
            var upHead = acrossHead.Cross(face);
            for (var petal = 0; petal < 5; petal++)
            {
                var angle = petal * Mathf.Tau / 5 + i;
                var axis = acrossHead * Mathf.Cos(angle) + upHead * Mathf.Sin(angle);
                var edge = face.Cross(axis) * .027f;
                var mid = tip + axis * .043f + face * .012f;
                garden.Quad(tip, mid - edge, mid + axis * .021f, mid + edge, face, i < 7 ? bloom : cream);
            }
            garden.Box(tip + face * .007f, acrossHead * .012f, upHead * .012f, face * .007f, pollen, true);
        }

        if (winter)
        {
            // The tray bolts to the post, entirely over the bed. The pitched
            // cap sheds to either side. Its open mouth faces the house.
            var tray = new Vector3(centre, .824f, 0);
            var red = Paint("915044");
            var zinc = Paint("6c807e");
            garden.Bar(new(-.065f, .547f, 0), tray - x * .09f - y * .033f, .052f, z, board);
            garden.Box(tray + x * .036f - y * .037f, x * .182f, y * .024f, z * .045f, larch, true);
            garden.Box(tray, x * .158f, y * .016f, z * .232f, larch, true);
            AddBabaiFenceContact(fence, "SeedTrayContact", origin + tray, Basis.Identity, new(.316f, .102f, .464f));
            foreach (var side in new[] { -1f, 1f })
            {
                garden.Box(tray + z * (.221f * side) + y * .036f, x * .158f, y * .021f, z * .011f, red);
                garden.Box(tray + x * (.146f * side) + y * .036f, x * .012f, y * .021f, z * .21f, red);
                foreach (var dx in new[] { -.13f, .13f })
                    garden.Box(tray + x * dx + y * .145f + z * (.19f * side), x * .014f, y * .13f, z * .014f, board);
                var roof = new Basis(x, side * Mathf.Atan2(.115f, .288f));
                var at = tray + y * .303f + z * (.144f * side);
                garden.Box(at, x * .187f, roof.Y * .011f, roof.Z * .155f, zinc, true);
                garden.Box(at + roof.Y * .026f, x * .18f, roof.Y * .016f, roof.Z * .153f, snow);
                AddBabaiFenceContact(fence, "SeedTrayCover" + side, origin + at + roof.Y * .015f,
                    roof, new(.374f, .054f, .31f));
            }
            for (var i = 0; i < 17; i++)
                garden.Box(tray + new Vector3(.093f * Mathf.Sin(i * 4.7f), .02f, .144f * Mathf.Cos(i * 1.8f)),
                    x * .007f, y * .004f, z * .005f, i % 3 == 0 ? pollen : earth);
        }

        var material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .91f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        var planting = new MeshInstance3D
        {
            Name = "BabaiFrontGarden", Mesh = garden.Commit(material),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 26, VisibilityRangeEndMargin = 3
        };
        planting.SetMeta("visualOnly", true);
        owner.AddChild(planting);
        planting.GlobalPosition = origin;
    }
}
