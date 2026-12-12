using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // Surveyed shoulders in the two existing lot plans. Keep the setback
    // beyond the road edge and a clear path between the gate and the road.
    // The second choice in a group is for a tree, fence or seasonal obstruction.
    private readonly record struct ParkingBay(string Lot, float X, float Z, float Yaw);

    private void BuildResidentParking()
    {
        var parking = new Node3D { Name = "ResidentParking" };
        GetNode<Node3D>("Act1CoreWorldGreybox").AddChild(parking);
        var obstacles = new List<Aabb>();
        // Build jobs can run before the first physics tick. Read installed
        // contact transforms directly instead of querying a stale space.
        foreach (var solid in FindDescendants<CollisionShape3D>(this))
        {
            if (solid.Disabled || solid.GetParent() is not PhysicsBody3D body
                || (body.CollisionLayer & 3) == 0) continue;
            var size = solid.Shape switch
            {
                BoxShape3D box => box.Size,
                CylinderShape3D c => new Vector3(c.Radius * 2, c.Height, c.Radius * 2),
                CapsuleShape3D c => new Vector3(c.Radius * 2, c.Height, c.Radius * 2),
                SphereShape3D sphere => Vector3.One * sphere.Radius * 2,
                _ => Vector3.Zero
            };
            if (size != Vector3.Zero)
                obstacles.Add(solid.GlobalTransform * new Aabb(size * -.5f, size));
            else if (solid.Shape is ConvexPolygonShape3D hull)
                obstacles.Add(solid.GlobalTransform * hull.GetDebugMesh().GetAabb());
        }

        void Park(bool niva, string paint, params ParkingBay[] choices)
        {
            foreach (var bay in choices)
            {
                var axes = new Basis(Vector3.Up, Mathf.DegToRad(bay.Yaw));
                var pose = CarOnGround(new(bay.X, 0, bay.Z), axes, niva, out var twist);
                if (twist > .055f || pose.Basis.Y.Y < .985f) continue;
                var clearance = pose * new Aabb(new(-1.09f, .17f, -2.35f), new(2.18f, 1.77f, 4.7f));
                if (obstacles.Any(bounds => bounds.Intersects(clearance))) continue;
                var car = VehicleVisualFactory.BuildResidentCar(niva, paint);
                car.Name = "Parked_" + bay.Lot;
                parking.AddChild(car);
                car.GlobalTransform = pose;
                var contacts = new StaticBody3D { Name = "ParkedBody", CollisionLayer = 2, CollisionMask = 0 };
                car.AddChild(contacts);
                if (niva)
                {
                    FarBankContact(contacts, new(0, .66f, -.06f), new(1.74f, .91f, 3.97f));
                    FarBankContact(contacts, new(0, 1.407f, .56f), new(1.5f, .59f, 2.15f));
                }
                else
                {
                    FarBankContact(contacts, new(0, .59f, 0), new(1.59f, .76f, 4.18f));
                    FarBankContact(contacts, new(0, 1.225f, .14f), new(1.4f, .55f, 1.98f));
                }
                obstacles.Add(clearance);
                break;
            }
        }

        Park(false, "823932", new("H016", 3.52f, 57, 0), new("H019", 25.36f, 57.79f, -32.8f));
        Park(true, "628695", new("H030", 26.49f, -58.41f, 81), new("M_E1", -36.85f, -64.76f, 267.6f));
        Park(false, "ccb27e", new("E_S1", 37.75f, 132.97f, 86), new("M_W1", -26.67f, 134.31f, -84.6f));
        Park(true, "944935", new("H050", 98.4f, -32.19f, 88.6f), new("H079", 109.25f, 10.63f, -3));
        Park(false, "405e66", new("H075", 82.21f, 37.57f, 85), new("H072", 95.33f, 33.91f, 87.1f));
        Park(false, "6c7860", new("M_W3", 91.51f, 100.86f, 87.5f), new("W_N1", 80.35f, 96.13f, -2));
        GD.Print("resident-parking: " + string.Join(", ", parking.GetChildren().Select(n => n.Name.ToString())));
    }

    // Fit a single chassis plane to both axle centres and the average cross
    // slope. Measure tyre contact heights rather than the centre of the roof.
    private static Transform3D CarOnGround(Vector3 centre, Basis axes, bool niva, out float twist)
    {
        var half = niva ? .78f : .65f;
        var front = niva ? -1.18f : -1.454f;
        var rear = niva ? 1.10f : 1.027f;
        float Ground(float x, float z)
        {
            var p = centre + axes.X * x + axes.Z * z;
            return AgentBAct1HeightField.CollisionGround(p.X, p.Z);
        }
        var fl = Ground(-half, front); var fr = Ground(half, front);
        var rl = Ground(-half, rear); var rr = Ground(half, rear);
        var slopeX = (fr + rr - fl - rl) / (4 * half);
        var slopeZ = (rl + rr - fl - fr) / (2 * (rear - front));
        twist = Mathf.Abs(fr + rl - fl - rr) * .25f;
        var up = (Vector3.Up - axes.X * slopeX - axes.Z * slopeZ).Normalized();
        var right = (axes.X + Vector3.Up * slopeX).Normalized();
        centre.Y = (fl + fr) * .5f - front * slopeZ + (niva ? 0f : .005f);
        return new Transform3D(new Basis(right, up, right.Cross(up)), centre);
    }
}
