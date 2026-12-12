using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Stall-local metres. Leave the back open for the vendor and keep the
    // counter plane fixed so the same trays can be used under any awning.
    private static void FairFrame(Node3D stall, int id, Color accent)
    {
        var timber = RuralPropMaterials.Surface("wood", id is 1 or 3 or 8 or 13 ? "c79c79" : "f2dbbc");
        var canvas = RuralPropMaterials.Surface("cloth", accent.ToHtml(false));
        var linen = RuralPropMaterials.Surface("cloth", "fff2cf");
        var cord = RuralPropMaterials.Surface("rubber", "514539");
        const float width = 1.225f, depth = .825f;
        const float post = 1.1f, end = .641f;
        bool tent = id is 0 or 4 or 5 or 9 or 12;
        bool shed = id is 2 or 6 or 8 or 11;
        bool striped = id is 0 or 1 or 3 or 4 or 6 or 7 or 13;
        float eave = 2.26f + id % 3 * .065f;
        float rise = tent ? .57f : shed ? .28f : .385f;
        float ridge = tent ? 0f : width;
        float BackHeight(float z) => shed ? rise * (depth - z) / (2 * depth) : 0f;
        void Beam(string name, Vector3 size, Vector3 at) =>
            RuralPropGeometry.Block(stall, name, size, at, timber, .004f);
        void Pole(Vector3 a, Vector3 b) =>
            RuralPropGeometry.Tube(stall, "CanopyRail", a, b, .023f, timber, 8);

        foreach (float z in new[] { -end, end })
        {
            float h = eave + BackHeight(z);
            Beam("CrossRail", new(2.31f, .075f, .065f), new(0, h - .053f, z));
            foreach (float x in new[] { -post, post })
            {
                Beam("Upright", new(.073f, h, .073f), new(x, h * .5f - .09f, z));
                Pole(new(x, h - .39f, z), new(x * .69f, h - .067f, z));
                if (!shed) Pole(new(x, h - .04f, z), new(tent ? 0 : x, h + rise - .03f, 0));
            }
        }
        foreach (float x in new[] { -post, post })
            Pole(new(x, eave - .05f, end), new(x, eave + BackHeight(-end) - .05f, -end));
        if (!tent && !shed) Pole(new(-post, eave + rise - .03f, 0), new(post, eave + rise - .03f, 0));

        Beam("Counter", new(2.2f, .056f, .76f), new(0, .872f, .34f));
        foreach (float z in new[] { .03f, .64f })
        {
            Beam("Apron", new(2.12f, .106f, .055f), new(0, .791f, z));
            Beam("Stretcher", new(2.08f, .07f, .048f), new(0, .18f, z));
            foreach (float x in new[] { -.993f, .993f })
                Beam("Leg", new(.072f, .8f, .072f), new(x, .338f, z));
        }

        Beam("SignBack", new(.61f, .62f, .025f), new(0, .48f, .682f));

        // Two-sided sewn panels with a common metric UV scale. Work in two
        // material groups, including the cut hems and the pleated counter skirt.
        using var dyed = new SurfaceTool();
        using var pale = new SurfaceTool();
        dyed.Begin(Mesh.PrimitiveType.Triangles);
        pale.Begin(Mesh.PrimitiveType.Triangles);
        void Triangle(bool light, Vector3 a, Vector3 b, Vector3 c)
        {
            var n = (c - a).Cross(b - a);
            if (n.LengthSquared() < 1e-12f) return;
            n = n.Normalized();
            var mesh = light ? pale : dyed;
            void V(Vector3 p, Vector3 normal)
            {
                mesh.SetNormal(normal);
                mesh.SetUV(new(p.X + p.Z * .47f, p.Y - p.Z));
                mesh.AddVertex(p);
            }
            V(a, n); V(b, n); V(c, n);
            V(a, -n); V(c, -n); V(b, -n);
        }
        void Panel(bool light, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Triangle(light, a, b, c);
            Triangle(light, c, d, a);
        }

        int strips = id is 3 or 7 ? 13 : 9;
        foreach (int side in new[] { -1, 1 })
        {
            float z = side * depth;
            float y = eave + BackHeight(z);
            for (int i = 0; i < strips; i++)
            {
                float u = 2f * i / strips - 1f, v = 2f * (i + 1) / strips - 1f;
                bool light = striped && (i & 1) == 1;
                Vector3 Outer(float t) => new(width * t, y, z);
                Vector3 Peak(float t) => new(ridge * t, eave + (shed ? rise * .5f : rise), 0);
                Panel(light, Outer(u), Outer(v), Peak(v), Peak(u));
                Vector3 Drop(float t, float s)
                {
                    float curve = striped ? .055f * Mathf.Sin(Mathf.Pi * s) : 0;
                    return new(width * t, y - .103f - curve, z + side * .009f * Mathf.Sin(s * Mathf.Tau));
                }
                for (int j = 0; j < 5; j++)
                {
                    float l = j / 5f, r = (j + 1) / 5f;
                    float a = Mathf.Lerp(u, v, l), b = Mathf.Lerp(u, v, r);
                    var p = Drop(a, l); var q = Drop(b, r);
                    Panel(light, Outer(a), Outer(b), q, p);
                    Panel(!light, p, q, q + Vector3.Down * .017f, p + Vector3.Down * .017f);
                }
            }
            float x = side * width;
            if (tent) Triangle(!striped, new(x, eave, -depth), new(x, eave, depth), new(0, eave + rise, 0));
            else if (!shed) Triangle(false, new(x, eave, -depth), new(x, eave, depth), new(x, eave + rise, 0));
        }

        if (id is 2 or 4 or 8)
        {
            for (int i = 0; i < 13; i++)
                Beam("CounterSlat", new(.154f, .71f, .026f), new((i - 6) * .162f, .48f, .689f));
        }
        else
        {
            float hem = id is 7 or 10 ? .10f : .15f;
            Vector3 Fold(int i, float y)
            {
                float x = (i - 32) / 30f;
                float wave = Mathf.Sin(43 * x + .62f * Mathf.Sin(x * 9 + id));
                return new(x, y + (.845f - y) * .018f * wave, .717f + (.845f - y) * .014f * wave);
            }
            for (int i = 0; i < 64; i++)
            {
                void Band(float a, float b, bool light) =>
                    Panel(light, Fold(i, a), Fold(i + 1, a), Fold(i + 1, b), Fold(i, b));
                bool plain = id is 0 or 3 or 6 or 12;
                Band(.845f, hem + .106f, plain);
                Band(hem + .106f, hem + .097f, !plain);
                Band(hem + .097f, hem + .078f, plain);
                Band(hem + .078f, hem + .042f, !plain);
                Band(hem + .042f, hem, plain);
            }
        }

        bool flags = id is 2 or 4 or 8 or 9 or 10;
        var bulb = RuralPropGeometry.Lathe("FairPear", new Vector2[] {
            new(0, -.076f), new(.021f, -.07f), new(.033f, -.05f), new(.03f, -.03f),
            new(.016f, -.008f), new(.013f, 0), new(0, 0) }, 10);
        var glow = new StandardMaterial3D
        {
            AlbedoColor = new("fff2cb"), EmissionEnabled = true, Emission = new("ffbc61"),
            EmissionEnergyMultiplier = VillageSeason.Night ? 2.4f : .7f
        };
        Vector3 Line(int i)
        {
            float t = (i - 6) / 6f;
            return new(t * post, eave - .242f + t * t * .159f, end + .038f);
        }
        for (int i = 0; i < 12; i++)
        {
            var a = Line(i); var b = Line(i + 1);
            RuralPropGeometry.Tube(stall, "String", a, b, .005f, cord, 6);
            if (flags)
                Triangle((i & 1) == 0, a.Lerp(b, .09f), a.Lerp(b, .91f),
                    (a + b) * .5f + new Vector3(.012f, -.158f, .041f * Mathf.Sin(i * 2)));
            else if ((i & 1) == 1)
            {
                var socket = a + Vector3.Down * .037f;
                RuralPropGeometry.Tube(stall, "Socket", a, socket, .016f, cord, 8);
                RuralPropGeometry.Part(stall, "Lamp", bulb, socket, glow);
            }
        }
        RuralPropGeometry.Part(stall, "Canvas", dyed.Commit(), Vector3.Zero, canvas);
        RuralPropGeometry.Part(stall, "Binding", pale.Commit(), Vector3.Zero, linen);
    }
}
