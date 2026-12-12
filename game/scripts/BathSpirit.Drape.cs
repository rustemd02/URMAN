using Godot;

namespace Urman.Godot;

public partial class BathSpirit
{
    // A solid figure for the corner. No billboard in the playable room.
    // The hem, shoulders and hood use different section axes; tightly folded
    // vertical ridges soften into broad, shallow folds across the shoulders.
    private void BuildDrape()
    {
        _chest=new Node3D { Name="Ribs",Position=Vector3.Up*1.35f };
        _shoulders=new Node3D { Name="Mantle" };
        _headPivot=new Node3D { Name="Neck",Position=new(-.046f,.39f,.033f) };
        AddChild(_chest);_chest.AddChild(_shoulders);_shoulders.AddChild(_headPivot);
        _chestBase=_chest.Position;
        _shouldersBase=_shoulders.Position;
        var pieces=new List<MeshInstance3D>();
        static StandardMaterial3D Dye(string tint,float rough) => new(){
            AlbedoColor=new(tint),Roughness=rough,MetallicSpecular=.22f,
            CullMode=BaseMaterial3D.CullModeEnum.Disabled
        };
        var linen=Dye("171d23",.84f);
        var shadow=Dye("080a0c",.96f);
        var strands=Dye("0e1114",.54f);
        void Form(Node3D owner,string name,Material mat,int sides,float pleats,
            params (float Y,float X,float Z,float W,float D)[] rows)
        {
            using var tool=new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            for(int j=0;j<rows.Length;j++)
            for(int i=0;i<sides;i++)
            {
                var (y,x,z,w,d)=rows[j];
                var a=i*Mathf.Tau/sides;
                var wave=1+pleats*(.72f*Mathf.Sin(13*a+.43f*y)+.38f*Mathf.Sin(21*a-.8f*y)+.20f*Mathf.Sin(7*a+1.4f*y));
                var hem=j==0?pleats*.13f*Mathf.Sin(5*a+.8f):0;
                tool.AddVertex(new(x+Mathf.Cos(a)*w*wave,y+hem,z+Mathf.Sin(a)*d*wave));
            }
            for(int j=0;j<rows.Length-1;j++)
            for(int i=0;i<sides;i++)
            {
                int a=j*sides+i,b=j*sides+(i+1)%sides;
                tool.AddIndex(a);tool.AddIndex(b);tool.AddIndex(b+sides);
                tool.AddIndex(a);tool.AddIndex(b+sides);tool.AddIndex(a+sides);
            }
            tool.GenerateNormals();
            var mesh=new MeshInstance3D {Name=name, Mesh=tool.Commit(),MaterialOverride=mat,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off};
            owner.AddChild(mesh);pieces.Add(mesh);
        }
        Form(_chest,"Skirt",linen,64,.084f,
            (-1.326f,.012f,0,.266f,.18f),(-1.28f,0,0,.241f,.17f),(-1.11f,0,0,.208f,.15f),
            (-.71f,-.015f,0,.192f,.132f),(-.34f,.018f,0,.174f,.12f),(-.10f,.01f,0,.16f,.12f),
            (.11f,0,0,.193f,.128f),(.245f,-.01f,.014f,.219f,.116f),(.32f,-.03f,0,.12f,.09f));
        Form(_shoulders,"Shawl",linen,56,.055f,
            (.01f,0,.006f,.21f,.14f),(.12f,0,.003f,.245f,.151f),(.236f,-.015f,0,.264f,.143f),
            (.274f,-.027f,0,.246f,.125f),(.328f,-.035f,.017f,.146f,.11f),(.411f,-.045f,.032f,.082f,.08f));
        Form(_headPivot,"FaceInShadow",shadow,24,0,
            (-.043f,0,.067f,.028f,.05f),(.009f,-.02f,.084f,.078f,.095f),
            (.15f,-.038f,.072f,.096f,.111f),(.21f,-.035f,.043f,.025f,.03f));
        Form(_headPivot,"Hair",strands,52,.064f,
            (-.14f,.011f,-.033f,.127f,.083f),(-.04f,0,-.013f,.129f,.115f),
            (.068f,-.035f,.022f,.133f,.146f),(.16f,-.047f,.057f,.127f,.147f),
            (.224f,-.04f,.045f,.092f,.106f),(.248f,-.038f,.033f,.044f,.058f),(.255f,-.035f,.03f,.002f,.002f));
        foreach(int sign in new[]{-1,1})
        {
            float s=sign;
            Form(_shoulders,"Sleeve"+sign,linen,36,.094f,
                (-.53f,.263f*s,.076f,.074f,.082f),(-.39f,.263f*s,.056f,.062f,.069f),
                (-.115f,.245f*s,.02f,.057f,.064f),(.018f,.234f*s,.007f,.074f,.077f),
                (.18f,.222f*s,0,.077f,.104f),(.254f,.202f*s,0,.046f,.077f),(.27f,.198f*s,0,.019f,.044f));
            Form(_shoulders,"Palm"+sign,shadow,14,0,
                (-.609f,.26f*s,.108f,.026f,.047f),(-.54f,.263f*s,.093f,.031f,.048f),(-.46f,.26f*s,.07f,.022f,.035f));
            for(int n=0;n<5;n++)
            {
                float z=.068f+.019f*n,x=s*(n==4?.239f:.262f),y=-.67f-.035f*Mathf.Sin(n*.95f);
                Form(_shoulders,"Finger"+sign+"_"+n,shadow,7,0,
                    (y,x-.015f*s,z+.014f,.004f,.005f),(y+.035f,x,z+.003f,.008f,.009f),(-.585f,x,z,.009f,.011f));
            }
            for(int n=0;n<4;n++)
            {
                float x=-.047f+s*(.067f+.015f*n);
                Form(_headPivot,"Lock"+sign+"_"+n,strands,9,.044f,
                    (-.173f-.073f*Mathf.Sin(n*5+s),x-.01f,.157f-.022f*n,.002f,.004f),
                    (-.056f,x+.01f,.166f-.02f*n,.014f,.017f),(.1f,x,.155f-.014f*n,.022f,.026f),
                    (.213f,x*.78f,.094f,.016f,.025f));
            }
        }
        _parts=pieces.ToArray();
    }
}
