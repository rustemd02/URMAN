using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private MeshInstance3D? _tapStream;
    private float _fillTime;

    private void BuildBathReservoir(Node3D bath, Node3D bucket)
    {
        // A repurposed enamel boiler on a cross-braced stool. The spout
        // clears the bail; the stream lands inside the near half of the pail.
        var centre = new Vector3(.04f, .665f, 2.07f);
        var y = Vector3.Up;
        var x = Vector3.Right;
        var z = Vector3.Back;
        var stand = FacilitySolid(bath,"BathTankStand",new(.56f,.038f,.554f),
            centre-y*.019f,"755537","wood_furniture");
        using var joinery = new RoofWork();
        foreach (float side in new[]{-1f,1f})
        {
            var c = stand.Position + z*(side*.208f);
            joinery.Beam(c-x*.24f-y*.08f,c+x*.24f-y*.08f,y*.052f,z*.022f);
            foreach (float end in new[]{-1f,1f})
            {
                var leg=c+x*(end*.205f);
                joinery.Beam(leg-y*.646f,leg-y*.019f,x*.034f,z*.034f);
            }
            joinery.Beam(c-x*.206f-y*.51f,c+x*.206f-y*.116f,y*.04f,z*.018f);
        }
        joinery.Install(bath,"TankJoinery","694833","wood_furniture");
        var reservoir=FacilitySolid(bath,"BathCoveredWaterTank",new(.524f,.575f,.524f),
            centre+y*.2875f,"b8c2b4","metal");
        var skin = new StandardMaterial3D { AlbedoColor=new("afc2b7"),Metallic=.14f,Roughness=.28f };
        using var enamel=new RoofWork();
        enamel.Turn(Vector3.Down*.2875f,48,(0,0),(0,.22f),(.004f,.244f),(.014f,.253f),
            (.031f,.261f),(.498f,.261f),(.516f,.255f),(.541f,.226f),(.553f,.224f),(.571f,.23f),(.571f,0));
        var body=enamel.Install(bath,"TankBody","afc2b7","metal");
        reservoir.Mesh=body.Mesh;
        reservoir.MaterialOverride=skin;
        body.Free();
        using var rims = new RoofWork();
        rims.Turn(centre,48,(.56f,.222f),(.567f,.238f),(.576f,.238f),(.587f,.219f),(.608f,.08f),(.608f,0));
        rims.Turn(centre,48,(0,.24f),(.003f,.251f),(.012f,.254f),(.018f,.252f));
        rims.Turn(centre,18,(.607f,.042f),(.62f,.022f),(.637f,.032f),(.647f,.024f),(.651f,0));
        rims.Turn(bucket.Position,32,(.197f,.223f),(.204f,.236f),(.214f,.236f),(.216f,.224f),(.206f,.22f));
        rims.Install(bath,"BathTankLid","354442","metal").MaterialOverride=
            new StandardMaterial3D { AlbedoColor=new("364447"),Metallic=.43f,Roughness=.34f };
        var outlet = new Vector3(-.727f,.764f,1.951f);
        var valve = new Vector3(-.4f,.801f,1.995f);
        FacilityRod(bath,"BathTankTap",new(-.188f,.801f,2.025f),valve,.022f,"8e633c");
        FacilityRod(bath,"CopperPipe",valve,outlet+y*.037f,.014f,"9e7447");
        FacilityRod(bath,"Spout",outlet+y*.05f,outlet-y*.055f,.017f,"805935");
        using var brass=new RoofWork();
        brass.Turn(valve,8,(-.033f,.02f),(-.019f,.037f),(.03f,.037f),(.04f,.016f),(.079f,.012f));
        brass.Turn(outlet,20,(-.057f,.014f),(-.054f,.023f),(-.033f,.022f),(-.03f,.017f));
        brass.Install(bath,"TapFittings","947042","metal").MaterialOverride=
            new StandardMaterial3D { AlbedoColor=new("aa7e4c"),Metallic=.74f,Roughness=.36f };
        FacilityRod(bath,"TapHandle",valve+y*.077f-z*.056f,valve+y*.077f+z*.056f,.015f,"803727");
        _tapStream=DiscoveryCylinder(bath,"ReservoirStream",.008f,.005f,.306f,outlet-y*.208f,"8aaeaf");
        _tapStream.MaterialOverride=new StandardMaterial3D { AlbedoColor=new(.63f,.78f,.8f,.59f),
            Transparency=BaseMaterial3D.TransparencyEnum.Alpha,Roughness=.08f,MetallicSpecular=.97f };
        _tapStream.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        _tapStream.Visible=false;
    }
}
