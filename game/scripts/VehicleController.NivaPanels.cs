using Godot;

namespace Urman.Godot;

public partial class VehicleController
{
    // Only the parked fleet car owns these interactions. The prologue's
    // presentation copy and the district car share the closed body meshes.
    private sealed class NivaPanel(Node3D hinge, float angle, InteractionTarget handle,
        InteractionTarget item, string open, string close)
    {
        public Node3D Hinge => hinge;
        public bool IsOpen { get; private set; }
        public float Travel { get; private set; }

        public void Toggle()
        {
            IsOpen = !IsOpen;
            handle.Prompt = IsOpen ? close : open;
            if (Travel == 0f && IsOpen) UiFoley.PlayWorld(hinge, handle.GlobalPosition, "niva_catch");
        }

        public void Reset(bool raised = false)
        {
            IsOpen = raised;
            Travel = raised ? 1f : 0f;
            hinge.RotationDegrees = new(angle * Travel, 0, 0);
            handle.Prompt = raised ? close : open;
            item.SetPresentationEnabled(false);
            handle.SetPresentationEnabled(false);
        }

        public void Tick(float dt, bool parked, bool detached = false)
        {
            if (handle.PresentationEnabled != parked) handle.SetPresentationEnabled(parked);
            var next = Mathf.MoveToward(Travel, IsOpen ? 1f : 0f, dt / (IsOpen ? .66f : .45f));
            var accessible = parked && (detached || IsOpen && next == 1f);
            if (item.PresentationEnabled != accessible) item.SetPresentationEnabled(accessible);
            if (next == Travel) return;
            Travel = next;
            hinge.RotationDegrees = new(angle * Mathf.SmoothStep(0f, 1f, Travel), 0, 0);
            if (Travel == 0f) UiFoley.PlayWorld(hinge, handle.GlobalPosition, "niva_lid");
        }
    }

    private const string MountLamp = "Поставить фонарь на задний бампер";
    private const string MountToy = "Поставить маленькую Ниву на панель";
    private NivaPanel _hood = null!, _hatch = null!;
    private InteractionTarget _workLampGrip = null!, _toyGrip = null!;
    private Vector3 _underHoodGrip, _rearLampGrip;
    private Node3D _toyNiva = null!, _toyLights = null!, _workLamp = null!;
    private SpotLight3D _workBeam = null!;
    private bool _toyOnDash, _greetDriver, _lampAtRear;
    private float _toyGreeting;
    private static readonly Vector3 ToyShelf = new(0, .931f, 1.69f);
    private static readonly Vector3 ToyDash = new(.15f, 1.104f, -.486f);

