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
        var mesh = StreetSurface(road.GlobalTransform.AffineInverse() * layer.GlobalTransform, false);
        mesh.SurfaceSetMaterial(0, road.Mesh.SurfaceGetMaterial(0));
        road.Mesh = mesh;
        road.MaterialOverride = PainterlyMaterialLibrary.ForColor("c2c8c9", "snow_road");
    }

    // Resampling heights on a second grid cuts through the jittered diagonals,
    // even at 30 cm spacing. Clip the original triangles to the road instead.
    private static ArrayMesh StreetSurface(Transform3D local, bool north)
    {
        var axis = AgentBAct1Layout.MainRoadAxis.Concat(AgentBAct1Layout.ZiratRoadAxis.Skip(1)).ToArray();
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        var faces = AgentBAct1HeightField.TerrainFaces;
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
                float Width(Vector3 p) => Mathf.Lerp(start.Y < -54 ? 1.9f : 2.25f,
                    end.Y < -54 ? 1.9f : 2.25f, T(p.Z));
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

    private static void DressMainStreet(Node3D core)
    {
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
                float coarse = grain(p * 1.65);
                float fine = grain(p * 52.);
                float grit = mix(fine,.5,smoothstep(3.,16.,length(VERTEX)));
                float weather = grain(p * vec2(.72,.26));
                float lateral = abs(UV.x - 2.25);
                float wheel = 1. - smoothstep(.08,.38,abs(lateral - .79 + .06*sin(p.y*.54)));
                float edge = smoothstep(1.65,2.25,lateral + .22*(coarse-.5) + .13*grit);
                float dirt = max(edge,1.-smoothstep(-54.,-49.,p.y + coarse));
                vec3 tar = mix(vec3(.048,.052,.054),vec3(.118,.115,.106),weather);
                tar *= (.63 + .42*coarse + .34*grit) * (1.-.19*wheel);
                vec3 gravel = mix(vec3(.12,.085,.054),vec3(.32,.259,.175),coarse*.65 + grit*.35);
                float wet = autumn ? .32 + .6*smoothstep(.48,.75,weather) : 0.;
                ALBEDO = mix(tar,gravel,dirt) * (1.-wet*.45);
                ROUGHNESS = mix(.84-.1*wheel,.31,wet) + .06*grit;
                SPECULAR = .29;
            }
            """ } };
        pavement.SetShaderParameter("autumn", VillageSeason.Autumn);
        core.GetNode<MeshInstance3D>("AgentBExteriorWorld/AgentB_TerrainRoadKit/URMAN_AgentB_TerrainRoadKit/Road_Main").MaterialOverride = pavement;
        core.GetNode<MeshInstance3D>("NorthContinuousWinterRoads/Main").MaterialOverride = pavement;
    }
}
