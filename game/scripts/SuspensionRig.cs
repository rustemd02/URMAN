using Godot;

namespace Urman.Godot;

// Each stay meets its crossbeam at a section centre. Adjacent runs share
// that moving endpoint; only the four saddles on the banks are fixed.
internal sealed class SuspensionRig
{
    private const int N = Act1ConnectedWorld.SuspensionDeckSections;
    private readonly Vector3[] _deck = new Vector3[N+2];
    private readonly MultiMesh _lines, _iron, _beams;
    private readonly Vector3 _origin;

    private static MultiMesh Batch(Node3D parent, string name, Vector3 origin, Mesh mesh, Material material, int count)
    {
        var instances=new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
            Mesh=mesh, InstanceCount=count };
        parent.AddChild(new MultiMeshInstance3D { Name=name, Position=origin, MaterialOverride=material, Multimesh=instances });
        return instances;
    }

    private static CylinderMesh Round() => new() { Height=1,TopRadius=.5f,BottomRadius=.5f,RadialSegments=10,Rings=0 };

    private static Transform3D Between(Vector3 a,Vector3 b,float diameter)
    {
        var axis=b-a;
        var y=axis.Normalized();
        var x=y.Cross(Mathf.Abs(y.Z)>.9f ? Vector3.Up : Vector3.Back).Normalized();
        return new Transform3D(new Basis(x*diameter,axis,x.Cross(y)*diameter),(a+b)*.5f);
    }

    internal SuspensionRig(Node3D banks, Node3D span, Vector3 near, Vector3 far)
    {
        _origin=(near+far)*.5f;
        for(int i=0;i<N+2;i++)
        {
            float t=Mathf.Clamp((i-.5f)/N,0,1);
            _deck[i]=near.Lerp(far,t)-Vector3.Up*(.75f*Mathf.Sin(Mathf.Pi*t));
        }
        var steel=new StandardMaterial3D { AlbedoColor=new Color("55483e"),Metallic=.61f,Roughness=.63f };
        var cord=PainterlyMaterialLibrary.ForColor("786449","fabric");
        var timber=PainterlyMaterialLibrary.ForColor("514231","wood");
        _lines=Batch(span,"RunningCables",_origin,Round(),cord,2*(3*(N+1)+N));
        _iron=Batch(span,"CableClamps",_origin,Round(),steel,2*N*4);
        _beams=Batch(span,"SuspendedCrossbeams",_origin,new BoxMesh { Size=Vector3.One },timber,N);
        var anchors=Batch(banks,"AnchorIron",_origin,Round(),steel,4*6);
        var stays=Batch(banks,"BankStays",_origin,Round(),cord,4);
        int n=0;
        foreach(int sign in new[]{-1,1})
        foreach(float side in new[]{-1f,1f})
        {
            var foot=(sign>0?near:far)-_origin;
            var head=foot+new Vector3(side*.91f,1.76f,0);
            var pin=foot+new Vector3(side*1.24f,.18f,sign*1.85f);
            stays.SetInstanceTransform(n,Between(head,pin,.063f));
            anchors.SetInstanceTransform(n*6,Between(pin-Vector3.Up*.75f,pin+Vector3.Up*.13f,.145f));
            anchors.SetInstanceTransform(n*6+1,Between(pin-Vector3.Up*.04f,pin+Vector3.Up*.04f,.19f));
            for(int j=0;j<2;j++)
            {
                var saddle=foot+new Vector3(side*(j==0?.905f:.95f),j==0?1.76f:.95f,0);
                anchors.SetInstanceTransform(n*6+2+j,Between(saddle-Vector3.Right*.17f,saddle+Vector3.Right*.17f,.125f));
                var clamp=head.Lerp(pin,.13f+.07f*j);
                var along=(pin-head).Normalized()*.035f;
                anchors.SetInstanceTransform(n*6+4+j,Between(clamp-along,clamp+along,.094f));
            }
            n++;
        }
        Update(null);
    }

    internal void Update(Transform3D[]? motion)
    {
        int line=0,iron=0;
        for(int sign=-1;sign<=1;sign+=2)
        {
            Vector3 lastMain=default,lastRail=default,lastGuard=default;
            for(int i=0;i<N+2;i++)
            {
                bool end=i==0 || i==N+1;
                var pose=end || motion==null ? Transform3D.Identity : motion[i-1];
                var deck=pose*_deck[i]-_origin;
                float t=Mathf.Clamp((i-.5f)/N,0,1);
                var up=pose.Basis.Y;
                var right=pose.Basis.X;
                var rail=deck+right*(sign*(end?.91f:.78f));
                var main=rail+up*(1.76f-.62f*4*t*(1-t));
                var hand=rail+up*.95f;
                var guard=rail+up*.47f;
                if(i>0)
                {
                    _lines.SetInstanceTransform(line++,Between(lastMain,main,.056f));
                    _lines.SetInstanceTransform(line++,Between(lastRail,hand,.043f));
                    _lines.SetInstanceTransform(line++,Between(lastGuard,guard,.021f));
                }
                lastMain=main; lastRail=hand; lastGuard=guard;
                if(end) continue;
                var basePoint=rail-up*.185f;
                _lines.SetInstanceTransform(line++,Between(basePoint,main,.023f));
                _iron.SetInstanceTransform(iron++,Between(main-up*.064f,main+up*.045f,.085f));
                _iron.SetInstanceTransform(iron++,Between(hand-up*.042f,hand+up*.042f,.063f));
                _iron.SetInstanceTransform(iron++,Between(basePoint-up*.046f,basePoint+up*.13f,.06f));
                var bolt=deck+right*(sign*.62f);
                _iron.SetInstanceTransform(iron++,Between(bolt+up*.013f,bolt+up*.039f,.046f));
                if(sign<0) _beams.SetInstanceTransform(i-1,new Transform3D(
                    new Basis(right*1.72f,up*.115f,pose.Basis.Z*.15f),deck-up*.17f));
            }
        }
    }
}