    private void ConfigureNivaPanels()
    {
        // The player's ray also sees the solid chassis. Put the grips on its
        // outer face and the two small reach zones just in front of them.
        // Layer 4 is interaction-only, never a new driving or walking obstacle.
        var front = Definition.HullCenter.Z - Definition.HullSize.Z * .5f - .03f;
        var rear = Definition.HullCenter.Z + Definition.HullSize.Z * .5f + .03f;
        InteractionTarget Target(string name, string prompt, Vector3 position, Vector3 size)
        {
            var target = new InteractionTarget
            {
                Name = name, InteractionId = $"vehicle/{Definition.Id}/{name}", Prompt = prompt,
                CollisionLayer = 4, CollisionMask = 0, Position = position,
                PresentationRepeatAvailable = () => Driver is null,
                PresentationGate = () => IsVisibleInTree() && PlacementAvailable && !_fleet.Suspended && _fleet.Occupied is null
            };
            target.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
            AddChild(target);
            return target;
        }

        if (_babayFinish is { } finish)
        {
            _nivaWash = Target("WashBody","Вымыть Ниву",new(.953f,.85f,.12f),new(.065f,.8f,1.05f));
            _nivaWash.SetPresentationEnabled(false);
            _nivaWash.PresentationRepeat = () =>
            {
                if (Driver is not null || !finish.Call("needs_wash").AsBool()) return;
                finish.Call("wash_body");
                _nivaWash.SetPresentationEnabled(false);
                _fleet.MarkDirty();
                if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
                    player.NotifyTraversal("Грязь смыта. Повреждения остались.");
            };
        }
        var bonnet = Target("HoodGrip", "Открыть капот", new(0, 1.21f, front), new(1.46f, .78f, .05f));
        var boot = Target("HatchGrip", "Открыть багажник", new(0, 1.25f, rear), new(1.29f, .86f, .05f));
        _underHoodGrip = new(0, 1.46f, front - .06f);
        _rearLampGrip = new(.70f, .632f, rear + .06f);
        var lamp = _workLampGrip = Target("WorkLamp", MountLamp, _underHoodGrip, new(.54f, .31f, .045f));
        var miniature = _toyGrip = Target("ToyCar", MountToy,
            new(0, 1.22f, rear + .06f), new(.55f, .42f, .045f));
        _hood = new(_visual.Root.GetNode<Node3D>("NivaHood"), -60f, bonnet, lamp, bonnet.Prompt, "Закрыть капот");
        _hatch = new(_visual.Root.GetNode<Node3D>("NivaHatch"), -68f, boot, miniature, boot.Prompt, "Закрыть багажник");
        (_toyNiva, _toyLights) = VehicleVisualFactory.BuildNivaToy(_visual.Root);
        (_workLamp, _workBeam) = VehicleVisualFactory.BuildNivaWorkLamp(_visual.Root);
        bonnet.PresentationRepeat = () =>
        {
            _hood.Toggle();
            _fleet.MarkDirty();
            if (_hood.IsOpen && EngineRunning && _mechanics is { } motor
                && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
                player.NotifyTraversal($"Холостой ход · {motor.Rpm:0} об/мин");
        };
        boot.PresentationRepeat = () => { _hatch.Toggle(); _fleet.MarkDirty(); };
        lamp.PresentationRepeat = () =>
        {
            _lampAtRear = !_lampAtRear;
            UiFoley.PlayWorld(this, lamp.GlobalPosition, "niva_catch");
            AlignNivaItemTargets();
            UpdateWorkLamp();
            _fleet.MarkDirty();
            if (_lampAtRear && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
                player.NotifyTraversal("Фонарь загорится на заднем ходу и при открытом багажнике.");
        };
        miniature.PresentationRepeat = () =>
        {
            _toyOnDash = !_toyOnDash;
            _greetDriver = _toyOnDash;
            AlignNivaItemTargets();
            UiFoley.PlayWorld(this, miniature.GlobalPosition, "button");
            PlaceToy();
            _fleet.MarkDirty();
        };
    }

    private void AlignNivaItemTargets()
    {
        _workLampGrip.Position = _lampAtRear ? _rearLampGrip : _underHoodGrip;
        _workLampGrip.Prompt = _lampAtRear ? "Вернуть фонарь под капот" : MountLamp;
        _toyGrip.Prompt = _toyOnDash ? "Вернуть сюда Ниву с панели" : MountToy;
    }

    private void ResetNivaPanels(bool forSession = false)
    {
        _hood.Reset();
        _hatch.Reset();
        _toyGreeting = 0;
        if (forSession)
        {
            _lampAtRear = _toyOnDash = _greetDriver = false;
            AlignNivaItemTargets();
        }
        PlaceToy();
        UpdateWorkLamp();
    }

    private void TickNivaPanels(float dt)
    {
        var parked = Driver is null;
        _hood.Tick(dt, parked, detached: _lampAtRear);
        _hatch.Tick(dt, parked);
        UpdateWorkLamp();
        if (!_toyOnDash) return;
        if (_greetDriver && Driver is { ModalOpen: false } && !_controlsNeedRelease)
        {
            _greetDriver = false;
            _toyGreeting = .38f;
            PlayToyHorn();
        }
        _toyGreeting = Math.Max(0, _toyGreeting - dt);
        PlaceToy();
    }

    private void UpdateWorkLamp()
    {
        // A single magnetic lamp, either clipped underneath the bonnet or on
        // the bumper. The rear position lights the snow when loading or backing.
        var visible = _lampAtRear || _hood.Travel > 0;
        if (_workLamp.Visible != visible) _workLamp.Visible = visible;
        if (!visible) return;
        var pose = _lampAtRear
            ? new Transform3D(Basis.FromEuler(new(-.32f, Mathf.Pi, 0)), new(.70f, .632f, 2.01f))
            : _hood.Hinge.Transform * new Transform3D(new Basis(Vector3.Right, -.72f), new(0, -.07f, .56f));
        if (_workLamp.Transform != pose) _workLamp.Transform = pose;
        var lit = _lampAtRear ? _hatch.Travel > .2f || Speed < -.08f : _hood.Travel > .25f;
        if (_workBeam.Visible != lit) _workBeam.Visible = lit;
    }

    private void PlaceToy()
    {
        var animated = _toyOnDash && Driver is { ReducedMotion: false };
        var roll = animated ? _bodyRoll * 2f : 0f;
        var pitch = animated ? _bodyPitchAngle * 2f : 0f;
        // The little chassis rocks on the same springs as the big one.
        var lean = Basis.FromEuler(new(pitch, 0, roll));
        var lift = .055f * Mathf.Abs(roll) + .035f * Mathf.Abs(pitch);
        var pose = new Transform3D(lean * new Basis(Vector3.Up, _toyOnDash ? 2.14f : 2.78f),
            _toyOnDash ? ToyDash + Vector3.Up * lift : ToyShelf);
        if (_toyNiva.Transform != pose) _toyNiva.Transform = pose;
        var lit = _toyOnDash && (_toyGreeting > 0
            ? !animated || _toyGreeting is > .25f or < .16f : Headlights);
        if (_toyLights.Visible != lit) _toyLights.Visible = lit;
    }

    private void PlayToyHorn()
    {
        if (DisplayServer.GetName() == "headless") return;
        // Two short, slightly drooping notes from the toy's little buzzer.
        const int rate = 22050;
        var data = new byte[(int)(rate * .38f) * 2];
        for (var i = 0; i < data.Length / 2; i++)
        {
            var t = (double)i / rate;
            var second = t >= .22;
            if (second) t -= .22;
            var edge = Math.Clamp(Math.Min(t, (second ? .16 : .13) - t) / .012, 0, 1);
            var phase = Math.Tau * ((second ? 740 : 554) - 48 * t) * t;
            var sample = (short)(14500 * edge * (Math.Sin(phase) + .25 * Math.Sin(phase * 2)));
            data[i * 2] = (byte)(sample & 255);
            data[i * 2 + 1] = (byte)(sample >> 8);
        }
        var horn = new WorldFoleyPlayer
        {
            Name = "ToyHorn", Bus = AudioSettingsService.SfxBus, VolumeDb = -17, MaxDistance = 5,
            Stream = new AudioStreamWav { MixRate = rate, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = data }
        };
        _toyNiva.AddChild(horn);
        horn.AddToGroup("world_foley");
        horn.Finished += horn.QueueFree;
        horn.RequestPlay(false);
    }
}
