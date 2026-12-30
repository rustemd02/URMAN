using Godot;

namespace Urman.Godot;

public static partial class VehicleVisualFactory
{
    internal sealed class NivaBuildSession : IDisposable
    {
        private readonly VehicleDefinition _definition;
        private readonly List<Node3D> _wheels = new();
        private readonly List<Node3D> _frontWheels = new();
        private readonly List<Node3D> _rearWheels = new();
        private Node3D? _root;
        private GDScript? _finishScript;
        private Node3D? _finish;
        private string[] _finishSteps = Array.Empty<string>();
        private Node3D? _steering;
        private Node3D? _parkingBrakeLever;
        private Node3D? _throttlePedal;
        private Node3D? _brakePedal;
        private Node3D? _speed;
        private Node3D? _revs;
        private Label3D? _radioDisplay;
        private IReadOnlyList<SpotLight3D> _lamps = Array.Empty<SpotLight3D>();
        private Visual? _visual;
        private bool _jobsClaimed;

        internal NivaBuildSession(Node3D root, VehicleDefinition definition)
        { _root = root; _definition = definition; }

        private Node3D Root => _root ?? throw new InvalidOperationException("Niva build was already transferred or disposed.");

        internal IEnumerable<(string Name, Action Run)> Jobs()
        {
            if (_jobsClaimed) throw new InvalidOperationException("Niva build stages can only be enumerated once.");
            _jobsClaimed = true;
            yield return ("resources", PrepareResources);
            yield return ("body", BuildBody);
            yield return ("interior", BuildInterior);
            yield return ("cabin-controls", BuildCabinControls);
            yield return ("skin-body", () => SkinRefinement.FitPart(Root, "NivaBody"));
            yield return ("skin-hood", () => SkinRefinement.FitPart(Root, "NivaHood"));
            yield return ("skin-hatch", () => SkinRefinement.FitPart(Root, "NivaHatch"));
            yield return ("skin-interior", () => SkinRefinement.FitPart(Root, "NivaInterior"));
            yield return ("surface-prepare", PrepareSurfaceFinish);
            // The script owns the order for both its direct apply_to call and
            // the staged build. Only the completed visual enters the tree.
            var finish = _finish ?? throw new InvalidOperationException("Niva finish was not initialized.");
            foreach (var step in _finishSteps)
                yield return ("surface-" + step.Replace('_', '-'), () => finish.Call(step, Root));
            yield return ("presentation-details", BuildPresentationDetails);
        }

        private void PrepareResources()
        {
            PrepareNivaModelResources();
            _finishScript = GD.Load<GDScript>("res://scripts/niva_exterior/babay_finish.gd")
                ?? throw new InvalidOperationException("Niva finish script is missing.");
        }

        private void BuildBody() => VehicleVisualFactory.BuildNivaBody(Root, district: false);

        private void BuildInterior() => VehicleVisualFactory.BuildNivaCabin(Root, district: false);

        private void BuildCabinControls()
        {
            var root = Root;
            _parkingBrakeLever = NivaModelPart(root, "NivaHandbrake", "ParkingBrakeLever");
            _throttlePedal = NivaModelPart(root, "NivaThrottlePedal", "ThrottlePedal");
            _brakePedal = NivaModelPart(root, "NivaBrakePedal", "BrakePedal");
            _speed = Gauge(root, "Speedometer", new(-.52f, 1.102f, -.397f), .061f, "км/ч", NivaSpeedScale);
            _revs = Gauge(root, "Tachometer", new(-.36f, 1.102f, -.397f), .061f, "×1000", NivaTachScale,
                _definition.Mechanics?.MaxRpm ?? 0f);
            _radioDisplay = CabinLabel(root, "RadioTuningDisplay", "101.4", new(.10f, 1.008f, -.362f),
                .00025f, new(.76f, .83f, .43f));
            _steering = NivaSteering(root);

            // The self-driven mirror charm owns its own pendulum state. Keep it
            // out of Visual.Charm so the legacy controller swing stays disabled.
            var charm = new VehicleMirrorCharm
            { Name = "MirrorCharm", Position = new(.07f, 1.548f, -.19f), Scale = Vector3.One * .82f };
            root.AddChild(charm);
            AddBeadCord(NivaModelPart(charm, "NivaCharm", "MirrorCharmMesh"));
            NivaPlate(root, "FrontPlate", new(0, .537f, -1.904f), 180f);
            NivaPlate(root, "RearPlate", new(0, .707f, 1.932f), 0f);

            // Cabin presentation and audio read the controller's live state and
            // own no physics or save data.
            root.AddChild(new VehicleNivaCabin { Name = "CabinPresentation" });
            root.AddChild(new VehicleCabinAudio { Name = "CabinAudio" });
            foreach (var x in new[] { -.78f, .78f })
            foreach (var z in new[] { -1.18f, 1.10f })
            {
                var wheel = NivaWheel(root, new(x, .345f, z));
                _wheels.Add(wheel);
                if (z < 0) _frontWheels.Add(wheel);
                else _rearWheels.Add(wheel);
            }
        }

