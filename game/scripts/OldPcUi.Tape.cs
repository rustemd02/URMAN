using Godot;

namespace Urman.Godot;

public partial class OldPcUi
{
    private static readonly (string Name, string Path)[] TapeSongs = [
        ("Айса Хакимджан   /   Скрипка", "radio/music-one.wav"),
        ("За сценой   /   Настраивают гармонь", "sound_mood/garmon.wav"),
        ("Синяя кассета   /   Зал после концерта", "sound_mood/chatter.wav"),
        ("Scott Buckley   /   There is a Place", "sound_mood/there-is-a-place-scott-buckley.mp3"),
        ("Мансур   /   Проба микрофона у печки", "sound_mood/stove.wav"),
        ("Сторона Б   /   Следы на снегу", "sound_mood/boots_snow.wav"),
        ("Без названия   /   Двор", "sound_mood/village_life_layer.wav"),
        ("Конец стороны   /   Игла", "sound_mood/vinyl_crackle.wav")
    ];
    private AudioStreamPlayer _tape = null!;
    private ItemList _tracks = null!;
    private Label _lcd = null!;
    private HSlider _head = null!;
    private int _song;
    private bool _repeatSong;

    private void BuildTapeDeck(Control parent)
    {
        AudioSettingsService.EnsureBuses();
        _tape = new AudioStreamPlayer { Name = "Deck", Bus = AudioSettingsService.LoudspeakerBus, VolumeDb = -10 };
        parent.AddChild(_tape);
        _tape.Finished += () => PlayTape(_repeatSong ? _song : _song+1);
        _lcd = new Label { Name = "Display", ClipText = true, CustomMinimumSize = new(0,72),
            VerticalAlignment = VerticalAlignment.Center };
        parent.AddChild(_lcd);
        _head = new HSlider { Step = .05, Editable = false };
        _head.ValueChanged += at => { if (_tape.Playing || _tape.StreamPaused) _tape.Seek((float)at); };
        parent.AddChild(_head);
        var row = new HBoxContainer();
        parent.AddChild(row);
        DesktopButton(row,"Back","|◀",()=>PlayTape(_song-1));
        DesktopButton(row,"Play","Играть",()=> { if (_tape.StreamPaused) _tape.StreamPaused = false; else PlayTape(_song); });
        DesktopButton(row,"Pause","Пауза",()=> { if (_tape.Playing || _tape.StreamPaused) _tape.StreamPaused = !_tape.StreamPaused; });
        DesktopButton(row,"Stop","Стоп",()=>_tape.Stop());
        DesktopButton(row,"Next","▶|",()=>PlayTape(_song+1));
        var repeat = DesktopButton(row,"Repeat","Повтор",()=>_repeatSong = !_repeatSong);
        repeat.ToggleMode = true;
        var volume = new HSlider { MinValue = 0, MaxValue = 100, Value = 32, TooltipText = "Громкость",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(80,0) };
        volume.ValueChanged += v => _tape.VolumeDb = v == 0 ? -80 : Mathf.LinearToDb((float)v/100);
        row.AddChild(volume);
        _tracks = new ItemList { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        parent.AddChild(_tracks);
        for (int i=0;i<TapeSongs.Length;i++) _tracks.AddItem($"  {i+1:00}     {TapeSongs[i].Name}");
        _tracks.Select(0);
        _tracks.ItemSelected += i => PlayTape((int)i);
        _tracks.ItemActivated += i => PlayTape((int)i);
        var timer = new global::Godot.Timer { WaitTime = .2, Autostart = true };
        parent.AddChild(timer);
        timer.Timeout += () =>
        {
            if (!_lcd.IsVisibleInTree()) return;
            var at = _tape.GetPlaybackPosition();
            _head.SetValueNoSignal(at);
            _lcd.Text = $"  {(_tape.StreamPaused ? "II" : _tape.Playing ? "PLAY" : "STOP")}   {(int)at/60:00}:{(int)at%60:00}    •    {TapeSongs[_song].Name}";
        };
    }

    private void PlayTape(int index)
    {
        _song = (index+TapeSongs.Length)%TapeSongs.Length;
        _tracks.Select(_song);
        var stream = GD.Load<AudioStream>("res://assets/audio/act1/"+TapeSongs[_song].Path);
        if (stream == null) { _lcd.Text = "Нет записи"; return; }
        if (stream is AudioStreamWav { LoopMode: not AudioStreamWav.LoopModeEnum.Disabled } wav)
        {
            var copy = (AudioStreamWav)wav.Duplicate();
            copy.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
            stream = copy;
        }
        _tape.Stream = stream;
        _head.MaxValue = stream.GetLength();
        _head.Editable = true;
        _tape.StreamPaused = false;
        _tape.Play();
    }

    private void StyleTapeDeck()
    {
        _lcd.AddThemeStyleboxOverride("normal", DesktopStyle("111b1c","505768",3,8));
        _lcd.AddThemeColorOverride("font_color", new Color("acff67"));
        _tracks.AddThemeStyleboxOverride("panel",DesktopStyle("18212d","42465e",3,8));
        _tracks.AddThemeColorOverride("font_color",new Color("acff88"));
        _tracks.AddThemeConstantOverride("v_separation",10);
    }
}
