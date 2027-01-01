using System.Text.Json;
using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

/// <summary>Location, photo-acquisition, and disk feedback; runtime remains the state owner.</summary>
public partial class ExplorationFeedbackUi : CanvasLayer, IAccessibilitySettingsTarget
{
    private sealed record Place(string Key, string Title, string Subtitle, string? Zone);
    private sealed record AcquiredPhoto(string PhotoId, string Title);
    private readonly List<Place> _places = [];
    private readonly HashSet<string> _shown = new(StringComparer.Ordinal);
    private readonly HashSet<string> _shownPhotoIds = new(StringComparer.Ordinal);
    private readonly Queue<Place> _pendingTitles = new();
    private readonly Queue<AcquiredPhoto> _pendingPhotoTitles = new();
    private RuntimeBridge _bridge = null!;
    private Control _screen = null!;
    private VBoxContainer _title = null!;
    private HSeparator _titleRuleBottom = null!;
    private Label _name = null!, _subtitle = null!, _saveText = null!;
    private SaveGlyph _glyph = null!;
    private HBoxContainer _save = null!;
    private FirstPersonController? _player;
    private object? _session;
    private Tween? _titleTween;
    private double _scan, _saveRemaining, _playabilityRefresh;
    private int _writes;
    private bool _writeFailed, _reducedMotion, _playable, _titlePaused, _showingPlace;

    // Inside a photograph the village zone is the return address. Neither
    // that zone nor the player's local coordinates identify a village place.
    private bool CanShowPlace => _bridge.ActiveSceneId is { } scene && !Main.IsPhotoWorldScene(scene);

