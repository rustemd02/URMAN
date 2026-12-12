using Godot;

namespace Urman.Godot;

public static partial class StyleBenchmarkInteriorFactory
{
    // One local frame for the top, power, screen, and printer. The meal,
    // family volume and loose photographs stay on the main table downstairs.
    internal static Vector3 OnPcDesk(float across, float above, float depth) =>
        PcDesk + PcBasis * new Vector3(across, PcDesktopHeight + above, depth);

    internal static void BuildWritingDesk(Node3D room)
    {
        var desk = new Node3D { Name = "WritingDesk", Transform = new(PcBasis, PcDesk) };
        room.AddChild(desk);
        const float slab = .044f;
        const float side = PcDesktopHeight - slab;
        var panels = new List<(Vector3 Size, Vector3 Centre)>
        {
            (new(1.68f,slab,.84f), new(0,PcDesktopHeight-slab*.5f,0)),
            (new(1.498f,.364f,.028f), new(0,.554f,-.332f)),
            (new(.444f,.035f,.686f), new(-.536f,.068f,.006f)),
            (new(.03f,side,.686f), new(-.299f,side*.5f,.006f))
        };
        foreach (var x in new[] { -.77f, .77f })
            panels.Add((new(.042f,side,.70f), new(x,side*.5f,0)));
        BatchedRoomDetail(desk,"WritingDeskVeneer",panels,.004f,"755039","wood_furniture_interior");
        var drawers = new List<(Vector3,Vector3)>();
        var pulls = new List<(Vector3,Vector3)>();
        for (int i = 0; i < 3; i++)
        {
            float y = .193f + i*.216f;
            drawers.Add((new(.428f,.208f,.028f),new(-.532f,y,.34f)));
            pulls.Add((new(.133f,.022f,.036f),new(-.532f,y+.044f,.37f)));
        }
        BatchedRoomDetail(desk,"DrawerFronts",drawers,.004f,"8b6445","wood_furniture_interior");
        BatchedRoomDetail(desk,"DrawerHandles",pulls,.006f,"a88250","metal");

        // Fully tucked away. The whole 1.11 m aisle remains free between the
        // bed and the desktop, even where the player stands to use the tower.
        RuralPropModels.Stool(desk,"DeskStool",new(.12f,0,.243f));
        var body = new StaticBody3D { Name = "WritingDeskContact", CollisionLayer = 1, CollisionMask = 0 };
        body.SetMeta("collisionOwner","house-interior-floor-furniture");
        desk.AddChild(body);
        body.AddChild(new CollisionShape3D { Name = "DesktopAndFrame", Position = new(0,PcDesktopHeight*.5f,0),
            Shape = new BoxShape3D { Size = new(1.68f,PcDesktopHeight,.84f) } });

        var rubber = PainterlyMaterialLibrary.ForColor("302f2e","rubber",sheltered:true);
        var ivory = PainterlyMaterialLibrary.ForColor("c5beaa","plastic_abs",sheltered:true);
        RuralPropGeometry.Block(desk,"PcSocketPlate",new(.141f,.092f,.025f),new(.56f,.44f,-.727f),ivory,.006f);
        RuralPropGeometry.Block(desk,"PowerPlug",new(.051f,.048f,.046f),new(.56f,.44f,-.693f),rubber,.008f);
        // Power cable curves down from the rear of the system unit, over
        // the back edge of the table and into the wall, clear of the drawers.
        Vector3[] wire = [new(.48f,.94f,-.233f),new(.48f,.888f,-.367f),new(.483f,.817f,-.445f),
            new(.496f,.63f,-.483f),new(.514f,.466f,-.493f),new(.54f,.385f,-.592f),new(.56f,.438f,-.674f)];
        for(int i=1;i<wire.Length;i++)
            RuralPropGeometry.Tube(desk,"PcCord"+i,wire[i-1],wire[i],.006f,rubber,7);
        var mouse = RuralPropGeometry.Part(desk,"Mouse",new SphereMesh { Radius=.048f, Height=.096f,
            RadialSegments=12, Rings=6 }, new(.39f,PcDesktopHeight+.019f,.23f), ivory);
        mouse.Scale = new(.92f,.40f,1.31f);
        RuralPropGeometry.Tube(desk,"MouseLead",new(.39f,.8f,.17f),new(.43f,.789f,.06f),.0025f,rubber,6);
    }
}
