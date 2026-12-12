using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void BuildPoliceRoof(Node3D room)
    {
        room.GetNode<MeshInstance3D>("Roof").Visible = false;
        room.GetNode<MeshInstance3D>("RoofSnow").Visible = false;
        // A low membrane roof drains towards the rear, behind a capped parapet.
        var slope = new Vector3(-.018f, 0, 0);
        var cap = RuralPropMaterials.Surface("zinc", "596367");
        var slab = RuralPropMaterials.Surface("concrete", "a5a49a");
        var deck = FacilitySolid(room, "DistrictDeck", new(11.82f, .16f, 11.82f),
            new(0, 3.29f, -1.5f), "616563", "roof_metal", slope);
        deck.MaterialOverride = RuralPropMaterials.Surface("rubber", "555956");
        if (VillageSeason.Winter)
            AddVisualBox(room, "DistrictRoofSnow", new(11.82f, .13f, 11.82f),
                new(0, 3.43f, -1.5f), "dce3de", "snow_roof").Rotation = slope;

        foreach (var side in new[] { -1f, 1f })
        {
            var z = -1.5f + side * 5.94f;
            RuralPropGeometry.Block(room, "DistrictParapet", new(12.05f, .64f, .17f),
                new(0, 3.32f, z), slab, .009f);
            RuralPropGeometry.Block(room, "DistrictReturn", new(.17f, .64f, 11.71f),
                new(side * 5.94f, 3.32f, -1.5f), slab, .009f);
            foreach (var y in new[] { 3.02f, 3.65f })
            {
                var finish = y > 3.5f ? cap : slab;
                RuralPropGeometry.Block(room, "DistrictCoping", new(12.24f, .086f, .30f),
                    new(0, y, z), finish, .009f);
                RuralPropGeometry.Block(room, "DistrictCopingSide", new(.30f, .086f, 11.58f),
                    new(side * 5.94f, y, -1.5f), finish, .009f);
            }
            var x = side * 5.33f;
            RuralPropGeometry.Block(room, "DistrictCollector", new(.30f, .28f, .26f),
                new(x, 3.16f, -7.63f), cap, .02f);
            RuralPropGeometry.Tube(room, "DistrictDrain", new(x, 3.04f, -7.66f),
                new(x, .12f, -7.66f), .062f, cap, 12);
            RuralPropGeometry.Tube(room, "DistrictOutlet", new(x, .12f, -7.66f),
                new(x, -.035f, -7.89f), .062f, cap, 12);
            foreach (var y in new[] { .4f, 1.6f, 2.8f })
                RuralPropGeometry.Block(room, "DrainClamp", new(.145f, .034f, .23f),
                    new(x, y, -7.62f), cap, .008f);
        }
    }
}
