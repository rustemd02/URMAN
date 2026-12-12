using Godot;
using System;

namespace Urman.Godot;

public partial class MilashMarket
{
    private float _inspectRoll;
    private LoosePreview? _loose;

    // Only the inspection copy gets an open window. No physics nodes on shelves.
    private sealed class LoosePreview
    {
        private readonly MilashLooseFill[] _layers = new MilashLooseFill[2];
        private readonly MultiMesh[] _meshes = new MultiMesh[2];
        private readonly Node3D _root = new();
        private readonly Vector3 _size;
        private readonly bool _nails;

        internal LoosePreview(MeshInstance3D sample, bool nails)
        {
            _nails=nails;
            _size=sample.Mesh.GetAabb().Size;
            var shell=new ShaderMaterial { Shader=new Shader { Code="""
                shader_type spatial;
                uniform sampler2D print_map : source_color, filter_linear_mipmap_anisotropic;
                uniform vec3 dimensions;
                uniform bool nails;
                varying vec3 local;
                void vertex(){local=VERTEX/dimensions;}
                void fragment(){
                    vec2 p=local.xy;
                    float top=nails ? 0.515 : 0.248 + 0.017*sin(11.0*p.x) + 0.038*p.x;
                    float bottom=nails ? 0.155 : 0.031;
                    vec2 half_size=vec2(nails ? 0.408 : 0.47,(top-bottom)*0.5);
                    float radius=nails ? 0.063 : 0.018;
                    vec2 q=abs(p-vec2(0.0,(top+bottom)*0.5))-half_size+radius;
                    float edge=length(max(q,vec2(0.0)))+min(max(q.x,q.y),0.0)-radius;
                    if(local.z>0.38 && edge<0.0){discard;}
                    ALBEDO=texture(print_map,UV).rgb;
                    if(local.z>0.38 && edge<0.008){ALBEDO*=0.42;}
                    ROUGHNESS=0.56;
                }
                """ }};
            shell.SetShaderParameter("print_map",((BaseMaterial3D)sample.Mesh.SurfaceGetMaterial(0)).AlbedoTexture);
            shell.SetShaderParameter("dimensions",_size);
            shell.SetShaderParameter("nails",nails);
            sample.MaterialOverride=shell;
            sample.AddChild(_root);
            _root.AddChild(new MeshInstance3D {
                Mesh=new BoxMesh { Size=_size*new Vector3(.94f,.96f,.03f) },
                Position=new Vector3(0,_size.Y*.5f,0),
                MaterialOverride=new StandardMaterial3D { AlbedoColor=new Color(nails?"39271c":"341807") },
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
            var shape=Shape(nails);
            var rng=new Random(145);
            for(int layer=0;layer<_layers.Length;layer++)
            {
                var sim=_layers[layer]=new MilashLooseFill(nails,_size.Y/_size.X,layer);
                var mesh=_meshes[layer]=new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                    UseColors=true, Mesh=shape, InstanceCount=sim.Count,
                    CustomAabb=sample.Mesh.GetAabb() };
                for(int i=0;i<sim.Count;i++)
                {
                    float light=(.65f+.35f*rng.NextSingle())*(layer==0?1f:.68f);
                    mesh.SetInstanceColor(i,new Color(light,light,light));
                }
                _root.AddChild(new MultiMeshInstance3D { Multimesh=mesh,
                    CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
            }
        }

        private static ArrayMesh Shape(bool nails)
        {
            var tool=new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            if(nails)
            {
                // Unit of length is the contact diameter, local +Y points to the head.
                void Part(float y,float height,float a,float b) =>
                    tool.AppendFrom(new CylinderMesh { Height=height, BottomRadius=a, TopRadius=b,
                        RadialSegments=8, Rings=0 },0,new Transform3D(Basis.Identity,Vector3.Up*y));
                Part(-3.62f,1.04f,0,.32f);
                Part(.34f,6.88f,.32f,.32f);
                Part(3.92f,.28f,.82f,.79f);
            }
            else tool.AppendFrom(new SphereMesh { Radius=.54f, Height=1.12f, RadialSegments=5, Rings=2 },0,Transform3D.Identity);
            tool.SetMaterial(new StandardMaterial3D { VertexColorUseAsAlbedo=true,
                AlbedoColor=new Color(nails?"ccd5da":"cf803f"), Metallic=nails?.54f:0, Roughness=nails?.29f:.78f });
            return tool.Commit();
        }

        internal void Tick(float dt,float roll)
        {
            for(int layer=0;layer<_layers.Length;layer++)
            {
                var sim=_layers[layer];
                sim.Advance(dt,roll);
                for(int i=0;i<sim.Count;i++)
                {
                    int first=i*sim.Stride;
                    var p=sim.Points[first+sim.Stride/2];
                    var axis=sim.Points[first+sim.Stride-1]-sim.Points[first];
                    float angle=_nails ? axis.Angle()-Mathf.Pi*.5f : i*2.4f+p.X*8+p.Y*6;
                    var basis=new Basis(Vector3.Back,angle).Scaled(Vector3.One*(sim.Diameter*_size.X));
                    var centre=new Vector3((p.X-.5f)*_size.X,p.Y*_size.X,_size.Z*(.29f-.125f*layer));
                    _meshes[layer].SetInstanceTransform(i,new Transform3D(basis,centre));
                }
            }
        }

        internal void Remove() { _root.Hide(); _root.QueueFree(); }
    }
}
