using Godot;
using System;

namespace Urman.Godot;

// Two independent depth layers. Positions are in units of carton width.
// A nail is a chain of contact points constrained to a single rigid segment.
internal sealed class MilashLooseFill
{
    internal readonly Vector2[] Points;
    internal readonly int Stride, Count;
    internal readonly float Diameter, Height;
    private readonly Vector2[] _previous;
    private readonly int[] _heads, _next;
    private readonly int _cols;
    private readonly float _spacing;
    private float _time;
    private const float Step = 1f/90;

    internal MilashLooseFill(bool nails, float height, int layer)
    {
        Height=height;
        Stride=nails ? 9 : 1;
        Diameter=nails ? .045f : .052f;
        _spacing=Diameter*.93f;
        int columns=nails ? 2 : 17;
        int rows=nails ? 22 : 27;
        Count=columns*rows;
        Points=new Vector2[Count*Stride];
        _next=new int[Points.Length];
        _cols=(int)MathF.Ceiling(1/Diameter)+3;
        _heads=new int[_cols*((int)MathF.Ceiling(height/Diameter)+3)];
        var random=new Random(471+layer);
        for(int i=0;i<Count;i++)
        {
            float x=.045f+(.91f/columns)*(i%columns+.5f);
            float y=.045f+(i/columns)*Diameter*1.08f;
            float angle=(random.NextSingle()-.5f)*.07f;
            if(random.Next(2)==0) angle+=MathF.PI;
            Vector2 axis=Vector2.Right.Rotated(angle);
            for(int j=0;j<Stride;j++)
                Points[i*Stride+j]=new Vector2(x,y)+axis*((j-Stride/2)*_spacing)
                    +new Vector2(random.NextSingle()*.004f,random.NextSingle()*.004f);
        }
        _previous=(Vector2[])Points.Clone();
        if(nails)
        {
            // Start packed at different angles, rather than in shipping rows.
            for(int i=0;i<34;i++) Advance(Step,layer==0?1.8f:-1.6f);
            for(int i=0;i<32;i++) Advance(Step,0);
        }
    }

    internal void Advance(float dt, float roll)
    {
        _time+=Math.Min(dt,.06f);
        Vector2 acceleration=Vector2.Up.Rotated(-roll)*(Step*Step*24);
        while(_time>=Step)
        {
            _time-=Step;
            for(int i=0;i<Points.Length;i++)
            {
                var p=Points[i];
                var v=(p-_previous[i])*.989f;
                _previous[i]=p;
                Points[i]+=v.LimitLength(Diameter*.5f)+acceleration;
            }
            for(int pass=0;pass<5;pass++)
            {
                Array.Fill(_heads,-1);
                for(int i=0;i<Points.Length;i++)
                {
                    var p=Points[i];
                    int cell=(1+Math.Clamp((int)(p.X/Diameter),0,_cols-3))
                        +_cols*(1+Math.Clamp((int)(p.Y/Diameter),0,_heads.Length/_cols-3));
                    for(int y=cell-_cols;y<=cell+_cols;y+=_cols)
                    for(int x=y-1;x<=y+1;x++)
                    for(int j=_heads[x];j>=0;j=_next[j])
                    {
                        if(i/Stride==j/Stride) continue;
                        Vector2 d=p-Points[j];
                        float sq=d.LengthSquared();
                        if(sq>=Diameter*Diameter || sq<1e-12f) continue;
                        var shift=d*(.49f*(Diameter/MathF.Sqrt(sq)-1));
                        p+=shift;
                        Points[j]-=shift;
                    }
                    Points[i]=p;
                    _next[i]=_heads[cell];
                    _heads[cell]=i;
                }
                Constrain();
            }
        }
    }

    private void Constrain()
    {
        float r=Diameter*.5f+.026f;
        for(int i=0;i<Points.Length;i+=Stride)
        {
            Vector2 centre=Points[i],axis=Vector2.Zero;
            if(Stride>1)
            {
                centre=Vector2.Zero;
                for(int j=0;j<Stride;j++)
                {
                    centre+=Points[i+j];
                    axis+=Points[i+j]*(j-Stride/2);
                }
                centre/=Stride;
                axis=axis.Normalized()*_spacing;
            }
            var extent=axis.Abs()*(Stride/2)+Vector2.One*r;
            centre=centre.Clamp(extent,new Vector2(1,Height)-extent);
            for(int j=0;j<Stride;j++) Points[i+j]=centre+axis*(j-Stride/2);
        }
    }
}
