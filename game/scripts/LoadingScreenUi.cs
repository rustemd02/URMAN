using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

public partial class LoadingScreenUi : CanvasLayer, IAccessibilitySettingsTarget
{
    private Control _screen = null!;
    private PanelContainer _panel = null!;
    private Label _title = null!;
    private Label _detail = null!;
    private Control _progress = null!;
    private Button? _cancelButton;
    private Action? _cancel;
    private float? _resourceFraction;
    private const int StageCount = (int)Act1ConnectedWorld.VillageStage.Season + 1;
    internal const float PrintRevealSeconds = 1.15f;
    private int _stage;
    private bool _hidden;
    private bool _cancelPointerPressed;
    private AccessibilitySettingsSnapshot _accessibility = AccessibilitySettingsSnapshot.Default;

    public static LoadingScreenUi Show(Node owner, string title, string detail = "", Action? cancel = null,
        bool showPhotos = true, Texture2D? entryPhoto = null)
    {
        var loading = new LoadingScreenUi
        {
            Name = "LoadingScreenUi",
            Layer = 130,
            ProcessMode = ProcessModeEnum.Always
        };
        loading._showPhotos = showPhotos && entryPhoto is null;
        loading._entryPhoto = entryPhoto;
        loading._titleText = title;
        loading._detailText = detail;
        loading._cancel = cancel;
        owner.AddChild(loading);
        return loading;
    }

    private string _titleText = "Подождите";
    private string _detailText = "";
    private bool _showPhotos = true;
    private Texture2D? _entryPhoto;
    private bool _returnSpread;
    internal (Vector2 Center, Vector2 Span) ReturnPrintPose { get; private set; }
    private AmbientAudioDirector? _forestWind;

