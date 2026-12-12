using Godot;
using System;
using System.Runtime.InteropServices;

namespace Urman.Godot;

// A separate inextensible skin for the hinged bonnet. In rest space each cell
// is 27 x 27 mm. Project in-plane lengths after moving the latch and rails,
// letting the excess length go out of plane. Only runs on a damaging contact.
public partial class BabayCrush
{
    const int NX=65, NZ=41;
    const float Step=.027f;
    readonly ImageTexture?[] _sheets=new ImageTexture?[2];
    Vector3[]? _points;
    float[]? _mobility;
    static Vector3 Rest(int x,int z)=>new((x-32)*Step,1.055f,-1.76f+Step*z);
    public ImageTexture? Sheet() => _count==0 ? null : _sheets[_active];

    private void Fold()
    {
        var q = _points ??= new Vector3[NX*NZ];
        var k = _mobility ??= new float[NX*NZ];
        Array.Clear(k);
        for (int x=0;x<NX;x++)
        {
            float at=(x-32)*Step;
            float take=0, twist=0, skew=0;
            for (int m=0;m<_count;m++)
            {
                ref readonly var h=ref _loads[m];
                if (!h.End || h.Direction>0) continue;
                float side=(at-h.Centre.X)/h.Width;
                float pinch=h.Depth*Smooth(1.0f-.59f*side*side)*Smooth((h.Centre.Y+.02f)/.72f);
                take+=pinch;
                skew+=pinch*(h.Slip*.21f+side*.04f);
                twist+=pinch*side;
            }
            take=Math.Min(.38f,take);
            var bias=MathF.Sqrt(take/.38f);
            for (int z=0;z<NZ;z++)
            {
                int i=z*NX+x;
                var rest=Rest(x,z);
                float t=z*Step;
                float rail=Smooth((MathF.Abs(at)-.67f)/.162f);
                float wedge=MathF.Min(.17f,MathF.Abs(twist)*.66f);
                float bow=twist*.245f+at*.053f+wedge*.45f;
                // Fold lines alternate direction. Their available height is
                // limited by the shortening of the sheet, not by impact speed.
                float Ridge(float mid,float half)=>MathF.Max(0,1-MathF.Abs(t-mid)/half);
                float height=bias*( -.034f*Ridge(.066f,.161f)
                    +.096f*Ridge(.190f+bow,.093f)-.059f*Ridge(.321f+bow,.086f)
                    +.152f*Ridge(.462f-bow*.55f+wedge*.77f,.153f)
                    -.024f*Ridge(.69f-bow*.33f,.119f)
                    +.058f*Ridge(.799f-bow,.11f)
                    -.041f*Ridge(.31f+at*.36f,.076f)
                    +.031f*Ridge(.65f+at*.29f,.062f));
                height*=.8f+.2f*bias;
                var hold=1-Smooth((t-.05f)/.825f);
                var bend=new Vector3(skew*hold,height,take*.90f*hold);
                var cell=Displacement(rest);
                float tie=MathF.Max(rail*.89f,1-Smooth(t/.081f));
                q[i]=rest+bend.Lerp(cell,tie);
                k[i]=Smooth(t/.095f)*Smooth((1.01f-t)/.15f)*(1-rail*.88f);
            }
        }

        void Link(int i,int j,float length,float compliance)
        {
            float mass=k[i]+k[j];
            if (mass<=.00001f) return;
            var edge=q[j]-q[i];
            float len=edge.Length();
            if (len<.00001f) return;
            // Allow compressed creases to remain, resist stretching much more.
            var fix=edge*((len-length)/len/mass*(len<length?.36f:compliance));
            q[i]+=k[i]*fix;
            q[j]-=k[j]*fix;
        }
        for(int pass=0;pass<14;pass++)
        {
            for(int j=0;j<NZ;j++)
            for(int a=0;a<NX;a++)
            {
                int x=(pass&1)==0?a:NX-1-a, z=(pass&2)==0?j:NZ-1-j, i=z*NX+x;
                if(z>0)Link(i,i-NX,Step,.99f);
                if(x>0)Link(i,i-1,Step,.94f);
                if(z>0 && x>0)
                {
                    Link(i,i-1-NX,Step*1.414214f,.65f);
                    Link(i-1,i-NX,Step*1.414214f,.65f);
                }
            }
        }
        Span<Half> values=stackalloc Half[NX*NZ*4];
        int n=0;
        for(int z=0;z<NZ;z++)
        for(int x=0;x<NX;x++)
        {
            int i=z*NX+x;
            var shift=q[i]-Rest(x,z);
            float curvature=(z>0 && z<NZ-1)
                ? (q[i-NX]+q[i+NX]-q[i]*2f).Length()/Step : 0f;
            values[n++]=(Half)shift.X; values[n++]=(Half)shift.Y;
            values[n++]=(Half)shift.Z; values[n++]=(Half)curvature;
        }
        using var img=Image.CreateFromData(NX,NZ,false,Image.Format.Rgbah,MemoryMarshal.AsBytes(values));
        if (_sheets[_active] is {} old) old.Update(img);
        else _sheets[_active]=ImageTexture.CreateFromImage(img);
    }
}
