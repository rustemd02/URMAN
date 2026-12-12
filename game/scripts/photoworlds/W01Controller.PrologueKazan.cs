using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    // The closed curtains let only the rhythm of city lamps into the cabin.
    private Node3D? _kazan;
    private const float CitySeconds = 23.5f;

    private void BuildKazan()
    {
        var city = _kazan = new Node3D { Name = "KazanNightService", Position = new(0,420,0) };
        AddChild(city);
        for (int i=0; i<10; i++)
        {
            // Light transmitted through the pleats. The coach physically passes each pool.
            city.AddChild(new OmniLight3D { Position = new(2.4f,2.52f,39-i*15.3f),
                LightColor = new Color(i%4==0 ? "bbd6e5" : "ffc071"),
                LightEnergy = .69f, OmniRange = 5.3f, OmniAttenuation = 1.15f,
                LightSpecular = .04f, ShadowEnabled = false });
        }
    }

    private void DropKazan()
    {
        if (GodotObject.IsInstanceValid(_kazan)) _kazan!.QueueFree();
        _kazan = null;
    }
}