    public override void _Ready()
    {
        AddToGroup(AccessibilityPresentation.TargetGroup);
        if (_entryPhoto is not null) AddToGroup("photo_exposure");
        BuildScreen();
        if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
            ApplyAccessibilitySettings(player.Accessibility);
        if (_cancelButton is not null) Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (_hidden || _screen is not { Visible: true }) return;
        if (_cancel is not null && _cancelButton is { Disabled: false } button)
        {
            // A repeated Enter/A from opening the photograph must not cancel it.
            // Escape/B works immediately, Accept only after navigating to Cancel.
            if (inputEvent.IsActionPressed("ui_cancel")
                || (button.HasFocus() && inputEvent.IsActionPressed("ui_accept")))
            {
                // Handle these before GUI dispatch so the same key cannot also
                // trigger the journal, pause menu or an underlying game action.
                if (!inputEvent.IsEcho()) CancelOnce();
            }
            else if (inputEvent.IsActionPressed("ui_focus_next") || inputEvent.IsActionPressed("ui_focus_prev")
                || inputEvent.IsActionPressed("ui_up") || inputEvent.IsActionPressed("ui_down")
                || inputEvent.IsActionPressed("ui_left") || inputEvent.IsActionPressed("ui_right"))
            {
                button.GrabFocus();
            }
            else if (inputEvent is InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse)
            {
                var onButton = button.GetGlobalRect().HasPoint(mouse.Position);
                var ownsRelease = !mouse.Pressed && _cancelPointerPressed;
                _cancelPointerPressed = mouse.Pressed && onButton;
                if (onButton || ownsRelease) return; // Only this control may receive a GUI click.
            }
            else if (inputEvent is InputEventMouseMotion motion && button.GetGlobalRect().HasPoint(motion.Position))
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (!_hidden && _screen is { Visible: true }) GetViewport().SetInputAsHandled();
    }

    internal void ShowVillageStage(Act1ConnectedWorld.VillageStage stage)
    {
        if (_hidden || IsQueuedForDeletion() || !IsInstanceValid(_detail)) return;
        // The story route is committed before the first village job, even
        // when an older album has no developed hill print for the spread.
        if (_stage == 0 && _entryPhoto is not null && GetParent() is RuntimeBridge bridge
            && GetTree().GetFirstNodeInGroup("ambient_audio") is AmbientAudioDirector ambience)
            ambience.LeadBankWind(this, bridge);
        // These are construction passes, not the player's destination.
        _stage = (int)stage + 1;
        _resourceFraction = null;
        if (_entryPhoto is null)
        {
            _detail.Text = $"Подготовка деревни · этап {_stage} из {StageCount}";
            _detail.Show();
        }
        _progress.QueueRedraw();
    }

    public void SetResourceProgress(float fraction)
    {
        if (_hidden || IsQueuedForDeletion() || _cancelButton is { Disabled: true } || !float.IsFinite(fraction)) return;
        _stage = 0;
        _resourceFraction = Mathf.Clamp(fraction, 0f, 1f);
        RefreshResourceProgress();
    }

    private void RefreshResourceProgress()
    {
        if (!IsInstanceValid(_detail) || _resourceFraction is not { } fraction) return;
        var prefix = string.IsNullOrWhiteSpace(_detailText) ? "" : _detailText + " · ";
        _detail.Text = $"{prefix}{Mathf.FloorToInt(fraction * 100f)} %";
        _detail.Show();
        _progress.QueueRedraw();
    }

    private void CancelOnce()
    {
        if (_hidden || IsQueuedForDeletion() || _cancel is not { } cancel) return;
        FinishPhotoPreload(cancelled: true);
        cancel();
    }

    internal void FinishPhotoPreload(bool cancelled = false)
    {
        _cancel = null;
        _cancelPointerPressed = false;
        if (_cancelButton is { } button)
        {
            button.Disabled = true;
            if (!cancelled)
            {
                _panel.CustomMinimumSize = new Vector2(0, _panel.Size.Y);
                button.Hide();
            }
        }
        _stage = 0;
        _resourceFraction = null;
        _detail.Text = cancelled ? "Отменяем переход…" : "Входим в снимок…";
        _detail.Show();
        _progress.QueueRedraw();
    }

    public override void _ExitTree()
    {
        ReleaseForestWind();
        _hidden = true;
        _cancel = null;
        _cancelPointerPressed = false;
    }

    public new void Hide()
    {
        if (_hidden) return;
        _hidden = true;
        _cancel = null;
        _cancelPointerPressed = false;
        SetProcessInput(false);
        SetProcessUnhandledInput(false);
        // The physical exit queues the print just after Hide, in the same
        // callback. Keep the spread up until that callback has unwound.
        if (_returnSpread && IsInsideTree())
        {
            Callable.From(FinishWaterCut).CallDeferred();
            return;
        }
        FinishHide();
    }

    private void FinishWaterCut()
    {
        if (!IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
        try
        {
            if (GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player
                && !player.IsQueuedForDeletion())
                player.PresentPendingWaterPrint();
        }
        finally { FinishHide(); }
    }

    private void FinishHide()
    {
        if (GodotObject.IsInstanceValid(_screen)) _screen.Hide();
        QueueFree();
    }

    internal void HoldForestWind(AmbientAudioDirector ambience)
    {
        if (_hidden || IsQueuedForDeletion()) return;
        _forestWind = ambience;
        ambience.SetForestHush(true);
    }

    private void ReleaseForestWind()
    {
        if (_forestWind is { } wind && IsInstanceValid(wind) && wind.IsInsideTree())
            wind.SetForestHush(false);
        _forestWind = null;
    }

    internal void ShowReturnSpread(Texture2D? forest)
    {
        if (forest is null || _entryPhoto is not { } river) return;
        _returnSpread = true;
        var frame = _screen.GetNode<TextureRect>("EntryPhoto");
        frame.Texture = null;
        frame.Material = null;
        frame.Draw += () => frame.DrawRect(new Rect2(Vector2.Zero, frame.Size), new Color("261c19"));
        var shade = (GradientTexture2D)_screen.GetNode<TextureRect>("PhotoShade").Texture;
        shade.Gradient.SetOffset(0, .63f);
        shade.Gradient.SetColor(0, shade.Gradient.GetColor(1) with { A = 0f });
        shade.Gradient.SetOffset(1, .91f);

        // The same loose print and mounted photograph that will land in the player's hands.
        var paper = ResourceLoader.Exists(JournalUi.LeafStock) ? ResourceLoader.Load<Texture2D>(JournalUi.LeafStock) : null;
        var light = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type canvas_item;
            uniform float daylight;
            void fragment() {
                float x = SCREEN_UV.x + 0.43 * SCREEN_UV.y - daylight * 1.05;
                float sun = smoothstep(-0.49, -0.29, x) * (1.0 - smoothstep(0.06, 0.30, x));
                vec3 tint = mix(vec3(0.72, 0.76, 0.83), vec3(1.05, 1.01, 0.93), sun);
                COLOR.rgb *= mix(vec3(1.0), tint, smoothstep(0.0, 0.45, daylight));
            }
            """ } };
        // The spine starts outside the viewport. Cull by the entire cover, not the pivot.
        var book = new Node2D { Material = light };
        frame.AddChild(book);
        var cover = new Rect2(-820, -528, 1632, 1056);
        RenderingServer.CanvasItemSetCustomRect(book.GetCanvasItem(), true, cover);
        var mounted = new Rect2(100, -200, 600, 400);
        book.Draw += () =>
        {
            book.DrawRect(cover, new Color("511d27"));
            book.DrawRect(new Rect2(-809, -516, 1610, 1032), new Color("a97d4b"), false, 2);
            JournalUi.DrawAlbumLeaf(book, new Rect2(-797, -505, 777, 1010), paper);
            JournalUi.DrawAlbumLeaf(book, new Rect2(20, -505, 777, 1010), paper, right: true);
            book.DrawRect(new Rect2(-15, -505, 6, 1010), new Color("793942"));
            book.DrawTextureRect(river, mounted, false);
            JournalUi.DrawAlbumMount(book, mounted, 17, loose: false);
            var size = forest.GetSize() * Mathf.Min(554f / forest.GetWidth(), 380f / forest.GetHeight());
            var loose = new Rect2(-size * .5f, size);
            book.DrawSetTransform(new Vector2(-408, 9), -.052f);
            book.DrawTextureRect(forest, loose, false);
            JournalUi.DrawAlbumMount(book, loose, 22, loose: true);
        };
        float progress = _accessibility.ReducedMotion ? 1f : 0f;
        void Compose()
        {
            var start = Mathf.Clamp(frame.Size.X / mounted.Size.X, frame.Size.Y / mounted.Size.Y,
                1.18f * frame.Size.Y / mounted.Size.Y);
            var end = Mathf.Min(frame.Size.X / 1680f, frame.Size.Y / 930f);
            var pull = Mathf.SmoothStep(0f, .82f, progress);
            book.Scale = Vector2.One * Mathf.Lerp(start, end, pull);
            book.Rotation = -.036f * pull;
            var centre = frame.Size * new Vector2(.5f, Mathf.Lerp(.33f, .426f, pull));
            book.Position = centre - mounted.GetCenter().Rotated(book.Rotation) * (book.Scale.X - end * pull);
            ReturnPrintPose = (book.Transform * mounted.GetCenter(), book.Transform.X * mounted.Size.X);
            light.SetShaderParameter("daylight", progress);
        }
        frame.Resized += Compose;
        Compose();
        if (!_accessibility.ReducedMotion)
            CreateTween().TweenMethod(Callable.From<float>(u => { progress = u; Compose(); }), 0f, 1f, 16d);
    }

    internal void ShowHouseWindow(System.Text.Json.JsonElement originAudio)
    {
        if (GetTree().GetFirstNodeInGroup("ambient_audio") is AmbientAudioDirector ambience)
            ambience.LeadHouseWind(this, originAudio);
        if (_accessibility.ReducedMotion) return;
        // Move across P-HOUSE to the lit sash the player stood beside before entering.
        // Keep the original framing of the photograph on the first frame at any aspect.
        var frame = _screen.GetNode<TextureRect>("EntryPhoto");
        frame.StretchMode = TextureRect.StretchModeEnum.Scale;
        var dusk = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type canvas_item;
            uniform float time_home;
            void fragment() {
                float aspect = SCREEN_PIXEL_SIZE.y * TEXTURE_PIXEL_SIZE.x / (SCREEN_PIXEL_SIZE.x * TEXTURE_PIXEL_SIZE.y);
                vec2 page = min(vec2(1.0), vec2(aspect, 1.0/aspect));
                vec2 sash = vec2(.822, .438);
                vec2 crop = page / clamp(page.y / .256, 1.0, 2.91);
                vec2 start = .5 + (UV - .5) * page;
                vec2 finish = clamp(sash - vec2(.5,.645) * crop, vec2(0.), 1.0 - crop) + UV * crop;
                vec2 p = mix(start, finish, smoothstep(0.0, .87, time_home));
                vec3 print_color = texture(TEXTURE, p).rgb;
                float evening = smoothstep(.3, 1.0, time_home);
                vec3 colour = print_color * mix(vec3(1.), vec3(.38,.60,.83), evening);
                vec2 glass = abs(p - sash) / vec2(.037, .091);
                float panes = 1.0 - smoothstep(.92, 1.1, max(glass.x, glass.y));
                float light = panes * (1.0 - smoothstep(.33, .65, print_color.r)) * (1.0 - smoothstep(.47, .52, p.y));
                colour += vec3(.29,.145,.045) * (.44 + 1.6 * print_color.r) * light * smoothstep(.63,.98,time_home);
                // Clear the middle first so the two differently sized sashes never hang over each other.
                float exposed = (1.0 - COLOR.a) * 1.22 - length((UV - .5) * vec2(1.48,1.0));
                COLOR = vec4(colour, 1.0 - smoothstep(0.0,.22,exposed));
            }
            """ } };
        frame.Material = dusk;
        var shade = _screen.GetNode<Control>("PhotoShade");
        var close = CreateTween();
        close.TweenMethod(Callable.From<float>(u => dusk.SetShaderParameter("time_home", u)), 0f, 1f, 15d);
        close.Parallel().TweenProperty(shade, "modulate:a", .48f, 12d);
    }

