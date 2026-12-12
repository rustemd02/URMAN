// Beam solve and plastic flow adapted to C# from dicnunz/vehicle-physics,
// deformer.gd (blob e193e08aa157136fdeb77940ea3e011ce7e0e396).
// Copyright (c) 2026 dicnunz. MIT, see dicnunz-LICENSE.txt.
// The Niva's topology, loading, panel attachment and mesh bindings are local.
using System;
using Godot;

namespace Urman.Godot;

public partial class BabayCrush
{
    // One finite solve per damage event. Chassis motion and road contact
    // remain the responsibility of VehicleController.
    private const int Across=9, Levels=4, Stations=19, Slice=Across*Levels, N=Slice*Stations;
    private const float Pitch=.21f, H=1f/240;
    private struct Beam
    {
        public int A,B;
        public float Original, Length, Stiffness, Yield, Lambda, BreakAt;
        public bool Broken;
    }
    private sealed class Frame
    {
        public readonly Vector3[] Points=new Vector3[N], Goals=new Vector3[N], Delta=new Vector3[N];
        public readonly Beam[] Members=new Beam[N*6];
        public readonly float[] MassInv=new float[N];
        public int Count;
        public void Add(int a,int b,bool edge,bool rail)
        {
            float len=Points[a].DistanceTo(Points[b]);
            float stiff=rail?580000f:(edge?192000f:414000f);
            Members[Count++]=new Beam
            {
                A=a,B=b,Original=len,Length=len,Stiffness=stiff,
                Yield=stiff*len*(rail?.061f:edge?.048f:.085f),BreakAt=rail?1.38f:edge?1.23f:1.55f
            };
        }
    }

    private Frame? _frame;
    public int FailedLinks { get; private set; }
    public float PlasticWork { get; private set; }
    private static Vector3 FramePoint(int x,int y,int z)=>new((x-4)*Pitch,.495f+y*Pitch,z*Pitch-1.85f);
    private void SolveFrame()
    {
        var f=_frame ??= new Frame();
        FailedLinks=0;
        PlasticWork=0;
        f.Count=0;
        for(int z=0;z<Stations;z++)
        for(int y=0;y<Levels;y++)
        for(int x=0;x<Across;x++)
        {
            int i=z*Slice+y*Across+x;
            var at=FramePoint(x,y,z);
            bool edge=z<4 || z>14 || x is 0 or 8;
            bool rail=x is 2 or 6 && y==0;
            f.Points[i]=at;
            f.Goals[i]=Pressure(at);
            f.MassInv[i]=rail?.16f:edge?1.25f:.37f;
            if(x>0)f.Add(i,i-1,edge,false);
            if(y>0)f.Add(i,i-Across,edge,false);
            if(z>0)f.Add(i,i-Slice,edge,rail);
            if(y>0 && x>0)f.Add(i,i-1-Across,edge,false);
            if(z>0 && x>0)f.Add(i,i-1-Slice,edge,false);
            if(z>0 && y>0)f.Add(i,i-Across-Slice,edge,false);
        }

        for(int step=1;step<=11;step++)
        {
            for(int i=0;i<N;i++)
            {
                var rest=FramePoint(i%Across,i%Slice/Across,i/Slice);
                var w=step<=8 ? step/8f : 1f;
                f.Points[i]=f.Points[i].Lerp(rest+w*f.Goals[i],step<=8?.68f:.16f);
            }
            var bars=f.Members;
            for(int i=0;i<f.Count;i++)bars[i].Lambda=0;
            for(int pass=0;pass<4;pass++)
            for(int j=0;j<f.Count;j++)
            {
                ref var beam=ref bars[(pass&1)==0?j:f.Count-1-j];
                if(beam.Broken)continue;
                int a=beam.A,b=beam.B;
                var offset=f.Points[b]-f.Points[a];
                var distance=offset.Length();
                if(distance<.00001f)continue;
                float compliance=1/(beam.Stiffness*H*H);
                float correction=(-(distance-beam.Length)-compliance*beam.Lambda)
                    /(f.MassInv[a]+f.MassInv[b]+compliance);
                beam.Lambda+=correction;
                var push=offset*(correction/distance);
                f.Points[a]-=push*f.MassInv[a];
                f.Points[b]+=push*f.MassInv[b];
            }
            for(int i=0;i<f.Count;i++)
            {
                ref var beam=ref bars[i];
                if(beam.Broken)continue;
                var distance=f.Points[beam.A].DistanceTo(f.Points[beam.B]);
                var extension=distance-beam.Length;
                var threshold=beam.Yield/beam.Stiffness;
                if(MathF.Abs(extension)>threshold)
                {
                    float change=(extension-MathF.CopySign(threshold,extension))*Math.Min(160*H,1);
                    float prior=beam.Length;
                    beam.Length=Math.Clamp(prior+change,.35f*beam.Original,1.10f*beam.Original);
                    PlasticWork+=MathF.Abs(beam.Length-prior)*beam.Yield;
                }
                if(distance>beam.Original*beam.BreakAt && MathF.Abs(beam.Lambda)/(H*H)>beam.Yield*1.9f)
                {
                    beam.Broken=true;
                    FailedLinks++;
                }
            }
        }
        for(int i=0;i<N;i++)
            f.Delta[i]=f.Points[i]-FramePoint(i%Across,i%Slice/Across,i/Slice);
    }

    // Trilinear binding of the outer steel. Keep local press marks that are
    // smaller than a cell without adding thousands of permanent nodes.
    public Vector3 Displacement(Vector3 at)
    {
        if(_frame is null || _count==0)return Vector3.Zero;
        var u=((at-FramePoint(0,0,0))/Pitch).Clamp(Vector3.Zero,new Vector3(Across-1,Levels-1,Stations-1));
        int x=Math.Min((int)u.X,Across-2),y=Math.Min((int)u.Y,Levels-2),z=Math.Min((int)u.Z,Stations-2);
        int i=z*Slice+y*Across+x;
        var data=_frame.Delta;
        var row0=data[i].Lerp(data[i+1],u.X-x);
        var row1=data[i+Across].Lerp(data[i+Across+1],u.X-x);
        i+=Slice;
        var row2=data[i].Lerp(data[i+1],u.X-x);
        var row3=data[i+Across].Lerp(data[i+Across+1],u.X-x);
        var relaxed=row0.Lerp(row1,u.Y-y).Lerp(row2.Lerp(row3,u.Y-y),u.Z-z);
        // Restrict propagated loads to the shell. The frame must not push
        // a rigid radio through the instrument panel on a frontal hit.
        float mask=Smooth((at.Y-.24f)/.22f)*Smooth((1.45f-at.Y)/.4f);
        mask*=MathF.Max(Smooth((MathF.Abs(at.X)-.41f)/.24f),Smooth((MathF.Abs(at.Z)-.56f)/.32f));
        return (relaxed*mask).Lerp(Pressure(at),.43f);
    }
}
