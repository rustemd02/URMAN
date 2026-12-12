using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private Node3D? _policePost;

    private IEnumerable<Action> BuildPolicePostJobs()
    {
        _policePost = FindChild("FarBankPublic_police", true, false) as Node3D
            ?? throw new InvalidOperationException("The authored far-police building is missing.");
        var room = _policePost;
        foreach (var child in room.GetChildren().OfType<Node3D>())
            if (child.Name == "Walls" || child.Name == "Door" || child.Name == "PoliceStripe"
                || child.Name.ToString().StartsWith("Window", StringComparison.Ordinal)) child.Visible = false;
        room.GetNode<StaticBody3D>("FarBankPublicBody").GetChildren().OfType<CollisionShape3D>().First().Disabled = true;
        // The street plot supplies the existing steps. Extend only the rear,
        // keeping all local interaction anchors relative to the original entrance.
        room.SetMeta("clearSizeMetres", new Vector2(11.6f, 11.6f));
        var plinth = room.GetNode<MeshInstance3D>("Plinth");
        var foundation = room.GetNode<StaticBody3D>("FarBankPublicBody")
            .GetChildren().OfType<CollisionShape3D>().ElementAt(1);
        var low = new[] { -6f, 0f, 6f }.Select(x => room.ToGlobal(new(x, 0, -7.5f)))
            .Min(point => (float)AgentBAct1HeightField.CollisionGround(point.X, point.Z));
        var height = Mathf.Max(plinth.GetAabb().Size.Y, room.GlobalPosition.Y - low + .25f);
        var size = new Vector3(12.3f, height, 12.3f);
        plinth.Mesh = new BoxMesh { Size = size };
        foundation.Shape = new BoxShape3D { Size = size };
        plinth.Position = foundation.Position = new(0, -height / 2, -1.5f);
        room.AddChild(new Node3D { Name = "DistrictFootprint", Position = new(0, 0, -1.5f) });
        room.SetMeta("corridorClearWidthMetres", 1.8f);
        FacilitySolid(room, "PoliceFloor", new(11.8f, .06f, 11.8f), new(0, -.03f, -1.5f), "a5a393", "floor_institution");
        FacilitySolid(room, "PoliceCeiling", new(12, .1f, 12), new(0, 3.05f, -1.5f), "d9d7c6", "plaster");
        foreach (var x in new[] { -5.9f, 5.9f })
            FacilitySolid(room, "PoliceSideWall" + x, new(.2f, 3, 12), new(x, 1.5f, -1.5f), "c5c9be", "plaster");
        // A real office window faces the rear yard, clear of the file cabinets.
        foreach (var (left, right) in new[] { (-5.9f, -4.25f), (-2.95f, 5.9f) })
            FacilitySolid(room, "PoliceRearPier" + left, new(right-left, 3, .2f),
                new((left+right)/2, 1.5f, -7.4f), "c5c9be", "plaster");
        FacilitySolid(room, "PoliceRearSill", new(1.3f, 1.1f, .2f), new(-3.6f, .55f, -7.4f), "c5c9be", "plaster");
        FacilitySolid(room, "PoliceRearLintel", new(1.3f, .6f, .2f), new(-3.6f, 2.7f, -7.4f), "c5c9be", "plaster");
        FacilityWindow(room, "DistrictOfficeWindow", new(-3.6f, 1.75f, -7.4f), new(1.24f, 1.24f));
        FacilityRadiator(room, "DistrictOfficeRadiator", new(-3.6f, .58f, -7.20f), 180);
        // Front is a real doorway plus two glazed openings, never a solid facade box.
        foreach (var span in new[] { (-5.9f, -4.25f), (-2.95f, -.65f), (.65f, 2.95f), (4.25f, 5.9f) })
            FacilitySolid(room, "PoliceFrontPier" + span.Item1, new(span.Item2-span.Item1, 3, .2f),
                new((span.Item1+span.Item2)*.5f, 1.5f, 4.4f), "c5c9be", "plaster");
        FacilitySolid(room, "PoliceDoorLintel", new(1.3f, .75f, .2f), new(0, 2.625f, 4.4f), "c5c9be", "plaster");
        foreach (var x in new[] { -3.6f, 3.6f })
        {
            FacilitySolid(room, "PoliceWindowBelow" + x, new(1.3f, 1.1f, .2f), new(x, .55f, 4.4f), "b5beb3", "plaster");
            FacilitySolid(room, "PoliceWindowAbove" + x, new(1.3f, .6f, .2f), new(x, 2.7f, 4.4f), "c5c9be", "plaster");
            FacilityWindow(room, "PoliceFrontWindow" + x, new(x, 1.75f, 4.4f), new(1.24f, 1.24f));
            FacilityRadiator(room, "PoliceRadiator" + x, new(x, .58f, 4.20f), 0);
        }
        FacilityManualDoor(room, "PoliceEntrance", "police.entrance", new(-.59f, 0, 4.42f), 1.15f, 2.20f, 90, 80);
        SquareWeatherShelter(room, new(0, 1.5f, -1.5f), new(5.8f, 1.5f, 5.8f));
        yield return () => BuildPoliceRoof(room);
        foreach (var job in BuildPoliceInteriorJobs(room)) yield return job;
        yield return () => BuildPoliceSurroundings(room);
        yield return () => ApplyPoliceSurfaceMaterials(room);
        yield return () => BuildPoliceSignage(room);
        foreach(var light in room.FindChildren("*",nameof(OmniLight3D),true,false).OfType<OmniLight3D>())
            light.ShadowEnabled=light.Name=="PoliceLobbyLight";
        EnsureFacilityTick();
    }

    private void ExcludePolicePostTerrain() =>
        GetNode<AgentBAct1ExteriorLayer>("Act1CoreWorldGreybox/AgentBExteriorWorld")
            .ExcludeOccupiedRoomTerrain(_policePost!.GetNode<Node3D>("DistrictFootprint"), new(5.79f, 5.79f), fitBabaiYard: false);

    private bool InPolicePost(Vector3 point)
    {
        if (_policePost is null) return false;
        var p = _policePost.ToLocal(point);
        return Math.Abs(p.X) < 5.8f && Math.Abs(p.Z + 1.5f) < 5.8f && p.Y > -.2f && p.Y < 3;
    }

    private void BuildPoliceSurroundings(Node3D room)
    {
        FacilityLamp(room, "PolicePorchLight", new(0, 2.40f, 5.4f), "efd9b6", .6f, 4);
        AddVisualBox(room, "PoliceMailbox", new(.38f, .45f, .14f), new(-1.4f, 1.3f, 4.55f), "4f6568", "metal");
        AddVisualBox(room, "PoliceMailboxSlot", new(.27f, .018f, .025f), new(-1.4f, 1.43f, 4.635f), "242c2d", "metal");
        // Side parking keeps the street and the entire staircase clear.
        var car = VehicleVisualFactory.BuildDistrictZhiguli();
        room.AddChild(car);
        var centre = room.ToGlobal(new(7.8f, 0, 1.6f));
        car.GlobalTransform = CarOnGround(centre, room.GlobalBasis.Orthonormalized(), false, out _);
        var body = new StaticBody3D { Name = "DistrictZhiguliContact", CollisionLayer = 2, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(1.66f, .79f, 4.16f) }, Position = new(0, .70f, 0) });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(1.4f, .45f, 1.85f) }, Position = new(0, 1.25f, .03f) });
        car.AddChild(body); _facilityBodies.Add(body);
        var inspect = FacilityTarget("DistrictZhiguliInspect", "presentation.police-car", "Осмотреть старые Жигули", car, new(0, .92f, .07f), new(1.79f, 1.48f, 3.96f));
        inspect.PresentationRepeatAvailable = () => FacilityExteriorActive;
        inspect.PresentationRepeat = () => PoliceRemark("carRemark");
        var parking = new Node3D { Name = "PoliceParking" }; room.AddChild(parking);
        parking.GlobalTransform = car.GlobalTransform;
        // A thin finish just above the sampled wheel plane. Do not retain
        // a second solid under the tyres or a summer rectangle of snow.
        parking.AddChild(new MeshInstance3D
        {
            Name = "ParkingHardstanding",
            Mesh = new PlaneMesh { Size = new Vector2(2.6f, 5.2f) },
            Position = new Vector3(0, .008f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = VillageSeason.Winter
                ? PainterlyMaterialLibrary.ForFrozenWheelSnow("afb6b1")
                : PainterlyMaterialLibrary.ForColor("79746b", "stone_foundation")
        });
    }

    private void PoliceRemark(string key)
    {
        if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
            player.ShowRemark("Осмотр", PolicePostPresentation.ContentText(key));
    }
}