    internal void RevealWorld(bool matchedPrint)
    {
        ReleaseForestWind();
        if (_hidden || IsQueuedForDeletion()) return;
        // Cut on the book opening. A dissolve superimposes two differently sized albums.
        if (_returnSpread || _entryPhoto is null || _accessibility.ReducedMotion || !IsInsideTree())
        {
            Hide();
            return;
        }
        // The player already has control. Keep the last exposure below any new modal.
        SetProcessInput(false);
        SetProcessUnhandledInput(false);
        _screen.MouseFilter = Control.MouseFilterEnum.Ignore;
        _panel.Hide();
        Layer = 17;
        var reveal = CreateTween();
        if (matchedPrint)
        {
            // Lift the reading shade before the ink clears so the faces are visible.
            reveal.TweenProperty(_screen.GetNode<Control>("PhotoShade"), "modulate:a", 0f, .23);
            reveal.Parallel();
        }
        reveal.TweenProperty(_screen, "modulate:a", 0f, matchedPrint ? PrintRevealSeconds : .42).SetTrans(Tween.TransitionType.Sine);
        if (matchedPrint) reveal.TweenInterval(.7);
        reveal.TweenCallback(Callable.From(Hide));
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _accessibility = settings;
        if (_panel is null) return;

        AccessibilityPresentation.ApplyToControl(_panel, settings);
        var palette = UrmanUiTheme.Colours(settings);
        // «Проявка»: no card. High contrast keeps a solid reading plate.
        _panel.AddThemeStyleboxOverride("panel", settings.HighContrast
            ? UrmanUiTheme.For(true).GetStylebox("panel", "PanelContainer")
            : new StyleBoxEmpty());
        _title.ThemeTypeVariation = UrmanUiTheme.Heading;
        _title.AddThemeColorOverride("font_color", palette.Text);
        _detail.AddThemeColorOverride("font_color", palette.Text);
        _progress.QueueRedraw();
    }