    public override void _Ready()
    {
        Layer = 18;
        _bridge = (RuntimeBridge)GetParent();
        _bridge.SaveFeedback += OnSaveFeedback;
        _bridge.PlayTimeBoundary += OnBoundary;
        AddToGroup(AccessibilityPresentation.TargetGroup);
        _player = FindPlayer();
        using var data = JsonDocument.Parse(global::Godot.FileAccess.GetFileAsString("res://content/world/location_titles.v1.json"));
        foreach (var row in data.RootElement.GetProperty("places").EnumerateArray())
            _places.Add(new(row.GetProperty("addressId").GetString()!, row.GetProperty("title").GetString()!, row.GetProperty("subtitle").GetString()!, null));
        foreach (var row in data.RootElement.GetProperty("zones").EnumerateArray())
            _places.Add(new(row.GetProperty("key").GetString()!, row.GetProperty("title").GetString()!, row.GetProperty("subtitle").GetString()!, row.GetProperty("zoneId").GetString()));
        _screen = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _screen.Theme = UrmanUiTheme.For(false);
        AddChild(_screen);
        _screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _title = new VBoxContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _screen.AddChild(_title);
        _title.AnchorLeft = .08f; _title.AnchorRight = .92f;
        _title.AnchorTop = _title.AnchorBottom = .42f;
        _title.AddThemeConstantOverride("separation", 10);
        _name = MakeLabel("", 38, UrmanUiTheme.DisplayRegularFont);
        _subtitle = MakeLabel("", 19, UrmanUiTheme.ItalicFont);
        _title.AddChild(_name); _title.AddChild(_subtitle);
        _titleRuleBottom = new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore };
        _title.AddChild(_titleRuleBottom);
        _save = new HBoxContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _screen.AddChild(_save);
        _save.AnchorLeft = .5f; _save.AnchorRight = 1;
        _save.AnchorTop = _save.AnchorBottom = 1;
        _save.GrowVertical = Control.GrowDirection.Begin;
        _save.OffsetLeft = 0; _save.OffsetRight = -32; _save.OffsetTop = -66; _save.OffsetBottom = -24;
        _save.Alignment = BoxContainer.AlignmentMode.End;
        _save.AddThemeConstantOverride("separation", 12);
        _glyph = new SaveGlyph { CustomMinimumSize = new Vector2(32, 32), MouseFilter = Control.MouseFilterEnum.Ignore };
        _saveText = MakeLabel("", 16, UrmanUiTheme.BodyFont);
        _saveText.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _saveText.HorizontalAlignment = HorizontalAlignment.Right;
        _save.AddChild(_saveText); _save.AddChild(_glyph);
        if (_player is { } player) ApplyAccessibilitySettings(player.Accessibility);
    }

    private static Label MakeLabel(string text, int size, Font font)
    {
        var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", UrmanUiTheme.Normal.Text);
        label.AddThemeColorOverride("font_outline_color", UrmanUiTheme.Normal.Ink);
        label.AddThemeConstantOverride("outline_size", 5);
        return label;
    }

    public override void _Process(double delta)
    {
        SynchronizeSession(_bridge.SessionIdentity);
        if (_writes == 0 && _saveRemaining > 0)
        {
            _saveRemaining -= delta;
            if (_saveRemaining <= 0) _save.Visible = false;
        }
        _playabilityRefresh -= delta;
        if (_playabilityRefresh <= 0)
        {
            _playabilityRefresh = .2;
            if (!IsPlayerAvailable(_player)) _player = FindPlayer();
            _playable = _bridge.CapturePlayTimeBlocks() == RuntimeBridge.PlayTimeBlock.None;
        }
        var playable = _playable && IsPlayerAvailable(_player) && !_player!.ModalOpen;
        if (_titleTween is { } tween && tween.IsValid())
        {
            var visible = playable && (!_showingPlace || CanShowPlace);
            if (_title.Visible != visible) _title.Visible = visible;
            if (playable && _titlePaused)
            {
                tween.Play();
                _titlePaused = false;
            }
            else if (!playable && !_titlePaused)
            {
                tween.Pause();
                _titlePaused = true;
            }
        }
        if (!playable) return;

        if ((_scan -= delta) <= 0)
        {
            _scan = .35;
            if (!IsPlayerAvailable(_player)) _player = FindPlayer();
            if (CanShowPlace && _player is { } player && IsPlayerAvailable(player))
            {
                var playerPosition = player.GlobalPosition;
                var registry = _bridge.NotebookSettlement;
                foreach (var place in _places)
                {
                    if (_shown.Contains(place.Key)) continue;
                    var reached = place.Zone is not null && _bridge.CurrentZoneId == place.Zone;
                    if (place.Zone is null && registry is not null && registry.CanonicalAddressId(place.Key) is { } addressId
                        && registry.Addresses.TryGetValue(addressId, out var address)
                        && registry.AccessPoints.TryGetValue(address.AccessId, out var access))
                    {
                        var dx = playerPosition.X - (float)access.Position.X;
                        var dz = playerPosition.Z - (float)access.Position.Z;
                        reached = dx * dx + dz * dz < 81
                            && Mathf.Abs(playerPosition.Y - (float)access.Position.Y) < 4;
                    }
                    if (!reached) continue;
                    _shown.Add(place.Key);
                    _pendingTitles.Enqueue(place);
                    break;
                }
            }
        }

        if (_titleTween?.IsRunning() == true) return;
        if (_pendingPhotoTitles.TryDequeue(out var acquiredPhoto))
        {
            PresentPhotoAcquired(acquiredPhoto);
            return;
        }
        if (_pendingTitles.Count > 0 && CanShowPlace && _pendingTitles.TryDequeue(out var next)) Present(next);
    }

    internal void QueuePhotoAcquired(object session, string photoId, string title)
    {
        // These discoveries are shown in hand or on screen. Don't replay a queue
        // of old titles when the album or printer view finally closes.
        if (photoId is "S-HAND" or "P-CELLAR" or "S-BANK" or "S-PRINT" or "P-COMMON") return;
        if (session is null || string.IsNullOrWhiteSpace(photoId) || string.IsNullOrWhiteSpace(title)
            || !IsInsideTree() || IsQueuedForDeletion() || _bridge is null
            || !GodotObject.IsInstanceValid(_bridge) || _bridge.IsQueuedForDeletion()
            || _bridge.IsPhotoBookProjectionDeferred || !ReferenceEquals(session, _bridge.SessionIdentity)) return;

        SynchronizeSession(session);
        if (_shownPhotoIds.Add(photoId)) _pendingPhotoTitles.Enqueue(new(photoId, title.Trim()));
    }

    private void SynchronizeSession(object? session)
    {
        if (ReferenceEquals(_session, session)) return;
        _session = session;
        _shown.Clear();
        _shownPhotoIds.Clear();
        _pendingTitles.Clear();
        _pendingPhotoTitles.Clear();
        _titleTween?.Kill();
        _titleTween = null;
        _titlePaused = false;
        _playable = false;
        _playabilityRefresh = 0;
        _title.Visible = false;
    }

    private FirstPersonController? FindPlayer() =>
        GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;

    private static bool IsPlayerAvailable(FirstPersonController? player) =>
        player is not null && GodotObject.IsInstanceValid(player)
        && player.IsInsideTree() && !player.IsQueuedForDeletion();

    private void PresentPhotoAcquired(AcquiredPhoto photo)
    {
        var subtitle = photo.PhotoId == "P-WATER" ? "Копия от әби" : "Новый снимок";
        Present(new("photo-acquired:" + photo.PhotoId, photo.Title, subtitle, null), isPlace: false);
    }

    private void OnBoundary(string boundary)
    {
        if (boundary != "load-start") return;
        _titleTween?.Kill();
        _titleTween = null;
        _titlePaused = false;
        _playable = false;
        _playabilityRefresh = 0;
        _pendingTitles.Clear();
        _pendingPhotoTitles.Clear();
        _title.Visible = false;
    }

    private void Present(Place place, bool isPlace = true)
    {
        _titleTween?.Kill();
        _showingPlace = isPlace;
        // Keep the new print above the speaker's face. The current mission
        // already shows how to open the book.
        _title.AnchorTop = _title.AnchorBottom = isPlace ? .14f : .28f;
        _title.AnchorLeft = isPlace ? .035f : .08f;
        _title.AnchorRight = isPlace ? .34f : .92f;
        _name.HorizontalAlignment = _subtitle.HorizontalAlignment =
            isPlace ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        _titleRuleBottom.Visible = _name.Visible = isPlace;
        _name.Text = place.Title;
        _subtitle.Text = isPlace ? place.Subtitle : $"{place.Subtitle} · «{place.Title}»";
        _titlePaused = false;
        _title.Visible = true;
        _title.Modulate = new Color(1, 1, 1, _reducedMotion ? 1 : 0);
        _titleTween = CreateTween();
        if (!_reducedMotion) _titleTween.TweenProperty(_title, "modulate:a", 1f, .28).SetTrans(Tween.TransitionType.Sine);
        _titleTween.TweenInterval(isPlace ? 2.4 : 3.2);
        if (!_reducedMotion) _titleTween.TweenProperty(_title, "modulate:a", 0f, .48);
        _titleTween.TweenCallback(Callable.From(() => { _title.Visible = false; _titleTween = null; }));
    }

    private void OnSaveFeedback(bool? result)
    {
        if (result is null)
        {
            if (_writes == 0) _writeFailed = false;
            _writes++;
        }
        else
        {
            _writes = Math.Max(0, _writes - 1);
            _writeFailed |= result == false;
        }
        // Quiet checkpoints during the opening. A failed write must still be
        // visible, and manual saves in the pause menu retain their own status.
        _save.Visible = _writeFailed || _bridge.ActiveSceneId is not (Main.PrologueSceneId or Main.NivaArrivalSceneId);
        _glyph.Busy = _writes > 0;
        _glyph.Failed = _writeFailed;
        _glyph.QueueRedraw();
        _saveText.Text = _writes > 0 ? "Сохранение…" : _writeFailed ? "Не удалось сохранить · повторите в меню" : "Сохранено";
        _saveRemaining = _writeFailed ? 8 : 2.5;
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _reducedMotion = settings.ReducedMotion;
        _glyph.ReducedMotion = _reducedMotion;
        _screen.Theme = UrmanUiTheme.For(settings);
        var palette = UrmanUiTheme.Colours(settings);
        var ruleColour = palette.Line with { A = settings.HighContrast ? 1f : .45f };
        _titleRuleBottom.Modulate = ruleColour;
        _glyph.Tint = palette.Text;
        _glyph.QueueRedraw();
        ApplyTextSettings(_name, 38, palette.Text, settings.TextScale);
        ApplyTextSettings(_subtitle, 19, palette.Text, settings.TextScale);
        ApplyTextSettings(_saveText, 16, palette.Text, settings.TextScale);
    }

    private static void ApplyTextSettings(Label label, int size, Color colour, double scale)
    {
        label.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(size * (float)scale));
        label.AddThemeColorOverride("font_color", colour);
    }

    public override void _ExitTree()
    {
        _bridge.SaveFeedback -= OnSaveFeedback;
        _bridge.PlayTimeBoundary -= OnBoundary;
        _titleTween?.Kill();
    }
}

