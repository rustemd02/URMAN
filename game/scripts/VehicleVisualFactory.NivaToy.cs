using Godot;

namespace Urman.Godot;

public static partial class VehicleVisualFactory
{
    // A palm-sized enamel model. Its origin is the tyre contact plane, so it
    // can sit on either the boot mat or the passenger side of the dash.
    internal static (Node3D Car, Node3D Lights) BuildNivaToy(Node3D parent)
    {
        var car = new Node3D { Name = "LittleNiva" };
        parent.AddChild(car);
        var toy = new Batch(car, "EnamelCar", interiorFinishes: true);
        var lights = new Batch(car, "TinyHeadlights", interiorFinishes: true);
        const string enamel = "e38e37", trim = "e0d9c4", dark = "202726";
        toy.RoundedBox(new(.054f, .022f, .112f), new(0, .024f, 0), .004f, enamel, "enamel");
        toy.RoundedBox(new(.048f, .018f, .061f), new(0, .042f, .014f), .003f, dark, "enamel");
        toy.Box(new(.046f, .020f, .003f), new(0, .042f, -.020f), dark, "enamel", new(33, 0, 0));
        toy.RoundedBox(new(.05f, .004f, .064f), new(0, .052f, .014f), .0015f, trim, "enamel");
        toy.Box(new(.048f, .009f, .002f), new(0, .026f, -.056f), dark, "rubber");
        foreach (var side in new[] { -1f, 1f })
        {
            toy.Box(new(.002f, .017f, .003f), new(side * .024f, .042f, .014f), enamel, "enamel");
            toy.Box(new(.003f, .018f, .006f), new(side * .023f, .042f, .042f), enamel, "enamel");
            toy.Box(new(.003f, .021f, .003f), new(side * .023f, .042f, -.020f), enamel, "enamel", new(33, 0, 0));
            toy.Box(new(.058f, .004f, .005f), new(0, .017f, side * .056f), trim, "chrome");
            toy.Box(new(.01f, .005f, .002f), new(side * .017f, .024f, .056f), "921e16", "enamel");
            var eye = new Vector3(side * .018f, .026f, -.057f);
            toy.Cylinder(.0037f, .0014f, eye, trim, "chrome", new(90, 0, 0));
            lights.Cylinder(.0035f, .001f, eye + Vector3.Forward * .001f, "ffeda7", "lamp", new(90, 0, 0));
            foreach (var axle in new[] { -.034f, .034f })
            {
                toy.Cylinder(.011f, .007f, new(side * .026f, .011f, axle), dark, "rubber", new(0, 0, 90));
                toy.Cylinder(.006f, .001f, new(side * .030f, .011f, axle), trim, "chrome", new(0, 0, 90));
            }
        }
        toy.Finish();
        lights.Finish();
        var lenses = car.GetNode<MeshInstance3D>("TinyHeadlights");
        // Keep the miniature's flash local instead of brightening all lamps.
        var glow = (StandardMaterial3D)lenses.Mesh.SurfaceGetMaterial(0).Duplicate();
        glow.EmissionEnergyMultiplier = 3.2f;
        lenses.MaterialOverride = glow;
        return (car, lenses);
    }

    internal static (Node3D Lamp, SpotLight3D Beam) BuildNivaWorkLamp(Node3D parent)
    {
        var lamp = new Node3D { Name = "MagneticWorkLamp" };
        parent.AddChild(lamp);
        var shell = new Batch(lamp, "WorkLampHousing", interiorFinishes: true);
        shell.RoundedBox(new(.126f, .076f, .037f), Vector3.Zero, .01f, "272725", "rubber");
        shell.RoundedBox(new(.11f, .057f, .01f), new(0, 0, -.018f), .003f, "ffdfaa", "lamp");
        shell.Box(new(.088f, .016f, .033f), new(0, -.041f, 0), "565a55", "metal");
        shell.Finish();
        var beam = new SpotLight3D
        {
            Name = "WorkLight", Position = new(0, 0, -.029f), LightColor = new("ffe1ad"),
            SpotRange = 4.5f, SpotAngle = 46, LightEnergy = 1.6f, ShadowEnabled = false
        };
        lamp.AddChild(beam);
        return (lamp, beam);
    }
}