        private static void AddBeadCord(MeshInstance3D pendant)
        {
            // generate_niva.py builds the beads in pivot space, but the joined
            // GLB mesh twists about the first bead. Keep the cord in that mesh.
            var toMesh = pendant.Transform.AffineInverse();
            PhotoBookHands.Section Ring(Vector3 point) => new(toMesh * point, .00105f, .00105f);
            const int beads = 33;
            var loop = new PhotoBookHands.Section[beads + 4];
            loop[0] = Ring(new(-.009f, .014f, -.003f));
            loop[1] = Ring(new(-.012f, 0, 0));
            for (var i = 0; i < beads; i++)
            {
                var t = (float)i / (beads - 1);
                loop[i + 2] = Ring(new(.022f + (t - .5f) * .03f,
                    -.012f - .16f * Mathf.Sin(Mathf.Pi * t), -.006f + .01f * Mathf.Cos(Mathf.Pi * t)));
            }
            loop[^2] = Ring(new(.012f, 0, 0));
            loop[^1] = Ring(new(.009f, .014f, -.003f));

            using var cord = new SurfaceTool();
            cord.Begin(Mesh.PrimitiveType.Triangles);
            PhotoBookHands.Sweep(cord, loop, Vector3.Back, 6);
            PhotoBookHands.Sweep(cord, [loop[2 + beads / 2], Ring(new(.022f, -.192f, -.006f))], Vector3.Back, 6);
            cord.Index();
            RuralPropGeometry.Part(pendant, "BeadCord", cord.Commit(), Vector3.Zero, ModelMaterial("2a2b28__cloth"));
        }

        private void PrepareSurfaceFinish()
        {
            var root = Root;
            root.AddChild(new BabayCrush { Name = "CrushField" });
            var finish = (_finishScript ?? throw new InvalidOperationException("Niva resources were not prepared."))
                .New().As<Node3D>();
            root.AddChild(finish);
            _finish = finish;
            _finishSteps = finish.Call("begin_finish", root).AsStringArray();
        }

        private void BuildPresentationDetails()
        {
            var root = Root;
            // The decal skips packed carriageway, ice, water, interiors and bridge decks.
            root.AddChild(new VehicleSnowTracks
            { Name = "VehicleSnowTracks", TrackedWheels = _rearWheels.ToArray(), WheelRadius = .345f });
            root.AddChild(new VehicleImmersionDetails { Name = "ImmersionDetails" });
            _lamps = Headlights(root,
                new[] { new Vector3(-.623f, .784f, -1.79f), new Vector3(.623f, .784f, -1.79f) });
            _visual = new(root, _wheels, _frontWheels, Array.Empty<Node3D>(), null, _steering, _lamps,
                _speed, _revs, _radioDisplay, Charm: null, ParkingBrakeLever: _parkingBrakeLever,
                ThrottlePedal: _throttlePedal, BrakePedal: _brakePedal);
        }

        internal Visual TakeVisual()
        {
            var visual = _visual ?? throw new InvalidOperationException("Niva visual is not complete.");
            _visual = null;
            _root = null;
            return visual;
        }

        public void Dispose()
        {
            if (_root is { } root && GodotObject.IsInstanceValid(root)) root.Free();
            _root = null;
        }
    }
}
