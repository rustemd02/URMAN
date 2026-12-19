using System;
using Godot;

namespace Urman.Godot;

public partial class MilashMarket
{
    private AudioStreamPlayer3D _entryBell = null!;
    private ulong _entryFrame;
    private int _entryRevision, _entrySide;
    private Vector3 _entryPrevious;
    private object? _entrySession;

    private const string ShopTrack = "res://assets/audio/act1/milash/rowan.wav";
    private AudioStreamPlayer3D? _shopSpeaker;
    private AudioEffectLowPassFilter? _shopFilter;
    private float _shopPresence;
    private Act1ConnectedWorld? _shopWorld;
    private bool _skipShopMusic;

    private void StopShopMusic()
    {
        if (IsInstanceValid(_shopSpeaker) && _shopSpeaker!.Playing) _shopSpeaker.Stop();
        _shopPresence = 0f;
    }

    public override void _ExitTree()
    {
        CancelShelfRequests();
        StopShopMusic();
        if (_shopFilter is null) return;
        var bus = AudioServer.GetBusIndex(AudioSettingsService.MarketBus);
        if (bus >= 0)
            for (var i = AudioServer.GetBusEffectCount(bus) - 1; i >= 0; i--)
                if (AudioServer.GetBusEffect(bus, i) == _shopFilter) AudioServer.RemoveBusEffect(bus, i);
        _shopFilter = null;
    }

    private void TickShopMusic(float dt, Vector3 listener)
    {
        if (_skipShopMusic) return;
        if (!IsInstanceValid(_shopWorld)) _shopWorld = GetTree().GetFirstNodeInGroup("act1_connected_world") as Act1ConnectedWorld;
        if (_session is null || _player!.SessionTransitionActive || _shopWorld?.AdhanPlaying == true)
        {
            StopShopMusic();
            return;
        }
        // Inside the shop the receiver is over the till. Outside only the
        // actual opening carries sound, not the rear or side of the building.
        var depth = ShellDoorTrack - listener.Z;
        var inRoom = ContainsPoint(_player.GlobalPosition);
        var portal = _shellTravel * (1f - Mathf.SmoothStep(.95f, 2.15f, Mathf.Abs(listener.X)))
            * (1f - Mathf.SmoothStep(.1f, 4.1f, Mathf.Abs(depth)));
        var target = inRoom ? Mathf.Lerp(.62f, 1f, Mathf.SmoothStep(0f, 1.65f, depth)) : .62f * portal;
        if (_player.ModalOpen) target *= .62f;
        _shopPresence = Mathf.MoveToward(_shopPresence, target, dt * (inRoom ? 2.8f : 1.9f));
        if (_shopPresence <= 0f)
        {
            StopShopMusic();
            return;
        }
        if (_shopSpeaker is null)
        {
            if (AudioSettingsService.LoadSound(ShopTrack) is not AudioStreamWav track)
            {
                _skipShopMusic = true;
                GD.PushWarning($"Shop receiver could not load {ShopTrack}");
                return;
            }
            AudioSettingsService.EnsureBuses();
            track.LoopEnd = checked((int)Math.Round(track.GetLength() * track.MixRate));
            track.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            _shopFilter = new AudioEffectLowPassFilter { CutoffHz = 700f, Resonance = .18f };
            AudioServer.AddBusEffect(AudioServer.GetBusIndex(AudioSettingsService.MarketBus), _shopFilter);
            _shopSpeaker = new AudioStreamPlayer3D
            {
                Name = "ShopReceiver", Position = new(3.12f, 2.48f, 3.21f),
                Stream = track, Bus = AudioSettingsService.MarketBus,
                UnitSize = 4f, MaxDistance = 16f, MaxDb = -13f, VolumeDb = -65f
            };
            AddChild(_shopSpeaker);
        }

        _shopFilter!.CutoffHz = 680f * Mathf.Pow(8.5f, _shopPresence);
        _shopSpeaker.VolumeDb = -16f + Mathf.LinearToDb(_shopPresence * _shopPresence);
        if (!_shopSpeaker.Playing)
        {
            // The set keeps time while out of range, without decoding it.
            var phase = (Time.GetTicksMsec() * .001) % _shopSpeaker.Stream.GetLength();
            _shopSpeaker.Play((float)phase);
        }
    }