internal partial class SaveGlyph : Control
{
    public bool Busy, Failed, ReducedMotion;
    public Color Tint = UrmanUiTheme.Normal.Text;
    private float _angle;
    private double _redrawRemaining;
    public override void _Process(double delta)
    {
        if (!Busy || ReducedMotion || !IsVisibleInTree())
        {
            _redrawRemaining = 0;
            return;
        }
        _angle += (float)delta * 3;
        _redrawRemaining -= delta;
        if (_redrawRemaining > 0) return;
        _redrawRemaining = .05;
        QueueRedraw();
    }
    public override void _Draw()
    {
        var center = Size / 2;
        if (Busy) DrawArc(center, 12, ReducedMotion ? 0 : _angle, (ReducedMotion ? 0 : _angle) + Mathf.Pi * 1.5f, 24, Tint, 2, true);
        else if (Failed)
        {
            DrawCircle(center, 12, Tint, false, 2, true);
            DrawLine(center + new Vector2(0, -6), center + new Vector2(0, 2), Tint, 2, true);
            DrawCircle(center + new Vector2(0, 6), 1.5f, Tint);
        }
        else
        {
            DrawRect(new Rect2(center - new Vector2(11, 11), new Vector2(22, 22)), Tint, false, 2);
            DrawRect(new Rect2(center - new Vector2(5, 10), new Vector2(10, 7)), Tint, false, 2);
            DrawRect(new Rect2(center + new Vector2(-6, 2), new Vector2(12, 8)), Tint, false, 2);
        }
    }
}
