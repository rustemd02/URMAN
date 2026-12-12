using Godot;
using System.Collections.Generic;

namespace Urman.Godot;

public partial class W01Controller
{
    // A passing slice of a Kazan residential avenue, seen through the right panes.
    private Node3D? _kazan;
    private const float CitySeconds = 23.5f;

    private void BuildKazan()
    {
        var city = _kazan = new Node3D { Name = "KazanResidentialAvenue", Position = new(0, 420, 0) };
        AddChild(city);
        var random = new RandomNumberGenerator { Seed = 77123 };
        var batches = new Dictionary<string, List<Transform3D>>();
        void Box(string tint, Vector3 at, Vector3 size)
        {
            if (!batches.TryGetValue(tint, out var boxes)) batches[tint] = boxes = new();
            boxes.Add(new Transform3D(Basis.FromScale(size), at));
        }
        StandardMaterial3D Finish(string tint) => new()
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(tint), EmissionEnabled = true, Emission = new Color(tint),
            EmissionEnergyMultiplier = .48f
        };

        Box("202b34",new(0,-.13f,-42),new(14,.22f,370));
        Box("687782",new(10,-.04f,-42),new(6,.28f,370));
        Box("9ba9ad",new(6.6f,.2f,-42),new(.55f,.42f,370));
        // Distant housing blocks anchor the first view in a real city district.
        for (var row = 0; row < 3; row++)
        for (var i = 0; i < 17; i++)
        {
            var z = 84f - i * 18f + random.RandfRange(-3f, 3f);
            var x = 26f + row * 28f + random.RandfRange(-2f, 3f);
            var floors = random.RandiRange(5, 11);
            var height = floors * 2.5f;
            var width = random.RandfRange(15f, 22f);
            var depth = random.RandfRange(12f, 19f);
            Box(row == 0 ? "303c49" : "242f3c", new(x, height * .5f - 5f, z), new(width, height, depth));
            Box("3b4751", new(x, height - 4.86f, z), new(width + .25f, .22f, depth + .25f));
            for (var floor = 0; floor < floors; floor++)
            for (var window = 0; window < 8; window++)
            {
                var lit = random.Randf() < .16f;
                var color = lit ? (random.Randf() < .5f ? "b28c65" : "907457") : "192532";
                var wz = z - depth * .44f + window * depth * .125f;
                var wy = floor * 2.5f - 4.15f;
                var front = x - width * .5f;
                Box(color, new(front - .035f, wy, wz), new(.055f, 1.15f, .9f));
                Box("35404a", new(front - .07f, wy - .64f, wz), new(.07f, .06f, 1.02f));
            }
            for (var bay = 1; bay < 7; bay += 3)
            {
                var wz = z - depth * .40f + bay * depth * .125f;
                Box("424c54", new(x-width*.5f-.40f, 1.15f, wz), new(.7f,.1f,1.7f));
                Box("56616a", new(x-width*.5f-.72f, 1.55f, wz), new(.08f,.62f,1.7f));
            }
        }

        // The bus passes inside the pool of each lamp, bringing light into the cabin.
        for (var i = 0; i < 15; i++)
        {
            var z = 84f - i * 15f;
            Box("293741",new(6.4f,3.2f,z),new(.13f,6.4f,.13f));
            Box("293741",new(5.3f,6.38f,z),new(2.2f,.07f,.08f));
            Box("ffd8a1",new(4.35f,6.24f,z),new(.53f,.21f,.54f));
            city.AddChild(new OmniLight3D { Position = new(4.35f, 5.85f, z), LightColor = new Color("ffd093"),
                LightEnergy = 3.3f, OmniRange = 10f, ShadowEnabled = false });
        }

        foreach (var (tint, transforms) in batches)
        {
            var mesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = new BoxMesh { Size = Vector3.One }, InstanceCount = transforms.Count };
            for (var i = 0; i < transforms.Count; i++) mesh.SetInstanceTransform(i, transforms[i]);
            city.AddChild(new MultiMeshInstance3D { Name = "ApartmentWindows", Multimesh = mesh,
                MaterialOverride = Finish(tint), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    private void DropKazan()
    {
        if (GodotObject.IsInstanceValid(_kazan)) _kazan!.QueueFree();
        _kazan = null;
    }
}
