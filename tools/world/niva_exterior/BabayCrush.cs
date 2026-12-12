using Godot;
using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Urman.Godot;

// A material-space displacement cage. Hinges and the shell share the same rest
// coordinates. Hits bend even the lamp bezel and the plate, without copying
// the imported 100k-triangle mesh or changing collision or occupant placement.
public partial class BabayCrush : Node
{
    const int X = 37, Y = 29, Z = 69, Stride = 10;
    readonly ImageTexture3D?[] _volumes = new ImageTexture3D?[2];
    int _active;
    readonly record struct Load(Vector3 Centre, bool End, float Direction, float Severity,
        float Width, float Depth, float Slip, float Phase);
    readonly Load[] _loads = new Load[12];
    int _count;

    static float Smooth(float value)
    {
        var t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }
    static float Read(byte[] data,int at) => BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(at)) * .001f;

    // Replay the strongest loads, not the most recent brush against a wall.
    // The local scratch atlas carries all low-energy marks independently.
    void Prepare(byte[] records)
    {
        _count = 0;
        for (int i = 0; i + Stride <= records.Length; i += Stride)
        {
            float speed = Math.Min(14f, Read(records,i+6));
            if (speed < 1.15f) continue;
            var hit = new Vector3(Read(records,i),Read(records,i+2),Read(records,i+4));
            if (hit.Y > 1.17f) continue;
            bool end = MathF.Abs(hit.Z-.05f) > MathF.Abs(hit.X)*2.12f;
            float dir = MathF.CopySign(1f, end ? hit.Z : hit.X);
            float e = Smooth((speed-.65f)/12f);
            float slip = Math.Clamp(Read(records,i+8)/speed,-1f,1f);
            var centre = end ? new Vector3(hit.X,hit.Y,dir<0?-1.79f:1.93f)
                             : new Vector3(.84f*dir,hit.Y,hit.Z);
            var load = new Load(centre,end,dir,e,.12f+MathF.Sqrt(e)*(end?.597f:.405f),
                (.006f+e*(end?.403f:.154f)),slip,centre.X*3.4f+centre.Z*2.7f);
            int k = _count;
            while (k>0 && _loads[k-1].Severity < e)
            {
                if (k<_loads.Length) _loads[k]=_loads[k-1];
                --k;
            }
            if (k<_loads.Length) _loads[k]=load;
            if (_count<_loads.Length) ++_count;
        }
    }

    private Vector3 Pressure(Vector3 at)
    {
        var displacement = Vector3.Zero;
        for (int idx=0;idx<_count;idx++)
        {
            ref readonly var h = ref _loads[idx];
            var d = at - h.Centre;
            float e = h.Severity;
            float inward = -(h.End ? d.Z : d.X)*h.Direction;
            float lateral = (h.End ? d.X : d.Z) - h.Slip*.12f*inward;
            if (inward > .20f + e*1.14f || MathF.Abs(lateral)>1.65f*h.Width) continue;
            float height = d.Y / (.17f+.61f*MathF.Sqrt(e));
            float u = lateral / h.Width;
            float radial = u*u + height*height;
            if (radial>2.65f) continue;
            float contact = Smooth(1.02f-.54f*radial);
            float yield = Smooth(1f-inward/(.25f+e*1.04f));
            float force = contact * yield * h.Depth;
            if (force<.00002f) continue;
            // The flange stays low. Plastic folds peak behind the face and
            // flatten at the firewall. Stagger the ridges along the impact axis.
            // The skin of the bonnet has a separate constrained sheet.
            // Keep the frame rail low. A side rail crushes in short pleats.
            float fender=h.End?Smooth((at.Y-.81f)*6f)*Smooth((MathF.Abs(at.X)-.56f)*5.5f):0f;
            float rail=MathF.Abs(inward+.05f*u-.338f);
            float ridge=MathF.Max(0f,1f-rail/.164f);
            float creaseSide = Smooth(1f-MathF.Abs(lateral*.85f+d.Y*.42f)/(.07f+.07f*e));
            float depression=Smooth(1f-radial*4.9f);

            float compression = force * (h.End
                ? .826f+.092f*depression
                : .64f+.31f*depression+.17f*creaseSide-.29f*Smooth((radial-.83f)*3.1f));
            float buckle = force*(fender*(.21f*ridge-.049f)
                -.145f*Smooth((.76f-at.Y)*7.5f)-.018f);
            float shear = force*(h.Slip*.21f + u*.065f+fender*h.Phase*.022f*ridge);
            if(!h.End)
            {
                // A skin bends around the hem and the intrusion bar. The
                // neighbouring quarters are attached to a different flange.
                float door=Smooth((at.Z+.60f)/.14f)*Smooth((.56f-at.Z)/.14f);
                float jamb=Smooth(MathF.Abs(at.Z-.48f)/.12f)*Smooth(MathF.Abs(at.Z+.52f)/.13f);
                float hem=Smooth((at.Y-.40f)/.22f)*Smooth((1.21f-at.Y)/.19f);
                float fold=MathF.Max(0,1-MathF.Abs(d.Y+.23f*lateral-.045f*MathF.Abs(u))/.095f);
                float waist=Smooth(MathF.Abs(at.Y-.814f)/.158f);
                float wing=1-door;
                float archEdge=MathF.Abs(MathF.Sqrt(MathF.Pow(at.Z-(at.Z<0?-1.18f:1.10f),2)
                    +MathF.Pow(at.Y-.345f,2))-.393f);
                compression*=.31f+.69f*jamb*hem;
                compression+=force*hem*door*jamb*(.57f*fold-.21f*waist);
                compression+=force*wing*(.39f*fold-.38f*Smooth(1-archEdge/.105f));
                buckle+=force*wing*(-.24f+.19f*fold);
            }
            else if(h.Direction>0)
            {
                // Tailgate latch loads the lower edge but the two hinges
                // constrain the top. The aperture bends independently.
                float gate=Smooth((at.Y-.84f)/.14f)*Smooth((.68f-MathF.Abs(at.X))/.12f);
                float pinch=MathF.Max(0,1-MathF.Abs(at.Y-1.07f-.23f*lateral)/.125f);
                compression+=force*gate*(.55f*pinch-.20f);
                buckle-=force*gate*(.18f+.13f*pinch);
            }
            var move = h.End ? new Vector3(shear,buckle,-h.Direction*compression)
                             : new Vector3(-h.Direction*compression,buckle,shear);
            displacement += move*(1f-Math.Min(.9f,displacement.Length()*1.7f));
        }
        return displacement.LimitLength(.57f);
    }

    public ImageTexture3D? Rebuild(byte[] records)
    {
        Prepare(records);
        if (_count==0)
        {
            FailedLinks=0;
            PlasticWork=0;
            return null;
        }
        SolveFrame();
        var layers = new global::Godot.Collections.Array<Image>();
        using var owner = (global::Godot.Collections.Array)layers;
        Span<Half> row = stackalloc Half[X*Y*4];
        for (int z=0; z<Z; z++)
        {
            int k=0;
            for (int y=0;y<Y;y++)
            for (int x=0;x<X;x++)
            {
                Vector3 v = Displacement(new Vector3(x-18,y,z-34)/16f);
                row[k++]=(Half)v.X; row[k++]=(Half)v.Y; row[k++]=(Half)v.Z; row[k++]=(Half)0;
            }
            layers.Add(Image.CreateFromData(X,Y,false,Image.Format.Rgbah,MemoryMarshal.AsBytes(row)));
        }
        _active ^= 1;
        Fold();
        var volume = _volumes[_active];
        if (volume is null)
        {
            volume = new ImageTexture3D();
            var error = volume.Create(Image.Format.Rgbah,X,Y,Z,false,layers);
            if(error!=Error.Ok) throw new InvalidOperationException($"Niva crush volume: {error}");
            _volumes[_active]=volume;
        }
        else volume.Update(layers);
        foreach (var layer in layers) layer.Dispose();
        return volume;
    }
}
