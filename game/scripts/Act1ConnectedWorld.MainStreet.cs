using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // The imported ribbon turns east beyond Z=40, across today's square.
    // Replace it before NPC registration. Keep the same node and support owner.
    private static void AlignMainStreet(AgentBAct1ExteriorLayer layer)
    {
        var road = layer.GetNode<MeshInstance3D>("AgentB_TerrainRoadKit/URMAN_AgentB_TerrainRoadKit/Road_Main");
        var mesh = StreetSurface(road.GlobalTransform.AffineInverse() * layer.GlobalTransform, false, AgentBAct1HeightField.TerrainFaces);
        mesh.SurfaceSetMaterial(0, road.Mesh.SurfaceGetMaterial(0));
        road.Mesh = mesh;
        road.MaterialOverride = PainterlyMaterialLibrary.ForColor("c2c8c9", "snow_road");
    }

    private static readonly Vector2[] StreetAxis =
        AgentBAct1Layout.MainRoadAxis.Concat(AgentBAct1Layout.ZiratRoadAxis.Skip(1)).ToArray();

    private static float StreetWidthAt(Vector2 point) => point.Y < -54 ? 1.9f : 2.25f;

    // Signed metres outside the same boundary used to cut the pavement.
    private static float StreetClearance(Vector3 p)
    {
        for (int i = 1; i < StreetAxis.Length; i++)
        {
            var a = StreetAxis[i-1]; var b = StreetAxis[i];
            if (p.Z > a.Y || p.Z < b.Y) continue;
            float t = Mathf.InverseLerp(a.Y, b.Y, p.Z);
            return Mathf.Abs(p.X - Mathf.Lerp(a.X, b.X, t))
                - Mathf.Lerp(StreetWidthAt(a), StreetWidthAt(b), t);
        }
        return 2f;
    }

    private const string NorthLaneSupport = "north-main-carriageway";

    // Final grading at the square changes the actual triangles after the
    // initial road pass. Reuse those faces for both rendering and shoe contact.
    private void RefitNorthStreet(Vector3[] ground, Transform3D toWorld)
    {
        var lane = GetNode<MeshInstance3D>("Act1CoreWorldGreybox/NorthContinuousWinterRoads/Main");
        var local = lane.GlobalTransform.AffineInverse() * toWorld;
        for (int i = 0; i < ground.Length; i++) ground[i] = local * ground[i];
        lane.Mesh = StreetSurface(Transform3D.Identity, true, ground);
        NpcStreets.RemovePath(NorthLaneSupport);
        NpcStreets.Add(lane, NorthLaneSupport);
    }

    // Resampling heights on a second grid cuts through the jittered diagonals,
    // even at 30 cm spacing. Clip the original triangles to the road instead.
    private static ArrayMesh StreetSurface(Transform3D local, bool north, ReadOnlySpan<Vector3> faces)
    {
        var axis = StreetAxis;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < faces.Length; i += 3)
        {
            var a = faces[i]; var b = faces[i+1]; var c = faces[i+2];
            var min = a.Min(b).Min(c); var max = a.Max(b).Max(c);
            if (min.X > 3 || max.X < -4 || (north ? max.Z <= 40 : min.Z >= 40)) continue;
            for (int k = 1; k < axis.Length; k++)
            {
                var start = axis[k-1]; var end = axis[k];
                if ((end.Y >= 40) != north || min.Z >= start.Y || max.Z <= end.Y) continue;
                float T(float z) => (z - start.Y) / (end.Y - start.Y);
                float Across(Vector3 p) => p.X - Mathf.Lerp(start.X, end.X, T(p.Z));
                float Width(Vector3 p) => Mathf.Lerp(StreetWidthAt(start), StreetWidthAt(end), T(p.Z));
                var poly = ClipFoundationTriangle([a,b,c], p => start.Y - p.Z);
                poly = ClipFoundationTriangle(poly, p => p.Z - end.Y);
                poly = ClipFoundationTriangle(poly, p => Width(p) - Across(p));
                poly = ClipFoundationTriangle(poly, p => Width(p) + Across(p));
                void Vertex(Vector3 p)
                {
                    tool.SetColor(Colors.White);
                    tool.SetUV(new(2.25f - Across(p), 150 - p.Z));
                    tool.AddVertex(local * (p + Vector3.Up * .012f));
                }
                for (int j = 2; j < poly.Count; j++)
                {
                    if ((poly[j-1]-poly[0]).Cross(poly[j]-poly[0]).LengthSquared() < 1e-12f) continue;
                    Vertex(poly[0]); Vertex(poly[j-1]); Vertex(poly[j]);
                }
            }
        }
        tool.Index();
        tool.GenerateNormals();
        return tool.Commit();
    }

    private ShaderMaterial? _warmFootpath;

    private static ShaderMaterial CompactedSoil(bool footpath)
    {
        var soil = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled;
            uniform bool footpath;
            uniform bool autumn;
            varying vec2 ground;
            void vertex() {
                ground = (MODEL_MATRIX * vec4(VERTEX, 1.)).xz;
            }
            """ + RiverNoise + """
            void fragment() {
                float broad = grain(ground*1.54);
                float fleck = grain(ground*10.);
                float grit = grain(ground*43.);
                float side = abs(UV.x*2.-1.);
                float ragged = .48*(broad-.5)+.28*(fleck-.5)+.24*(grit-.5);
                float rim = side + ragged*(footpath ? .96 : .41);
                if (footpath) {
                    // UV2 holds metres outside the road and metres to the door.
                    // Break up the ends of the short apron at each threshold.
                    if (rim > 1.02 || UV2.x < .04+ragged*.51 || UV2.y < .13+ragged*.49) discard;
                } else if (rim > .96) discard;
                float moss = smoothstep(footpath ? .44 : .72,1.,rim);
                float track = footpath ? 0. : 1.-smoothstep(.05,.21,abs(side-.4+ragged*.1));
                float clod = .46*broad+.28*fleck+.26*grit;
                vec3 soil = mix(vec3(.094,.067,.039),vec3(.32,.23,.139),clod);
                vec3 grass = autumn ? vec3(.24,.124,.046) : vec3(.115,.145,.041);
                ALBEDO = mix(soil,grass,moss*.84)*(1.-track*.16)*(autumn ? .7 : 1.);
                ROUGHNESS = autumn ? .64-.19*track : .91;
                SPECULAR = .21;
            }
            """ } };
        soil.SetShaderParameter("footpath", footpath);
        soil.SetShaderParameter("autumn", VillageSeason.Autumn);
        return soil;
    }

    private static void DressMainStreet(Node3D core)
    {
        var soil = CompactedSoil(false);
        foreach (var lane in core.GetNode<Node3D>("OpenPartStreets").GetChildren().OfType<MeshInstance3D>())
            if (!lane.Name.ToString().Contains("walk", StringComparison.Ordinal)) lane.MaterialOverride = soil;
        var pavement = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled;
            uniform bool autumn;
            varying vec3 at;
            void vertex() {
                at = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz;
            }
            """ + RiverNoise + """
            void fragment() {
                vec2 p = at.xz;
                float scale = max(length(dFdx(p)),length(dFdy(p)));
                float relief = grain(p*1.72);
                float chips = grain(p*13.7);
                float sand = mix(grain(p*64.),.5,smoothstep(.005,.024,scale));
                float aggregate = mix(grain(p*117.),.5,smoothstep(.002,.012,scale));
                float weather = grain(p*vec2(.68,.24) + .23*relief);
                float across = UV.x - 2.25;
                float wander = .14*(grain(vec2(p.y*.19,8.))-.5);
                float track = abs(abs(across+wander)-.79);
                float polish = 1.-smoothstep(.06,.32,track+.085*(chips-.5));
                float margin = abs(across)+.36*(relief-.5)+.19*(chips-.5)+.17*(sand-.5);
                float verge = smoothstep(1.63,2.18,margin);
                float worn = max(smoothstep(139.,148.,p.y+relief*1.7),1.-smoothstep(-54.,-47.,p.y+relief*1.7));
                float dirt = max(verge,smoothstep(.05,.94,worn+.34*(chips-.5)+.24*(sand-.5)));
                vec3 tar = mix(vec3(.039,.046,.054),vec3(.116,.115,.108),weather);
                float mineral = smoothstep(.60,.84,sand*.66+aggregate*.34);
                tar *= (.54+.24*relief+.22*chips+.48*aggregate+.16*sand)*(1.-.24*polish);
                tar += vec3(.064,.061,.055)*mineral;
                // Discontinuous hairline fractures follow stress near the shoulder.
                float fault = grain(p*vec2(.85,.51)+relief*.32+chips*.054+sand*.018);
                float gap = abs(fault-.47);
                float crack = (1.-smoothstep(.003,.012+min(.025,fwidth(fault)),gap))
                    * smoothstep(.52,.75,grain(p*.84))*(1.-smoothstep(.009,.04,scale));
                tar *= 1.-.69*crack;
                vec3 gravel = mix(vec3(.088,.064,.043),vec3(.35,.28,.18),.38*relief+.33*chips+.29*sand);
                float wet = autumn ? .29+.65*smoothstep(.44,.77,weather+.12*polish) : 0.;
                ALBEDO = mix(tar,gravel,dirt)*(1.-wet*.45);
                ROUGHNESS = clamp(mix(.86-.17*polish,.32,wet)+.16*(sand-.5)+.08*dirt,.18,1.);
                SPECULAR = .29;
                NORMAL = normalize(NORMAL + mat3(VIEW_MATRIX)*vec3(aggregate-.5,0.,sand-.5)*.16);
                // Fade into paired ruts beyond the last gate and narrow the
                // gravel approach onto the actual width of the timber ramp.
                float landing = 1.-smoothstep(-87.,-82.,p.y);
                if (landing > 0. && abs(p.x)+.26*(relief-.5)+.12*(chips-.5) > mix(2.4,.74,landing)) discard;
                float meadow = smoothstep(144.,150.,p.y);
                if (margin > 2.20 || meadow > .45+.27*polish+.17*relief+.11*chips) discard;
            }
            """ } };
        pavement.SetShaderParameter("autumn", VillageSeason.Autumn);
        core.GetNode<MeshInstance3D>("AgentBExteriorWorld/AgentB_TerrainRoadKit/URMAN_AgentB_TerrainRoadKit/Road_Main").MaterialOverride = pavement;
        core.GetNode<MeshInstance3D>("NorthContinuousWinterRoads/Main").MaterialOverride = pavement;
    }
}