    private double _elapsed;
    private float _pulse;

    public override void _Process(double delta)
    {
        if (_hidden || _accessibility.ReducedMotion || !IsInstanceValid(_progress)) return;
        _elapsed += delta;
        if (_elapsed < .08) return;
        _pulse = (_pulse + (float)_elapsed * 2.6f) % Mathf.Tau;
        _elapsed = 0;
        _progress.QueueRedraw();
    }

    private void DrawProgress()
    {
        var c = UrmanUiTheme.Colours(_accessibility);
        var centre = _progress.Size * .5f;
        var width = Mathf.Min(420f, _progress.Size.X);
        var left = centre.X - width * .5f;
        var track = c.Text with { A = _accessibility.HighContrast ? .46f : .23f };
        Color Active(float phase) => c.Focus with
        {
            A = _accessibility.ReducedMotion ? 1f : .8f + .2f * Mathf.Cos(_pulse - phase)
        };
        // Only a loader-reported fraction fills a continuous bar. Village
        // stages have unequal costs and report their start, not completion.
        if (_stage > 0)
        {
            var gap = Mathf.Min(8f, width / (2 * StageCount));
            var span = (width + gap) / StageCount;
            for (var i = 1; i <= StageCount; i++)
            {
                var height = i == _stage ? 8f : 4f;
                var colour = i == _stage ? Active(0) : i < _stage ? c.Text : track;
                _progress.DrawRect(new Rect2(left + (i - 1) * span, centre.Y - height * .5f, span - gap, height), colour);
            }
        }
        else if (_resourceFraction is { } fraction)
        {
            _progress.DrawRect(new Rect2(left, centre.Y - 2, width, 4), track);
            _progress.DrawRect(new Rect2(left, centre.Y - 2, width * fraction, 4), c.Text);
            _progress.DrawCircle(new Vector2(left + width * fraction, centre.Y), 5, Active(0), true, -1, true);
        }
        else
        {
            for (var i = -1; i <= 1; i++)
                _progress.DrawCircle(centre + Vector2.Right * (i * 18), 4, Active(i * 2f), true, -1, true);
        }
    }

