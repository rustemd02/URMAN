using Godot;
using System;
using System.Collections.Generic;

namespace Urman.Godot;

// Long triangles on the original sheet metal turned a small dent into a cut
// across an entire door. Bisect only long edges, retaining the UV and normal
// seams. Both triangles sharing an edge use its identical midpoint.
internal static class SkinRefinement
{
    private static readonly Dictionary<ulong, WeakReference<ArrayMesh>> Shells = new();
    public static void Fit(Node3D car)
    {
        foreach (var part in new[] {"NivaBody","NivaHood","NivaHatch","NivaInterior"})
        {
            var instance = car.GetNode<MeshInstance3D>(part);
            if (instance.Mesh is not ArrayMesh src) continue;
            var key = src.GetInstanceId();
            if (part != "NivaInterior" && Shells.TryGetValue(key,out var entry)
                && entry.TryGetTarget(out var shared) && GodotObject.IsInstanceValid(shared))
            {
                instance.Mesh = shared;
                continue;
            }
            var dst = new ArrayMesh();
            int corners = 0;
            for (int i=0;i<src.GetSurfaceCount();i++)
            {
                using var arrays=src.SurfaceGetArrays(i);
                var token=src.SurfaceGetName(i);
                var mat=src.SurfaceGetMaterial(i);
                bool inner=part=="NivaInterior";
                if (part=="NivaBody" && mat?.ResourceName=="NivaEnamel") SeatLiner(arrays);
                if (!inner || token is "2c2d30|vinyl" or "14161a|vinyl" or "25272a|vinyl" or "abaea4|metal" or "3a3833|vinyl" or "302f2b|vinyl" or "5a5046|cloth" or "262826|plastic")
                {
                    var pitch = mat?.ResourceName switch
                    {
                        "e6e5db__enamel" => .036f,
                        "NivaEnamel" => .084f,
                        "NivaTrim" => .11f,
                        "NivaMechanical" => .20f,
                        _ => .12f
                    };
                    Split(arrays,part=="NivaHood" ? .032f : pitch);
                }
                // Imported UV set 3 lives in a custom channel. Its GLB bit
                // flags cannot be reused when emitting a new Godot surface.
                for (int j=(int)Mesh.ArrayType.Custom0;j<(int)Mesh.ArrayType.Bones;j++)
                    arrays[j]=default(Variant);
                dst.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
                dst.SurfaceSetMaterial(i,mat);
                dst.SurfaceSetName(i,token);
                var count=arrays[(int)Mesh.ArrayType.Index].AsInt32Array().Length;
                corners+=count!=0?count:arrays[0].AsVector3Array().Length;
            }
            dst.SetMeta("expectedTriangleCorners",corners);
            dst.SetMeta("manualTriangleCorners",src.GetMeta("manualTriangleCorners",0));
            if(part!="NivaInterior") Shells[key]=new WeakReference<ArrayMesh>(dst);
            instance.Mesh=dst;
        }
    }

    // The exported enamel surface also contains the old inside pull. Press
    // only its hidden backing into the door, leaving the jamb and sill intact.
    private static void SeatLiner(global::Godot.Collections.Array a)
    {
        var p=a[0].AsVector3Array();
        for(int i=0;i<p.Length;i++)
        {
            float x=MathF.Abs(p[i].X);
            if(x<.656f || x>.718f || p[i].Z is < -.499f or > .45f || p[i].Y is < .548f or > 1.09f) continue;
            p[i].X=MathF.CopySign(.718f,p[i].X);
        }
        a[0]=p;
    }

    private static void Split(global::Godot.Collections.Array a,float pitch)
    {
        const int V=(int)Mesh.ArrayType.Vertex, N=(int)Mesh.ArrayType.Normal,
            UV=(int)Mesh.ArrayType.TexUV,T=(int)Mesh.ArrayType.Tangent,I=(int)Mesh.ArrayType.Index;
        var source=a[I].AsInt32Array();
        if(source.Length==0)return;
        var pos=new List<Vector3>(a[V].AsVector3Array());
        var norm=new List<Vector3>(a[N].AsVector3Array());
        var tex=new List<Vector2>(a[UV].AsVector2Array());
        int secondUV=(int)Mesh.ArrayType.TexUV2;
        int colour=(int)Mesh.ArrayType.Color;
        var light=new List<Vector2>(a[secondUV].AsVector2Array());
        var colors=new List<Color>(a[colour].AsColorArray());
        var edges=new Dictionary<(int,int),int>();
        var output=new List<int>(source.Length);
        int Half(int first,int second)
        {
            var edge=(Math.Min(first,second),Math.Max(first,second));
            if(edges.TryGetValue(edge,out var id))return id;
            id=pos.Count;
            pos.Add((pos[first]+pos[second])*.5f);
            norm.Add((norm[first]+norm[second]).Normalized());
            if(tex.Count>0)tex.Add((tex[first]+tex[second])*.5f);
            if(light.Count>0)light.Add((light[first]+light[second])*.5f);
            if(colors.Count>0)colors.Add(colors[first].Lerp(colors[second],.5f));
            edges.Add(edge,id);
            return id;
        }
        void Face(int x,int y,int z)
        {
            var xy=pos[x].DistanceSquaredTo(pos[y]);
            var yz=pos[y].DistanceSquaredTo(pos[z]);
            var zx=pos[z].DistanceSquaredTo(pos[x]);
            if(Math.Max(xy,Math.Max(yz,zx))<=pitch*pitch)
            {
                output.Add(x);output.Add(y);output.Add(z);return;
            }
            if(yz>xy && yz>=zx)(x,y,z)=(y,z,x);
            else if(zx>xy && zx>yz)(x,y,z)=(z,x,y);
            int mid=Half(x,y);
            Face(x,mid,z);
            Face(mid,y,z);
        }
        for(int i=0;i<source.Length;i+=3)Face(source[i],source[i+1],source[i+2]);
        if(edges.Count==0)return;
        a[V]=pos.ToArray();
        a[N]=norm.ToArray();
        a[I]=output.ToArray();
        if(tex.Count!=0)a[UV]=tex.ToArray();
        if(light.Count!=0)a[secondUV]=light.ToArray();
        if(colors.Count!=0)a[colour]=colors.ToArray();
        a[T]=default(Variant);
    }
}