    private void ShellWindowPrints(ShellBatch trim)
    {
        var paper = PainterlyMaterialLibrary.ForColor("d4c398", "paper", sheltered: true);
        var tape = new StandardMaterial3D { AlbedoColor = new("d1b47d"), Roughness = .4f };
        void Poster(string name, string file, float x, float y, float width, float tilt)
        {
            var path = "res://assets/textures/act1/milash/" + file;
            Texture2D texture;
            if (ResourceLoader.Exists(path)) texture = ResourceLoader.Load<Texture2D>(path);
            else
            {
                // A checkout can open before the editor has imported the new sheets.
                using var image = Image.LoadFromFile(path);
                if (image == null || image.IsEmpty()) return;
                image.GenerateMipmaps();
                texture = ImageTexture.CreateFromImage(image);
            }
            // Inside surface of the fixed glass. The leaf runs behind the paper.
            var size = new Vector2(width, width * texture.GetHeight() / texture.GetWidth());
            var sheet = new Node3D { Name = name, Position = new(x, y, 4.597f), Rotation = new(0, 0, tilt) };
            AddChild(sheet);
            sheet.AddChild(new MeshInstance3D
            {
                Name = "Print", Mesh = new QuadMesh { Size = size },
                MaterialOverride = new StandardMaterial3D { AlbedoTexture = texture, Roughness = .92f,
                    TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            ShellPanel(sheet, "PaperBack", new(0, 0, -.002f), new(size.X, size.Y, .001f), paper, false);
            foreach (var s in new[] { -1, 1 })
            foreach (var t in new[] { -1, 1 })
            {
                var at = new Vector3(s * (size.X * .5f - .024f), t * size.Y * .5f, -.004f);
                trim.Box(tape, sheet.Transform * at, new(.089f, .022f, .001f), s * t * .58f + tilt);
            }
        }
        Poster("BreadAdvertisement", "window_bread_v1.png", -2.078f, 1.175f, .582f, -.021f);
        Poster("MilkAdvertisement", "window_milk_v1.png", 2.128f, 1.229f, .539f, .015f);

        // Old die-cut decals. Both sit on fixed panes, clear of the breakable light.
        var faded = new StandardMaterial3D { AlbedoColor = new("eddfbc"), Roughness = .75f };
        var red = new StandardMaterial3D { AlbedoColor = new("bf493a"), Roughness = .69f };
        var blue = new StandardMaterial3D { AlbedoColor = new("4f99aa"), Roughness = .72f };
        var ochre = new StandardMaterial3D { AlbedoColor = new("e1a448"), Roughness = .73f };
        var green = new StandardMaterial3D { AlbedoColor = new("547350"), Roughness = .76f };
        // A little ice cream cup on the surviving upper light.
        const float cx = -3.72f, cy = 2.18f;
        trim.Bead(faded, new(cx, cy, 4.619f), new(.162f, .113f, .0016f));
        trim.Bead(blue, new(cx, cy, 4.621f), new(.154f, .105f, .0015f));
        for (int i = -1; i <= 1; i++)
            trim.Bead(faded, new(cx + i * .027f, cy + .041f - .02f * Math.Abs(i), 4.623f),
                new(.038f, .033f, .0014f));
        trim.Box(ochre, new(cx, cy - .032f, 4.625f), new(.092f, .083f, .0015f));
        trim.Box(red, new(cx, cy - .025f, 4.627f), new(.096f, .029f, .0015f));
        foreach (var s in new[] { -1, 1 })
        {
            for (int i = 0; i < 3; i++)
                trim.Box(faded, new(cx + s * .105f, cy + s * .014f, 4.624f), new(.047f, .005f, .001f),
                    Mathf.Pi * i / 3);
        }
        // Twin cherries on the return pane above the parked baskets.
        trim.Bead(faded, new(-4.310f, 1.51f, 3.775f), new(.0015f, .155f, .155f));
        trim.Bead(ochre, new(-4.312f, 1.51f, 3.775f), new(.0015f, .146f, .146f));
        foreach (var s in new[] { -1, 1 })
        {
            var z = 3.775f + s * .054f;
            var y = 1.47f - s * .012f;
            trim.Rod(green, new(-4.316f, 1.594f, 3.792f), new(-4.316f, y, z), .005f);
            trim.Bead(red, new(-4.321f, y, z), new(.0017f, .053f, .057f));
            trim.Bead(faded, new(-4.324f, y + .021f, z - .021f), new(.001f, .012f, .008f));
        }
        trim.Bead(green, new(-4.319f, 1.592f, 3.744f), new(.002f, .023f, .05f));
    }

    private void ShellDoorDrive(ShellBatch trim, Material aluminium, Material rubber, Material zinc)
    {
        const float z = 4.554f;
        trim.Box(aluminium, new(0, 2.361f, z), new(4.61f, .158f, .19f));
        trim.Box(rubber, new(0, 2.282f, ShellDoorTrack), new(4.46f, .005f, .061f));
        var sensorGlass = new StandardMaterial3D { AlbedoColor = new("121c26"), Roughness = .11f, Metallic = .33f };
        var diode = ShellGlow("71ea97", 1.2f);
        foreach (int side in new[] { -1, 1 })
        {
            trim.Box(zinc, new(side * 2.311f, 2.361f, z), new(.012f, .158f, .19f));
            trim.Box(zinc, new(0, 2.301f, z + side * .096f), new(4.59f, .006f, .004f));
            trim.Box(rubber, new(0, 2.357f, z + side * .108f), new(.258f, .095f, .034f));
            trim.Bead(sensorGlass, new(0, 2.347f, z + side * .122f), new(.116f, .048f, .036f));
            trim.Bead(diode, new(.067f, 2.345f, z + side * .153f), new(.005f, .005f, .003f));
            for (int i = -3; i <= 3; i++)
                trim.Bead(zinc, new(i * .743f, 2.409f, z + side * .096f), new(.006f, .006f, .002f));
        }
        // The small indoor sounder hangs off the motor cover.
        trim.Box(aluminium, new(.83f, 2.352f, 4.431f), new(.155f, .113f, .055f));
        for (int i = -3; i <= 3; i++)
            trim.Box(rubber, new(.83f, 2.352f + .011f * i, 4.402f), new(.088f, .003f, .003f));
        _entryBell = new AudioStreamPlayer3D { Name = "EntryBell", Position = new(.83f, 2.352f, 4.40f),
            Stream = EntranceBellSound(), Bus = AudioSettingsService.SfxBus, UnitSize = 2.4f,
            VolumeDb = -12f, MaxDistance = 11f };
        AddChild(_entryBell);
    }

    private static void ShellDoorStickers(ShellBatch frame, int side, int face,
        Material white, Material rubber, Material amber)
    {
        // The two safety disks point away from the seam and travel with the glass.
        const float height = 1.34f;
        float cx = -side * .23f;
        frame.Bead(white, new(cx, height, face * .009f), new(.095f, .095f, .0018f));
        frame.Bead(amber, new(cx, height, face * .012f), new(.086f, .086f, .0016f));
        foreach (int s in new[] { -1, 1 })
        {
            frame.Box(rubber, new(cx, height + s * .021f, face * .014f), new(.069f, .014f, .001f),
                -.72f * s * side);
            frame.Box(white, new(s * .247f, .91f, face * .008f), new(.457f, .019f, .001f));
            frame.Box(white, new(s * .247f, .876f, face * .008f), new(.457f, .007f, .001f));
        }
    }

    private void TickEntranceBell(Vector3 at, float dt)
    {
        var frame = Engine.GetPhysicsFrames();
        int revision = _player?.PresentationTransformRevision ?? -1;
        bool walking = _player is { VehicleControlled: false, ModalOpen: false }
            && Mathf.Abs(at.X) < ShellDoorHalf && at.Y is > -.32f and < .52f;
        // Ignore new sessions, teleports, cars, and intervals when the shop did not tick.
        if (!walking || _entryFrame + 1 != frame || _entryRevision != revision
            || !ReferenceEquals(_entrySession, _session) || at.DistanceTo(_entryPrevious) > .06f + 10f * dt)
            _entrySide = 0;
        float z = at.Z - ShellDoorTrack;
        if (_entrySide != 0 && _entrySide * z < 0 && _shellTravel > .2f)
        {
            if (!_entryBell.Playing) _entryBell.Play();
            _entrySide = 0;
        }
        // Moving back and forth in the doorway cannot retrigger the chime.
        if (walking && Mathf.Abs(z) > .32f) _entrySide = Math.Sign(z);
        _entryFrame = frame;
        _entryPrevious = at;
        _entryRevision = revision;
        _entrySession = _session;
    }

    private static AudioStreamWav EntranceBellSound()
    {
        const int rate = 32000;
        var wave = new float[rate * 3 / 2];
        void Bar(float start, float pitch, float gain)
        {
            // A spring hammer on two short metal bars: a soft attack, beating
            // fundamentals, bright inharmonic partials and a short shop reflection.
            int offset = (int)(rate * start);
            for (int i = 0; i + offset < wave.Length; i++)
            {
                float t = (float)i / rate;
                float phase = Mathf.Tau * pitch * t;
                float ring = (.64f * MathF.Sin(phase) + .17f * MathF.Sin(phase * 1.0036f)) * MathF.Exp(-5.4f * t)
                    + .18f * MathF.Sin(phase * 2.683f) * MathF.Exp(-13f * t)
                    + .075f * MathF.Sin(phase * 5.14f) * MathF.Exp(-37f * t)
                    + .11f * MathF.Sin(phase * .31f) * MathF.Exp(-103f * t);
                wave[offset + i] += gain * ring * (1f - MathF.Exp(-780f * t));
            }
        }
        Bar(0, 1046.5f, .82f);
        Bar(.212f, 784f, .69f);
        var pcm = new byte[wave.Length * 2];
        for (int i = 0; i < wave.Length; i++)
        {
            var reflected = i >= 928 ? .095f * wave[i - 928] : 0f;
            var sample = (short)(Math.Clamp(wave[i] + reflected, -1, 1) * 31100);
            pcm[2 * i] = (byte)sample;
            pcm[2 * i + 1] = (byte)(sample >> 8);
        }
        return new AudioStreamWav { MixRate = rate, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = pcm };
    }
}
