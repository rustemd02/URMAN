using Godot;

namespace Urman.Godot;

public partial class MilashMarket
{
    // One continuous brick bond across the old piers and lintels. Work in shop
    // coordinates so courses also line up on the return around the corner.
    private void VillageWalls()
    {
        var wall = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            varying vec2 metres;
            void vertex() {
                vec3 p = (MODEL_MATRIX * vec4(VERTEX,1.0)).xyz;
                metres=vec2(p.z-p.x, p.y);
            }
            void fragment() {
                vec2 grid=metres/vec2(0.26,0.085);
                grid.x+=0.5*mod(floor(grid.y),2.0);
                vec2 cell=floor(grid);
                float fleck=fract(sin(dot(cell,vec2(12.9898,78.233)))*4375.5453);
                vec2 d=min(fract(grid),1.0-fract(grid))*vec2(0.26,0.085);
                float seam=min(d.x,d.y);
                float aa=max(0.001,fwidth(seam));
                float face=smoothstep(0.004-aa,0.004+aa,seam);
                vec3 lime=vec3(0.69,0.655,0.55)*(0.84+0.18*fleck);
                ALBEDO=mix(vec3(0.33,0.31,0.26),lime,face);
                ROUGHNESS=0.93;
            }
            """ }};
        void Skin(string name,float x,float y,float z,float w,float h,float yaw)
        {
            AddChild(new MeshInstance3D { Name=name,Position=new(x,y,z),RotationDegrees=new(0,yaw,0),
                Mesh=new QuadMesh { Size=new(w,h) }, MaterialOverride=wall,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        }
        Skin("OldCoopEast",4.352f,2.025f,0,8.98f,2.45f,90);
        Skin("OldCoopWest",-4.352f,2.025f,-1.02f,6.94f,2.45f,-90);
        Skin("ReturnHeader",-4.352f,2.825f,3.30f,1.70f,.85f,-90);
        Skin("ReturnPier",-4.352f,2.025f,4.32f,.34f,2.45f,-90);
        Skin("StreetPier",3.50f,2.025f,4.652f,1.70f,2.45f,0);
        Skin("StreetCorner",-4.20f,2.025f,4.652f,.30f,2.45f,0);
        Skin("StreetLintel",-.70f,2.825f,4.652f,6.7f,.85f,0);
        Skin("Yard",0,2.025f,-4.652f,8.70f,2.45f,180);
    }

    private void VillagePrint(string key, Vector3 at, float width, float yaw=0)
    {
        string path="res://assets/textures/act1/milash/"+key+".png";
        Texture2D texture;
        if(ResourceLoader.Exists(path)) texture=ResourceLoader.Load<Texture2D>(path);
        else
        {
            using var image=Image.LoadFromFile(ProjectSettings.GlobalizePath(path));
            image.GenerateMipmaps();
            texture=ImageTexture.CreateFromImage(image);
        }
        AddChild(new MeshInstance3D { Name=key,Position=at,RotationDegrees=new(0,yaw,0),
            Mesh=new QuadMesh { Size=Vector2.One*width },
            MaterialOverride=new StandardMaterial3D { AlbedoTexture=texture,Roughness=.8f,
                TextureFilter=BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic },
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private void VillageDetails(ShellBatch trim,Material green,Material cream,Material zinc)
    {
        VillageWalls();
        var red=TillFinish("b8352a",.48f);
        var amber=TillFinish("ef9a32",.5f);
        var pine=PainterlyMaterialLibrary.ForColor("24624e","wood_painted_trim");
        var iron=TillFinish("334540",.65f,.35f);
        var glaze=RuralPropMaterials.Surface("ceramic","64917b");
        foreach(float side in new[]{-1f,1f})
        {
            trim.Box(green,new(side*4.354f,.36f,0),new(.012f,.72f,8.98f));
            trim.Box(green,new(side*4.354f,.76f,-1.02f),new(.012f,.08f,6.94f));
            if(side>0) trim.Box(green,new(4.354f,.76f,3.47f),new(.012f,.08f,2.04f));
            // Interior tile dado and branded perimeter strip above existing racks.
            for(int col=0;col<35;col++)
            for(int row=0;row<4;row++)
            {
                float z=-4.36f+col*.256f;
                if(side<0 && z>2.31f && row==3) continue;
                trim.Box(glaze,new(side*4.185f,.24f+row*.239f,z),new(.012f,.235f,.252f));
            }
            trim.Box(cream,new(side*4.176f,2.76f,0),new(.024f,.21f,8.95f));
            trim.Box(green,new(side*4.161f,2.80f,0),new(.009f,.084f,8.95f));
            trim.Box(red,new(side*4.161f,2.727f,0),new(.009f,.034f,8.95f));
            trim.Box(amber,new(side*4.161f,2.687f,0),new(.009f,.022f,8.95f));
        }
        trim.Box(green,new(0,.40f,-4.66f),new(8.7f,.8f,.016f));
        trim.Box(green,new(3.50f,.40f,4.658f),new(1.7f,.8f,.014f));
        trim.Box(green,new(-3.50f,.36f,4.658f),new(1.7f,.72f,.014f));
        // A lit valance wrapping the canopy, plus matching vinyl on fixed glass.
        var white=ShellGlow("fff3db",.42f);
        trim.Box(white,new(0,2.552f,5.966f),new(5.89f,.235f,.034f));
        foreach(var (mat,y,h) in new[]{(green,.057f,.078f),(red,-.023f,.047f),(amber,-.075f,.029f)})
        {
            trim.Box(mat,new(0,2.552f+y,5.986f),new(5.89f,h,.009f));
            foreach(float side in new[]{-1f,1f})
            {
                trim.Box(mat,new(side*2.941f,2.552f+y,5.32f),new(.012f,h,1.33f));
                trim.Box(mat,new(side*1.8625f,1.88f+y*.65f,4.622f),new(1.437f,h*.65f,.004f));
            }
        }
        foreach(float side in new[]{-1f,1f})
            trim.Box(white,new(side*2.922f,2.552f,5.32f),new(.03f,.235f,1.33f));

        // The small return window is fixed. Keep the breakable front opening free.
        for(int i=-4;i<=4;i++)
            trim.Rod(iron,new(-4.383f,.77f,3.3f+i*.183f),new(-4.383f,2.38f,3.3f+i*.183f),.009f);
        foreach(float h in new[]{.86f,1.55f,2.30f})
            trim.Box(iron,new(-4.385f,h,3.30f),new(.024f,.028f,1.83f));
        for(int i=-2;i<2;i++)
        {
            var c=new Vector3(-4.398f,1.55f,3.30f+(i+.5f)*.366f);
            foreach(float side in new[]{-1f,1f})
            foreach(float dir in new[]{-1f,1f})
                trim.Rod(iron,c+Vector3.Up*side*.27f,c+Vector3.Back*dir*.183f,.008f);
        }
        // Leave the existing Tukay 14 address plate above the notices.
        trim.Box(pine,new(3.46f,1.01f,4.705f),new(.94f,.94f,.072f));
        trim.Box(zinc,new(3.46f,1.505f,4.77f),new(1.01f,.025f,.24f),pitch:.11f);
        VillagePrint("notices",new(3.46f,1.01f,4.744f),.88f);
        VillagePrint("idel_pier",new(-4.36f,1.66f,1.58f),1.34f,-90);
        VillagePrint("idel_pier",new(4.166f,1.85f,2.17f),1.20f,-90);
        var open=new Node3D {Name="OpenPlaque",Position=new(1.46f,1.56f,4.623f),RotationDegrees=new(0,0,-3)};
        AddChild(open);
        ShellPanel(open,"Enamel",Vector3.Zero,new(.51f,.20f,.009f),red,false);
        Caption(open,new(0,0,.007f),"АЧЫК",.36f,new Color("fff5d8"));
        foreach(float side in new[]{-1f,1f})
            trim.Rod(iron,open.Transform*new Vector3(side*.22f,.093f,0),new(1.46f,1.79f,4.622f),.002f);
        VillageCounterWall(trim,green,cream,red,iron,zinc);
    }

    private void VillageCounterWall(ShellBatch trim,Material green,Material cream,Material red,Material iron,Material zinc)
    {
        // Clock and the cashier's tea shelf on the inside of the address pier.
        var centre=new Vector3(3.43f,2.38f,4.445f);
        trim.Rod(green,centre,centre+Vector3.Back*.042f,.242f);
        trim.Rod(cream,centre,centre+Vector3.Forward*.005f,.217f);
        for(int i=0;i<12;i++)
        {
            float a=i*Mathf.Tau/12;
            trim.Box(iron,centre+new Vector3(-Mathf.Sin(a)*.184f,Mathf.Cos(a)*.184f,-.009f),
                new(.011f,i%3==0?.043f:.022f,.005f),a);
        }
        trim.Rod(iron,centre+Vector3.Forward*.018f,centre+new Vector3(-.085f,.059f,-.018f),.010f);
        trim.Rod(iron,centre+Vector3.Forward*.023f,centre+new Vector3(.142f,.074f,-.023f),.006f);
        trim.Bead(red,centre+Vector3.Forward*.027f,new(.018f,.018f,.006f));
        trim.Box(cream,new(3.78f,1.22f,4.36f),new(.71f,.032f,.255f));
        foreach(float x in new[]{3.53f,4.03f})
            trim.Rod(zinc,new(x,1.05f,4.484f),new(x,1.208f,4.26f),.013f);
        trim.Rod(cream,new(3.65f,1.236f,4.36f),new(3.65f,1.441f,4.36f),.087f);
        trim.Rod(green,new(3.65f,1.441f,4.36f),new(3.65f,1.46f,4.36f),.088f);
        trim.Rod(cream,new(3.71f,1.344f,4.36f),new(3.783f,1.435f,4.36f),.031f);
        trim.Rod(iron,new(3.65f,1.457f,4.36f),new(3.65f,1.485f,4.36f),.026f);
        trim.Rod(red,new(3.93f,1.236f,4.33f),new(3.93f,1.34f,4.33f),.048f);
        trim.Rod(cream,new(3.93f,1.34f,4.33f),new(3.93f,1.345f,4.33f),.049f);
        trim.Rod(zinc,new(3.93f,1.342f,4.33f),new(3.90f,1.419f,4.33f),.004f);
        foreach(float y in new[]{1.29f,1.40f})
        {
            float x=y<1.3f ? 3.986f:3.532f;
            float radius=y<1.3f?.032f:.068f;
            for(int i=0;i<12;i++)
            {
                Vector3 Point(int k) => new(x+radius*Mathf.Cos(k*Mathf.Tau/12),
                    y+radius*Mathf.Sin(k*Mathf.Tau/12),y<1.3f?4.33f:4.36f);
                trim.Rod(y<1.3f?red:iron,Point(i),Point(i+1),.008f);
            }
        }
        // Wall-mounted split system above the unglazed side of the shop.
        trim.Box(cream,new(4.54f,2.52f,2.96f),new(.35f,.59f,.93f));
        trim.Rod(iron,new(4.715f,2.52f,3.10f),new(4.73f,2.52f,3.10f),.236f);
        for(int i=-8;i<=8;i++)
            trim.Box(zinc,new(4.737f,2.52f+i*.026f,3.10f),new(.01f,.009f,2*Mathf.Sqrt(.056f-i*i*.026f*.026f)));
        foreach(float z in new[]{2.6f,3.32f})
        {
            trim.Box(iron,new(4.55f,2.2f,z),new(.41f,.05f,.046f));
            trim.Rod(iron,new(4.36f,1.93f,z),new(4.71f,2.18f,z),.018f);
        }
        trim.Rod(cream,new(4.43f,2.42f,2.51f),new(4.43f,2.42f,2.20f),.031f);
        trim.Rod(cream,new(4.43f,2.42f,2.20f),new(4.35f,2.42f,2.20f),.031f);
    }

    internal void VillagePlanter(float ground)
    {
        var bed=new StaticBody3D { Name="PaintedTyre", Position=new(2.28f,ground,5.38f),
            CollisionLayer=2,CollisionMask=0 };
        AddChild(bed);
        bed.AddChild(new CollisionShape3D { Position=Vector3.Up*.098f,
            Shape=new CylinderShape3D { Radius=.355f,Height=.20f } });
        var set=new ShellBatch();
        var chalk=TillFinish("e5debd",.84f);
        var turquoise=TillFinish("388676",.77f);
        var leaf=TillFinish("497239",.85f);
        var orange=TillFinish("f49e26",.73f);
        var rust=TillFinish("ba4424",.79f);
        set.Rod(turquoise,new(0,-.055f,0),new(0,.17f,0),.35f);
        for(int i=0;i<36;i++)
        {
            float a=i*Mathf.Tau/36;
            var centre=new Vector3(Mathf.Cos(a)*.292f,.16f,Mathf.Sin(a)*.292f);
            set.Bead(i/3%2==0?chalk:turquoise,centre,new(.071f,.059f,.071f));
        }
        set.Rod(Winter?chalk:TillFinish("443128",.93f),new(0,.168f,0),new(0,Winter?.235f:.201f,0),.246f);
        if(!Winter)
        for(int i=0;i<25;i++)
        {
            float a=i*2.4f;
            var root=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*(.042f*Mathf.Sqrt(i));
            var flower=root*1.35f+Vector3.Up*(.40f+.08f*Mathf.Cos(i*4.3f));
            set.Rod(leaf,root+Vector3.Up*.195f,flower,.004f);
            set.Bead(leaf,flower*.78f,new(.06f,.018f,.036f),a);
            set.Bead(i%3==0?rust:orange,flower,new(.043f,.033f,.042f));
            set.Bead(i%3==0?orange:rust,flower+Vector3.Up*.024f,new(.021f,.017f,.021f));
        }
        set.Mount(bed,"Marigolds");
    }

    internal void VillageBench(float ground)
    {
        // Beside the fixed west pane, outside both the ramp and the display window.
        var bench=new StaticBody3D { Name="VillageBench",Position=new(-1.96f,ground,5.08f),
            CollisionLayer=2,CollisionMask=0 };
        AddChild(bench);
        ShellContact(bench,"Seat",new(0,.224f,0),new(1.25f,.448f,.424f));
        ShellContact(bench,"Back",new(0,.65f,-.21f),new(1.25f,.404f,.065f));
        var set=new ShellBatch();
        var iron=TillFinish("364747",.6f,.37f);
        var paint=PainterlyMaterialLibrary.ForColor("42796c","wood_painted_trim");
        foreach(float x in new[]{-.48f,.48f})
        {
            foreach(float z in new[]{-.154f,.154f})
                set.Rod(iron,new(x,-.25f,z),new(x,.417f,z),.022f);
            set.Box(iron,new(x,.39f,0),new(.052f,.05f,.43f));
            set.Rod(iron,new(x,.374f,-.15f),new(x,.855f,-.26f),.019f);
        }
        for(int i=-1;i<=1;i++) set.Box(paint,new(0,.433f,i*.144f),new(1.26f,.038f,.133f));
        for(int i=0;i<2;i++) set.Box(paint,new(0,.625f+.157f*i,-.181f-i*.036f),new(1.26f,.135f,.035f),pitch:-.22f);
        if(Winter) set.Box(PainterlyMaterialLibrary.ForColor("e5eaec","snow_roof"),new(0,.465f,0),new(1.25f,.026f,.408f));
        set.Mount(bench,"Slats",true);
    }
}
