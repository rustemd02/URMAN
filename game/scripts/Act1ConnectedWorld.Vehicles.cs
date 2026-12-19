using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    public VehicleFleet? VehicleFleet { get; private set; }

    private IEnumerable<Action> BuildAct1VehicleJobs()
    {
        if (VehicleFleet is not null) yield break;
        var fleet = new VehicleFleet();
        try
        {
            fleet.Configure(this);
            // A detached world will not run the fleet's _Ready on AddChild.
            // Leave construction to that callback when the world enters later.
            if (IsInsideTree())
                foreach (var job in fleet.PrepareVehicleJobs()) yield return job;
            // Only a complete fleet may enter the physics space and scene groups.
            yield return () => ProfileWorldBuildStep("vehicle-fleet-mount", () =>
            {
                AddChild(fleet);
                VehicleFleet = fleet;
            });
        }
        finally
        {
            // Cancellation between jobs leaves the prepared controllers outside
            // the scene tree, beyond the pending world's QueueFree.
            foreach (var vehicle in fleet.Vehicles)
                if (GodotObject.IsInstanceValid(vehicle) && vehicle.GetParent() is null) vehicle.Free();
            if (GodotObject.IsInstanceValid(fleet) && fleet.GetParent() is null) fleet.Free();
        }
    }
}

