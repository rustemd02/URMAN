using System;
using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class W02Controller
{
    private const string MeadowGrassPath = "res://assets/textures/painterly/grass_verge_v2_albedo.png";
    private const string MeadowSoilPath = "res://assets/textures/painterly/damp_earth_v6_albedo.png";
    private Func<Vector2, float>? _meadowGround;

    private static ShaderMaterial MeadowMaterial()
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            uniform sampler2D sward : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
            uniform sampler2D earth : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
            uniform float river_level;
            varying vec3 bank_position;
            void vertex() {
                bank_position = VERTEX;
            }
            void fragment() {
                vec2 p = bank_position.xz;
                vec2 warp = .067 * sin(p.yx * vec2(.89, .67) + p * .29);
                // Fade the finest painted leaves before they scintillate on Low.
                float span = length(fwidth(p));
                vec3 broad = texture(sward, mat2(vec2(.091, .065), vec2(-.065, .091)) * p + warp).rgb;
                vec3 blades = texture(sward, p * .37 - warp).rgb;
                vec3 soil = texture(earth, p * .29 + vec2(.12, -.16) * bank_position.y + warp).rgb;
                // A grazing meadow can cover a metre per pixel just beyond
                // the player's feet. Fade the broad wash by range instead,
                // leaving the anisotropic mip chain to filter the texture.
                float distant = .70 * smoothstep(14.0, 60.0, length(VERTEX));
                broad = mix(broad, vec3(.072, .091, .041), distant);
                float fine = 1.0 - smoothstep(.009, .064, span);
                soil = mix(soil, vec3(.181, .128, .082), distant);
                float wash = sin(p.x * .45 + p.y * .21 + broad.g * 6.0) * sin(p.y * .76 - p.x * .27);
                vec3 meadow = mix(broad, blades, .70 * fine) * (.93 + COLOR.rgb * 1.16);
                meadow *= 1.0 + .20 * wash;
                float grit = (soil.r - .18) * .59 + (broad.g - .09) * .36;
                float wear = 1.0 - smoothstep(.19, .48, COLOR.a + grit + wash * .078);
                // R05 branches off before the bend. Follow the shallow bank
                // triangles to a dry foothold short of the broken landing.
                if (abs(p.x - 37.15) < 2.9 && abs(p.y - 61.9) < 1.5) {
                    float t = clamp((39.0 - p.x) / 3.7, 0.0, 1.0);
                    vec2 track = vec2(39.0 - 3.7 * t, 61.6 + .52 * t);
                    track.y += t * (1.0 - t) * (.50 + .24 * wash);
                    float edge = length(p - track) / mix(.80, .40, t);
                    edge += clamp(1.45 * grit + .12 * wash, -.14, .26);
                    float tread = 1.0 - smoothstep(.37, 1.0, edge);
                    wear = max(wear, tread * mix(.99, .78, t));
                }
                // Exposed earth on the cut face. The same three samples also
                // break up the grass at the edge of the trampled track.
                vec3 face = normalize(cross(dFdx(bank_position), dFdy(bank_position)));
                float cut = 1.0 - smoothstep(.64, .92, abs(face.y));
                vec3 dry = mix(meadow, soil * vec3(1.18, 1.12, .98) * (1.0 - .29 * cut),
                    max(cut, wear * .94));
                float height = bank_position.y - river_level + grit;
                vec3 sand = soil * mix(vec3(.52, .55, .58), vec3(1.73, 1.59, 1.38), smoothstep(.01, .22, height));
                ALBEDO = mix(sand, dry, smoothstep(.22, .49, height));
                ROUGHNESS = mix(.49, .95, smoothstep(.01, .29, height));
                SPECULAR = .16;
            }
            """ } };
        material.SetShaderParameter("sward", ResourceLoader.Load<Texture2D>(MeadowGrassPath));
        material.SetShaderParameter("earth", ResourceLoader.Load<Texture2D>(MeadowSoilPath));
        material.SetShaderParameter("river_level", WaterLevel);
        return material;
    }

    private void DressMeadow(Func<Vector2, float> ground)
    {
        var world = _world!;
        // The bank already carries the route distance. Leave its irregular
        // worn edge visible without the straight, lifted strip on top.
        world.GetNode<MeshInstance3D>("WalkingRibbon/WalkingRibbonMesh").Hide();

        // The earlier broad leaves were placed on the continuous height
        // function. Seat their root edges on the actual bank triangles.
        for (var i = 0; i < 3; i++)
        {
            var leaves = world.GetNodeOrNull<MultiMeshInstance3D>($"LandMeadowLeaves{i}")?.Multimesh;
            if (leaves is null) continue;
            for (var j = 0; j < leaves.InstanceCount; j++)
            {
                var pose = leaves.GetInstanceTransform(j);
                pose.Origin.Y = ground(new(pose.Origin.X, pose.Origin.Z)) - .025f;
                leaves.SetInstanceTransform(j, pose);
            }
        }

        var random = new Random(20261019);
        var low = GraphicsQuality.Low;
        var cells = new Dictionary<Vector2I, List<Transform3D>>();
        float Range(float min, float max) => Mathf.Lerp(min, max, random.NextSingle());
        void Patch(Vector2 centre, float reach, float height, int count)
        {
            for (var i = 0; i < count; i++)
            {
                var spread = Vector2.FromAngle(Range(0f, Mathf.Tau)) * Range(0f, reach);
                var p = centre + new Vector2(.72f * spread.X + .21f * spread.Y, .46f * spread.Y);
                var route = SampleRoute(p.X, p.Y);
                if (route.Distance < 1.43f || (route.Side >= 0f && route.Distance > 2.65f)
                    || ReedBlocked(p.X, p.Y) || MeadowClearing(p)) continue;
                var y = ground(p);
                if (y < WaterLevel + .43f) continue;
                var size = height * (i == 0 ? 1.1f : Range(.43f, .98f));
                var width = Mathf.Min(size * Range(1f, 1.38f), (route.Distance - 1f) * 2.2f);
                // The shared mesh fans its roots out to 12 cm. Account for
                // that footprint on slopes and skip the sharp bank breaks.
                var dx = Vector2.Right * (.18f * width);
                var dz = Vector2.Down * (.18f * width);
                var lowEdge = Mathf.Min(Mathf.Min(ground(p + dx), ground(p - dx)),
                    Mathf.Min(ground(p + dz), ground(p - dz)));
                if (y - lowEdge > .085f) continue;
                var basis = new Basis(Vector3.Up, Range(0, Mathf.Tau)) * Basis.FromScale(new(width, size, width));
                var cell = new Vector2I(Mathf.FloorToInt(p.X / 16f), Mathf.FloorToInt(p.Y / 16f));
                if (!cells.TryGetValue(cell, out var group)) cells[cell] = group = [];
                group.Add(new(basis, new(p.X, Mathf.Min(y, lowEdge) - .021f, p.Y)));
            }
        }

        for (var leg = 1; leg < MainRoute.Length; leg++)
        {
            var a = RouteNodes[MainRoute[leg - 1]];
            var b = RouteNodes[MainRoute[leg]];
            var run = new Vector2(b.X - a.X, b.Z - a.Z);
            var along = run.Normalized();
            var land = new Vector2(along.Y, -along.X);
            for (var s = 0f; s < run.Length(); s += Range(.36f, .74f))
            {
                var here = new Vector2(a.X, a.Z) + along * s;
                Patch(here - land * Range(1.55f, 2.45f), .46f, .74f, low ? 3 : 5);
                Patch(here + land * Range(1.5f, 2.9f), .62f, .87f, low ? 4 : 7);
                Patch(here + land * Range(3f, 7.3f), 1.04f, Range(.82f, 1.42f), low ? 4 : 7);
                if (random.Next(2) == 0)
                    Patch(here + land * Range(7.5f, 15f), 1.66f, 1.3f, low ? 5 : 8);
            }
        }

        // Spend part of the outer-field budget on the dry lip beyond R08.
        // Stop before the edge of GroundAt's last complete terrain cell.
        var bend = new Vector2(RouteNodes[^1].X, RouteNodes[^1].Z);
        var forward = (bend - new Vector2(RouteNodes[^2].X, RouteNodes[^2].Z)).Normalized();
        var inland = new Vector2(forward.Y, -forward.X);
        for (var s = 3.2f; s < 21f; s += Range(.38f, .86f))
            Patch(bend + forward * s + inland * Range(1.1f, 3.1f), .95f, Range(.87f, 1.43f), low ? 4 : 6);

        var blades = Act1ConnectedWorld.Meadow();
        if (blades.SurfaceGetMaterial(0) is ShaderMaterial grass)
        {
            grass.SetShaderParameter("green", new Color("516437"));
            grass.SetShaderParameter("lime", new Color("9ea953"));
        }
        foreach (var (cell, group) in cells)
        {
            var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = blades, InstanceCount = group.Count };
            for (int i = 0; i < group.Count; i++) batch.SetInstanceTransform(i, group[i]);
            world.AddChild(new MultiMeshInstance3D
            {
                Name = $"SummerMeadowGrass_{cell.X}_{cell.Y}", Multimesh = batch,
                VisibilityRangeEnd = low ? 28f : 40f, VisibilityRangeEndMargin = 4f, ExtraCullMargin = .16f,
                VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
    }

    private static bool MeadowClearing(Vector2 p) =>
        p.DistanceSquaredTo(new(25f, 42f)) < 9f // Moving reed curtain.
        || (p.X is > 33f and < 40.8f && p.Y is > 61.2f and < 65.4f) // Dry stance and pile sightline.
        || p.DistanceSquaredTo(new(67.92f, 101.34f)) < 3f // Bench.
        || p.DistanceSquaredTo(new(78f, 117f)) < 8f // Exit print.
        || (Mathf.Abs(p.Y - 114f) < 1.1f && Mathf.Abs(Mathf.Abs(p.X - 78f) - 3.6f) < 1.1f);
}