    private void BuildScreen()
    {
        _screen = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
        _screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_screen);

        if (_entryPhoto is { } photo)
        {
            _screen.AddChild(new TextureRect
            {
                Name = "EntryPhoto", Texture = photo, AnchorRight = 1f, AnchorBottom = 1f,
                // Highlights clear first. The ink in the trees and figures lingers over the scene.
                Material = new ShaderMaterial { Shader = new Shader { Code = """
                    shader_type canvas_item;
                    void fragment() {
                        float light = dot(COLOR.rgb, vec3(0.27, 0.65, 0.08));
                        float edge = COLOR.a * 1.65;
                        COLOR.a = 1.0 - smoothstep(edge - 0.65, edge, light);
                    }
                    """ } },
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = Control.MouseFilterEnum.Ignore
            });
            var fade = new Gradient();
            fade.SetColor(0, new Color(.024f, .025f, .03f, .12f));
            fade.SetColor(1, new Color(.024f, .025f, .03f, .94f));
            fade.SetOffset(0, .28f);
            fade.SetOffset(1, .87f);
            _screen.AddChild(new TextureRect
            {
                Name = "PhotoShade", AnchorRight = 1f, AnchorBottom = 1f,
                Texture = new GradientTexture2D { Gradient = fade, Width = 4, Height = 512, FillTo = Vector2.Down },
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                MouseFilter = Control.MouseFilterEnum.Ignore
            });
        }
        else
        {
            var shade = new ColorRect { Color = new Color(.024f, .025f, .03f), MouseFilter = Control.MouseFilterEnum.Ignore };
            shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _screen.AddChild(shade);
        }

        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 48);
        margin.AddThemeConstantOverride("margin_right", 48);
        margin.AddThemeConstantOverride("margin_top", 32);
        margin.AddThemeConstantOverride("margin_bottom", 72);
        _screen.AddChild(margin);
        var stack = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        stack.AddThemeConstantOverride("separation", UrmanUiTheme.Space.M);
        margin.AddChild(stack);

        if (_showPhotos)
        {
            // Hold one fully developed print for this transition. The wall
            // chooses afresh on the next visit. Text always has its own space.
            stack.AddChild(new PolaroidWall
            {
                Name = "LoadingPolaroids",
                Slots = new[] { new Vector3(.5f, .5f, -1f) },
                PrintWidth = 720f,
                ResponsiveLayout = true,
                MaxVisible = 1,
                Interval = double.PositiveInfinity,
                ReducedMotion = true,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore
            });
        }

        _panel = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkEnd,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        stack.AddChild(_panel);
        var content = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        content.AddThemeConstantOverride("separation", UrmanUiTheme.Space.S);
        _panel.AddChild(content);

        _title = new Label
        {
            Text = string.IsNullOrWhiteSpace(_titleText) ? "Загрузка" : _titleText,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ThemeTypeVariation = UrmanUiTheme.Heading
        };
        _title.AddThemeFontSizeOverride("font_size", 36);
        content.AddChild(_title);

        _detail = new Label
        {
            Name = "ResourceProgress",
            Text = _detailText,
            Visible = !string.IsNullOrWhiteSpace(_detailText),
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _detail.AddThemeFontSizeOverride("font_size", UrmanUiTheme.Size.WorldPrompt);
        content.AddChild(_detail);
        _progress = new Control
        {
            Name = "ProgressTrack", MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(0, 24)
        };
        _progress.Draw += DrawProgress;
        content.AddChild(_progress);
        RefreshResourceProgress();
        if (_cancel is not null)
        {
            var gamepad = (GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)?.CurrentInputDevice == "gamepad";
            var cancel = MainMenuUi.CancelHint(gamepad);
            _cancelButton = new Button
            {
                Name = "CancelTransition",
                Text = $"Отменить переход  {cancel}",
                FocusMode = Control.FocusModeEnum.All,
                MouseFilter = Control.MouseFilterEnum.Stop,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
            };
            _cancelButton.Pressed += CancelOnce;
            content.AddChild(_cancelButton);
        }
        ApplyAccessibilitySettings(_accessibility);
    }

}
