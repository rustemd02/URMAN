using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private float _bathFlicker;
    private StandardMaterial3D? _munchaGlow;
    private MeshInstance3D? _munchaPrint, _munchaMirror, _munchaWhisk, _munchaRinse;
    private AudioStreamPlayer3D? _munchaRadio;
    private OmniLight3D? _munchaWetLight, _munchaDryLight;
    private StandardMaterial3D? _munchaWetBulb, _munchaDryBulb;
    private float _mirrorTime, _printTime, _powerDip, _radioTime;
    private readonly Dictionary<string, Texture2D> _munchaDecals = new();

    private Texture2D MunchaTexture(string name, bool timber=false)
    {
        if (_munchaDecals.TryGetValue(name, out var cached)) return cached;
        var path = "res://assets/textures/"+(timber?"painterly/":"act1/muncha/")+name+".png";
        Texture2D texture;
        if (ResourceLoader.Exists(path)) texture = ResourceLoader.Load<Texture2D>(path);
        else
        {
            using var png = Image.LoadFromFile(path);
            png.GenerateMipmaps();
            texture = ImageTexture.CreateFromImage(png);
        }
        return _munchaDecals[name] = texture;
    }

    private MeshInstance3D MunchaDecal(Node3D owner, string name, string file, Vector3 at, Vector2 size, Vector3 angles)
    {
        var cutout = file == "venik";
        var sheet = new MeshInstance3D {
            Name = name, Position = at, RotationDegrees = angles, Mesh = new QuadMesh { Size = size },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = cutout ? 20 : 8,
            MaterialOverride = new StandardMaterial3D {
                AlbedoTexture = MunchaTexture(file), CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                Transparency = cutout ? BaseMaterial3D.TransparencyEnum.AlphaScissor : BaseMaterial3D.TransparencyEnum.Alpha,
                AlphaScissorThreshold = .46f, Roughness = .86f, RenderPriority = cutout ? 0 : 4,
                ShadingMode = cutout ? BaseMaterial3D.ShadingModeEnum.PerPixel : BaseMaterial3D.ShadingModeEnum.Unshaded
            }
        };
        owner.AddChild(sheet);
        return sheet;
    }

    private void DressMunchaDoors(Node3D outer, Node3D inner)
    {
        // Stops sit just inside the outward-swinging leaf. Seal the
        // daylight gap on both sides without narrowing the walking line.
        var bath=outer.GetParent<Node3D>();
        foreach (var z in new[]{.994f,2.173f})
            AddVisualBox(bath,"DoorRebate",new(.079f,2.119f,.13f),new(1.938f,1.0595f,z),"624939","wood");
        foreach (var door in new[] { outer, inner })
        {
            var entry = door == outer;
            var leaf = door.GetNode<MeshInstance3D>(entry ? "BathEntranceLeaf" : "BathWetRoomDoorLeaf");
            leaf.MaterialOverride = BathTimber(entry?"457569":"ab875e",.47f,2);
            using var straps = new RoofWork();
            foreach (float y in new[] { .25f,entry?1.85f:1.75f })
            {
                straps.Run(new(-.043f,y,.03f),new(-.043f,y,.52f),Vector3.Right*.007f,Vector3.Up*.034f,
                    (-1,-.72f),(0,-1),(1,-1),(1,1),(0,1),(-1,.72f));
                foreach(float z in new[]{.12f,.25f,.46f})
                    straps.Beam(new(-.061f,y,z),new(-.049f,y,z),Vector3.Up*.012f,Vector3.Back*.012f);
            }
            straps.Install(door,"ForgedHinges","322b24","metal");
            if(entry) continue;
            var ring = new MeshInstance3D { Name="PullRing", Mesh=new TorusMesh {
                InnerRadius=.065f,OuterRadius=.081f,Rings=24,RingSegments=8 },
                Position=new(-.104f,.875f,.94f), RotationDegrees=new(0,0,90),
                MaterialOverride=HallPaint("664637",.74f) };
            inner.AddChild(ring);
        }
    }

    private void BuildMunchaIronwork(Node3D bath)
    {
        var stove = bath.GetNode<MeshInstance3D>("BathStoveFirebox");
        stove.MaterialOverride=PainterlyMaterialLibrary.ForColor("332b26","metal",sheltered:true);
        using var iron = new RoofWork();
        foreach (float y in new[]{.24f,.795f,.954f})
        {
            float half=y>.9f?.417f:.37f;
            iron.Beam(new(-1.33f-half,y,-.741f),new(-1.33f+half,y,-.741f),Vector3.Up*.018f,Vector3.Back*.027f);
            foreach(float sign in new[]{-1f,1f})
                iron.Beam(new(-1.33f+sign*half,y,-.74f),new(-1.33f+sign*half,y,-1.43f),Vector3.Right*.016f,Vector3.Up*.018f);
        }
        foreach(float y in new[]{1.43f,2.50f,3.54f,3.84f})
            iron.Turn(new(-1.58f,y,-1.31f),20,(-.03f,.094f),(-.02f,.114f),(.02f,.114f),(.03f,.094f));
        iron.Turn(new(-1.58f,2.53f,-1.31f),20,(-.025f,.105f),(-.012f,.22f),(.019f,.23f));
        iron.Install(bath,"KamenkaIronBands","423830","metal");
        AddVisualBox(bath,"BathFireboxDoorFrame", new(.52f,.36f,.044f),new(-1.33f,.57f,-.741f),"1e1b19","metal");
        AddVisualBox(bath,"BathStoveIronDoor",new(.46f,.306f,.024f),new(-1.33f,.57f,-.714f),"4a3930","metal");
        using var rivets=new RoofWork();
        foreach(float y in new[]{.44f,.70f})
        {
            rivets.Beam(new(-1.55f,y,-.697f),new(-1.11f,y,-.697f),Vector3.Up*.009f,Vector3.Back*.009f);
            foreach(float x in new[]{-1.534f,-1.123f})
                rivets.Turn(new(x,y,-.687f),10,(-.014f,.012f),(.014f,.012f));
        }
        for(int i=0;i<6;i++) rivets.Beam(new(-1.505f+i*.07f,.503f,-.687f),new(-1.505f+i*.07f,.646f,-.687f),
            Vector3.Back*.012f,Vector3.Right*.009f);
        rivets.Install(bath,"FireboxCastings","261e19","metal");
        _munchaGlow=new StandardMaterial3D { AlbedoColor=new("9a3914"),EmissionEnabled=true,Emission=new("ff7d29"),Roughness=.86f };
        _bathEmbers=AddVisualBox(bath,"BathFireboxEmbers",new(.335f,.124f,.009f),new(-1.33f,.575f,-.698f),"e57831","metal");
        _bathEmbers.MaterialOverride=_munchaGlow;
        // Irregular, closely bedded stones, in two courses with a clear flue.
        var rng=new RandomNumberGenerator { Seed=1889 };
        using var stone=new RoofWork();
        for(int row=0;row<5;row++)
        for(int j=0;j<(row<3?4:3);j++)
        {
            float x=-1.33f+(j-(row<3?1.5f:1f))*.193f;
            float z=-1.09f+(row<3?row-1:row-3.5f)*.211f;
            var p=new Vector3(x, row<3?1.012f:1.122f,z);
            if(p.DistanceSquaredTo(new(-1.58f,p.Y,-1.31f))<.035f) continue;
            var seed=rng.RandfRange(0,5);
            Vector3 Rim(int i,int h)
            {
                float a=i*Mathf.Tau/11+seed;
                float r=(h is 0 or 4?.018f:h is 1 or 3?.084f:.11f)*(1+.09f*Mathf.Sin(3*a+seed));
                return p+new Vector3(Mathf.Cos(a)*r+.009f*h,(h-2)*.037f+.008f*Mathf.Sin(a+seed),Mathf.Sin(a)*r);
            }
            for(int i=0;i<11;i++)
            {
                for(int h=0;h<4;h++) stone.Face(Rim(i,h),Rim(i+1,h),Rim(i+1,h+1),Rim(i,h+1),Rim(i,h)-p);
                stone.Face(Rim(i,4),Rim(i+1,4),p+Vector3.Up*.074f,p+Vector3.Up*.074f,Vector3.Up);
            }
        }
        stone.Install(bath,"WaterWornStones","4c4540","stone").MaterialOverride=HallPaint("464242");
    }

    private void BuildMunchaDew(Node3D frame)
    {
        var rng=new RandomNumberGenerator {Seed=782};
        using var beads=new RoofWork();
        for(int i=0;i<132;i++)
        {
            var p=new Vector3(rng.RandfRange(.417f,.883f),rng.RandfRange(1.569f,1.89f),-2.472f);
            float r=rng.RandfRange(.0014f,.0047f);
            beads.Turn(p,5,(-r,0),(0,r),(r*(i%9==0?9:1.6f),.0004f));
        }
        beads.Install(frame,"RainOnGlass","bacbd1","glass").MaterialOverride=new StandardMaterial3D {
            AlbedoColor=new(.62f,.76f,.82f,.66f),Transparency=BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness=.08f, MetallicSpecular=.88f,RenderPriority=3 };
    }

    private void BuildBathAtmosphere()
    {
        var bath=_bathhouse!;
        foreach(var z in new[]{.44f,.74f})
        {
            float h=z<.5f?.55f:.47f;
            MunchaDecal(bath,"PorchWhisk","venik",new(2.19f,1.89f-h/2,z),new(h*.66f,h),new(0,90,z<.5f?-6:4));
        }
        _munchaWhisk=MunchaDecal(bath,"WetBirch","venik",new(1.17f,.466f,-.94f),new(.31f,.50f),new(-90,7,0));
        for(int i=1;i<=3;i++)
        {
            var layer=MunchaDecal(bath,"BirchLeaves","venik",new(1.17f,.466f+.01f*i,-.94f),new(.31f-.028f*i,.50f-.019f*i),
                new(-90+2.1f*i,7+(i%2==0?6:-4),0));
            layer.MaterialOverride=_munchaWhisk.MaterialOverride;
        }
        _munchaPrint=MunchaDecal(bath,"InsideGlass","trace",new(.77f,1.732f,-2.467f),new(.133f,.172f),new(0,0,-12));
        _munchaMirror=MunchaDecal(bath,"ReflectedCoat","iyase",new(-.52f,1.48f,.512f),new(.43f,.645f),Vector3.Zero);
        _munchaMirror.Visible=_munchaPrint.Visible=false;
        _munchaRinse=AddVisualBox(bath,"WetBenchSheen",new(.294f,.001f,.63f),new(1.17f,.462f,-1.66f),"816041","glass");
        _munchaRinse.MaterialOverride=new StandardMaterial3D { AlbedoColor=new(.16f,.105f,.068f,.32f),
            Transparency=BaseMaterial3D.TransparencyEnum.Alpha,Roughness=.095f,MetallicSpecular=.87f };
        _munchaRinse.Visible=false;
        _munchaWetLight=bath.GetNode<OmniLight3D>("BathShieldedWetLamp");
        _munchaDryLight=bath.GetNode<OmniLight3D>("BathChangingLamp");
        _munchaWetBulb=bath.GetNode<MeshInstance3D>("BathWetLampGlobe").MaterialOverride as StandardMaterial3D;
        _munchaDryBulb=bath.GetNode<MeshInstance3D>("BathChangingLampBulb").MaterialOverride as StandardMaterial3D;
        _bathSpirit=new BathSpirit { Name="MunchaIyase", Position=new(-1.34f,.008f,-2.04f),RotationDegrees=new(0,37,0) };
        bath.AddChild(_bathSpirit);
        _bathSpirit.Initialize(this);
        _bathSpirit.Sign += OnBanyaSign;
        foreach(var mesh in FindDescendants<MeshInstance3D>(bath))
            if(mesh.Position.Y<2.55f && mesh.MaterialOverride is ShaderMaterial paint && paint.HasMeta("surface"))
                mesh.MaterialOverride=PainterlyMaterialLibrary.Sheltered(paint);
    }

    private void OnBanyaSign(string sign)
    {
        if(sign=="mirror") _mirrorTime=1.65f;
        else if(sign=="glass") _printTime=6;
        else if(sign=="bulb") _powerDip=.61f;
    }

    private static void RevealBathImage(MeshInstance3D? image,float time,float duration,float strength)
    {
        if(image is null) return;
        image.Visible=time>0;
        if(image.Visible) image.Transparency=1-strength*Mathf.SmoothStep(0,.35f,Math.Min(time,duration-time));
    }

    private void TickBathAtmosphere(bool burning, double delta)
    {
        var dt=(float)delta;
        _bathFlicker+=dt;
        if (_fillTime > 0 && _tapStream != null)
        {
            _fillTime=Mathf.Max(0,_fillTime-dt);
            _tapStream.Visible=_fillTime>0;
            float radius=Mathf.Min(_fillTime*5,1) * (1+.075f*Mathf.Sin(29*_bathFlicker));
            _tapStream.Scale=new(radius,1,radius);
        }
        _powerDip=Mathf.Max(0,_powerDip-dt);
        _mirrorTime=Mathf.Max(0,_mirrorTime-dt);
        _printTime=Mathf.Max(0,_printTime-dt);
        RevealBathImage(_munchaMirror,_mirrorTime,1.65f,.73f);
        RevealBathImage(_munchaPrint,_printTime,6,.45f);
        if(_munchaGlow is not null) _munchaGlow.EmissionEnergyMultiplier=burning?1.86f+.49f*Mathf.Sin(_bathFlicker*12):.39f;
        if(_radioTime>0 && (_radioTime-=dt)<=0) _munchaRadio?.Stop();
        if(_munchaRadio is {Playing:true} radio) radio.StreamPaused=delta<=0 || !FacilityExteriorActive;
        bool on=FacilityExteriorActive && _powerDip<=0;
        if(_munchaWetLight!=null) _munchaWetLight.Visible=on && !_wetOff;
        if(_munchaDryLight!=null) _munchaDryLight.Visible=on && !_dryOff;
        if(_munchaWetBulb!=null) _munchaWetBulb.EmissionEnabled=on&&!_wetOff;
        if(_munchaDryBulb!=null) _munchaDryBulb.EmissionEnabled=on&&!_dryOff;
    }
}
