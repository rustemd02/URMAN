using Godot;

namespace Urman.Godot;

public partial class JournalUi
{
    private const string InspectionBookPath = "res://assets/models/photoworlds/family-book-v1.glb";
    private Button _bookInspectionToggle = null!;
    private Button _bookInspectionGripToggle = null!;
    private Button _photoSceneReferenceButton = null!;
    private VBoxContainer _bookInspectionPanel = null!;
    private SubViewportContainer? _bookInspectionView;
    private SubViewport? _bookInspectionViewport;
    private Camera3D? _inspectionCamera;
    private Button? _inspectionPoseButton;
    private Node3D? _bookInspectionPivot;
    private Node3D? _bookInspectionModel;
    private object? _bookInspectionSession;
    private MeshInstance3D? _bookInspectionPhotoInsert;
    private int _bookInspectionPhotoSurface = -1;
    private Material? _bookInspectionPhotoOriginalSurfaceMaterial;
    private Material? _bookInspectionPhotoAppliedMaterial;
    private string? _bookInspectionPhotoAppliedPhotoId;
    private string? _bookInspectionPhotoAppliedPageId;

    // The GLB's only AlbumInsert top face is local Y=+0.000325 with normal +Y.
    // Its exported UV rectangle is U[-.0747075006,.0747075006], V[.9502924681,1.0497075319].
    private const string InspectionGardenOverlayShader = $$"""
        shader_type spatial;
        render_mode cull_back, unshaded, depth_draw_opaque;

        {{WaterPrint.TideMark}}
        uniform sampler2D photo_front : source_color, filter_linear, repeat_disable;
        uniform vec2 photo_fit = vec2(1.0);
        varying float insert_height;
        varying float insert_normal_y;

        void vertex() {
            insert_height = VERTEX.y;
            insert_normal_y = NORMAL.y;
        }

        void fragment() {
            if (!FRONT_FACING || insert_height < 0.0003245 || insert_normal_y < 0.999) discard;

            vec2 photo_uv = (UV - vec2(-0.0747075006365776, 0.9502924680709839))
                / vec2(0.1494150012731552, 0.0994150638580322);
            photo_uv = (photo_uv - vec2(0.5)) / photo_fit + vec2(0.5);
            if (any(lessThan(photo_uv, vec2(0.0))) || any(greaterThan(photo_uv, vec2(1.0)))) discard;
            vec3 ink = texture(photo_front, photo_uv).rgb;
            if (dried) {
                float wet;
                ink = damp_paper(ink, photo_uv, wet);
            }
            ALBEDO = ink;
        }
        """;

    private void BuildBookInspection(VBoxContainer photoActions)
    {
        _bookInspectionToggle = new Button { Text = "Осмотреть книгу", Visible = false,
            ThemeTypeVariation = UrmanUiTheme.ChoiceButton };
        photoActions.AddChild(_bookInspectionToggle);
        _bookInspectionGripToggle = new Button { Text = "Нести книгу", Visible = false,
            ThemeTypeVariation = UrmanUiTheme.ChoiceButton };
        photoActions.AddChild(_bookInspectionGripToggle);
        _photoSceneReferenceButton = new Button
        {
            Text = "Сверить с местом", Visible = false,
            TooltipText = "Держать снимок перед глазами. Можно идти и осматриваться."
        };
        photoActions.AddChild(_photoSceneReferenceButton);
        _photoSceneReferenceButton.Pressed += OpenPhotoSceneReference;
        _bookInspectionPanel = new VBoxContainer
        {
            Name = "PhysicalBookInspection", Visible = false,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _photoBookPage.AddChild(_bookInspectionPanel);
        _bookInspectionToggle.Pressed += OpenBookInspection;
        _bookInspectionGripToggle.Pressed += TogglePhotoBookGrip;
    }

    private bool CanInspectBook() => _screen.Visible && _photoBookPage.Visible
        && _tabs.CurrentTab == PhotoBookTabIndex && !_notesLoadInProgress
        && _bridge is { } bridge && bridge.CanInspectReceivedPhotoBook
        && ReferenceEquals(_photoBookSession, bridge.SessionIdentity)
        && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { VehicleControlled: false }
        && GetTree().GetFirstNodeInGroup("carry_coordinator") is not CarryCoordinator { HeldItem: not null }
        && GetTree().GetFirstNodeInGroup("carry_coordinator") is not CarryCoordinator { ActionInProgress: true }
        && ResourceLoader.Exists(InspectionBookPath);

    private void RefreshBookInspection()
    {
        var confirming = _photoBookReturnSession is not null;
        var available = !confirming && CanInspectBook();
        _bookInspectionToggle.Visible = available;
        var player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        _photoSceneReferenceButton.Visible = !confirming && !_notesLoadInProgress && _screen.Visible
            && _photoBookPage.Visible && _tabs.CurrentTab == PhotoBookTabIndex
            && _photoBookSelectedId is { } photoId && _bridge is { } bridge && player is not null
            && ReferenceEquals(_photoBookSession, bridge.SessionIdentity)
            && player.CanShowPhotoSceneReference(bridge, photoId, allowJournalModal: true)
            && PhotoBookFrontTexture(photoId) is not null;
        var canPutAway = _screen.Visible && _photoBookPage.Visible
            && _tabs.CurrentTab == PhotoBookTabIndex && player?.HasPhotoBookGrip == true;
        _bookInspectionGripToggle.Visible = !confirming && canPutAway;
        _bookInspectionGripToggle.Text = "Убрать книгу";
        if (!available || _bookInspectionView is not null
            && !ReferenceEquals(_bookInspectionSession, _bridge?.SessionIdentity))
        {
            CloseBookInspection();
            return;
        }
        RefreshBookInspectionPhoto();
    }

    private async void OpenPhotoSceneReference()
    {
        if (_notesLoadInProgress || !_screen.Visible || !_photoBookPage.Visible
            || _tabs.CurrentTab != PhotoBookTabIndex || _photoBookSelectedId is not { } photoId
            || _bridge is not { } bridge || bridge.SessionIdentity is not { } session
            || !ReferenceEquals(_photoBookSession, session)
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player
            || !player.CanShowPhotoSceneReference(bridge, photoId, allowJournalModal: true)
            || PhotoBookFrontTexture(photoId) is not { } front) return;

        if (!await CloseAsync(session, _photoBookVisibilityGeneration))
        {
            if (GodotObject.IsInstanceValid(this) && IsInsideTree()) RefreshBookInspection();
            return;
        }
        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()
            || !GodotObject.IsInstanceValid(bridge) || !GodotObject.IsInstanceValid(player)) return;
        CloseBookInspection();
        player.TryShowPhotoSceneReference(bridge, session, photoId, front);
    }

    private async void TogglePhotoBookGrip()
    {
        if (!_screen.Visible || !_photoBookPage.Visible || _tabs.CurrentTab != PhotoBookTabIndex
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player) return;

        if (player.HasPhotoBookGrip)
        {
            var restoreFocus = _bookInspectionGripToggle.HasFocus();
            player.TrySetPhotoBookGrip(false);
            RefreshBookInspection();
            if (restoreFocus) FocusBookInspectionToggle();
            return;
        }

        if (!CanInspectBook() || _bridge is not { } bridge
            || bridge.SessionIdentity is not { } session) return;
        if (!player.CanPreparePhotoBookGrip())
        {
            _photoBookActionStatus.Text = "Сейчас не получается взять книгу в руки.";
            return;
        }
        if (!await CloseAsync(session, _photoBookVisibilityGeneration))
        {
            if (GodotObject.IsInstanceValid(this) && IsInsideTree()) RefreshBookInspection();
            return;
        }

        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
        CloseBookInspection();
        var carry = GetTree().GetFirstNodeInGroup("carry_coordinator") as CarryCoordinator;
        if (!IsInsideTree() || !GodotObject.IsInstanceValid(player) || !player.IsInsideTree()
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("player_controller"), player)
            || !GodotObject.IsInstanceValid(bridge)
            || !ReferenceEquals(GetTree().GetFirstNodeInGroup("runtime_bridge"), bridge)
            || !ReferenceEquals(session, bridge.SessionIdentity) || !bridge.CanInspectReceivedPhotoBook
            || player.ModalOpen || player.VehicleControlled || player.IsClimbingLadder
            || carry is { HeldItem: not null } or { ActionInProgress: true }) return;
        player.TrySetPhotoBookGrip(true, session);
    }

    private void OpenBookInspection()
    {
        if (!CanInspectBook() || _bookInspectionView is not null) return;
        _bookInspectionOpenPose = false;
        var bookScene = ResourceLoader.Load<PackedScene>(InspectionBookPath);
        if (bookScene is null)
        {
            _photoBookActionStatus.Text = "Не удалось открыть книгу для осмотра.";
            return;
        }
        _bookInspectionSession = _bridge!.SessionIdentity;
        var controls = new HFlowContainer
        {
            Name = "InspectionControls", Alignment = FlowContainer.AlignmentMode.Center
        };
        controls.AddThemeConstantOverride("h_separation", 26);
        Button Action(string text, System.Action action)
        {
            var button = new Button
            {
                Text = text, ThemeTypeVariation = UrmanUiTheme.ChoiceButton,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand, CustomMinimumSize = new Vector2(0, 52)
            };
            button.AddThemeFontOverride("font", UrmanUiTheme.BodyBoldFont);
            button.AddThemeFontSizeOverride("font_size", 25);
            button.AddThemeColorOverride("font_color", new Color("f5e8ce"));
            button.Pressed += () => { if (CanInspectBook()) action(); else CloseBookInspection(); };
            button.GuiInput += input =>
            {
                if (!input.IsPressed() || input.IsAction("journal") || input.IsAction("map")
                    || input.IsAction("inventory")) return;
                if (input.IsAction("ui_page_up") || input is InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder })
                    RotateBookInspection(-13);
                else if (input.IsAction("ui_page_down") || input is InputEventJoypadButton { ButtonIndex: JoyButton.RightShoulder })
                    RotateBookInspection(13);
                else return;
                button.AcceptEvent();
            };
            controls.AddChild(button);
            return button;
        }
        var back = Action("К альбому", ReturnFromBookInspection);
        _inspectionPoseButton = Action("Раскрыть", () => SetBookInspectionPose(!_bookInspectionOpenPose));
        if (FindPlayer() is { IsClimbingLadder: false, SessionTransitionActive: false } player)
            Action(player.HasPhotoBookGrip ? "Убрать книгу" : "Взять в руки", () =>
            {
                ReturnFromBookInspection();
                TogglePhotoBookGrip();
            });
        _bookInspectionPanel.AddChild(controls);
        AccessibilityPresentation.ApplyToControl(controls, _accessibility);
        _bookInspectionView = new SubViewportContainer
        {
            Name = "InspectionBook", Stretch = true, CustomMinimumSize = new(0, 240),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.Drag
        };
        _bookInspectionPanel.AddChild(_bookInspectionView);
        var viewport = new SubViewport
        {
            Size = new(800, 480), OwnWorld3D = true, TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once
        };
        _bookInspectionViewport = viewport;
        _bookInspectionView.AddChild(viewport);
        _bookInspectionView.Resized += () => viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        _bookInspectionView.GuiInput += input =>
        {
            if (input is InputEventMouseMotion motion && motion.ButtonMask.HasFlag(MouseButtonMask.Left))
                RotateBookInspection(motion.Relative.X * .16f);
        };
        var world = new Node3D { Name = "InspectionWorld" };
        viewport.AddChild(world);
        world.AddChild(new WorldEnvironment { Environment = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Color,
            BackgroundColor = new Color("242022"),
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("ebe5db"), AmbientLightEnergy = 1.05f
        } });
        world.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new(-55, -30, 0), LightColor = new Color("fff1dc"), LightEnergy = 1.1f
        });
        var from = new Vector3(0, .70f, .42f);
        var target = new Vector3(0, 0, .020f);
        _inspectionCamera = new Camera3D
        {
            Current = true, Near = .01f, Far = 5,
            Transform = new Transform3D(Basis.LookingAt(target - from, Vector3.Up), from)
        };
        world.AddChild(_inspectionCamera);
        _bookInspectionPivot = new Node3D { Name = "BookPivot" };
        _bookInspectionModel = bookScene.Instantiate<Node3D>();
        PainterlyMaterialLibrary.DressFamilyBookCover(_bookInspectionModel);
        _bookInspectionPivot.AddChild(_bookInspectionModel);
        // This is a separate visual world: never borrow the table prop or player
        // skeleton, and never add progress, interaction, collision or carry owners.
        foreach (var animation in _bookInspectionPivot.FindChildren("*", nameof(AnimationPlayer), true, false).OfType<AnimationPlayer>())
        { animation.Autoplay = ""; animation.Stop(); }
        world.AddChild(_bookInspectionPivot);
        _photoBookAlbumSplit.Hide();
        _bookInspectionPanel.Show();
        var mounted = _photoBookProjection.Any(photo => photo.PhotoId == _photoBookSelectedId
            && photo.Mounted && !string.IsNullOrEmpty(photo.PageId));
        SetBookInspectionPose(mounted);
        RefreshCloseHint();
        back.GrabFocus();
    }

    private void ReturnFromBookInspection()
    {
        CloseBookInspection();
        FocusBookInspectionToggle();
    }

    private void FocusBookInspectionToggle()
    {
        if (_bookInspectionToggle.IsVisibleInTree()) _bookInspectionToggle.GrabFocus();
        else FocusPhotoBookPage();
    }

    private void RefreshBookInspectionPhoto()
    {
        var selected = _photoBookProjection.FirstOrDefault(photo =>
            StringComparer.Ordinal.Equals(photo.PhotoId, _photoBookSelectedId));
        if (_bookInspectionView is null || _bookInspectionModel is null
            || !_bookInspectionOpenPose || !CanInspectBook()
            || !ReferenceEquals(_bookInspectionSession, _bridge?.SessionIdentity)
            || selected is null
            || string.IsNullOrWhiteSpace(selected.PageId)
            || !selected.Mounted)
        {
            ClearBookInspectionPhotoOverride();
            return;
        }

        // The selected projection is acquired-only, and its PageId comes from
        // the validated catalog. Mounted verifies that exact page before the
        // existing front-only resolver feeds the physical insert.
        var frontTexture = PhotoBookFrontTexture(_bridge, selected.PhotoId);
        if (frontTexture is null)
        {
            ClearBookInspectionPhotoOverride();
            return;
        }

        if (_bookInspectionPhotoInsert is { } currentInsert
            && GodotObject.IsInstanceValid(currentInsert)
            && _bookInspectionPhotoAppliedMaterial is { } currentMaterial
            && _bookInspectionPhotoSurface >= 0
            && StringComparer.Ordinal.Equals(_bookInspectionPhotoAppliedPhotoId, selected.PhotoId)
            && StringComparer.Ordinal.Equals(_bookInspectionPhotoAppliedPageId, selected.PageId)
            && ReferenceEquals(currentInsert.GetSurfaceOverrideMaterial(_bookInspectionPhotoSurface), currentMaterial))
        {
            RefreshBookInspectionPhotoCaption(selected.Title);
            return;
        }

        ClearBookInspectionPhotoOverride();
        var insert = _bookInspectionModel.FindChildren("AlbumInsert", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().FirstOrDefault();
        if (insert?.Mesh is not { } mesh || mesh.GetSurfaceCount() != 1) return;

        const int surface = 0;
        var previousOverride = insert.GetSurfaceOverrideMaterial(surface);
        var sourceMaterial = previousOverride ?? mesh.SurfaceGetMaterial(surface);
        if (sourceMaterial is null || sourceMaterial.NextPass is not null
            || sourceMaterial.Duplicate() is not Material isolatedMaterial) return;

        var overlay = new ShaderMaterial
        {
            Shader = new Shader { Code = InspectionGardenOverlayShader }
        };
        overlay.SetShaderParameter("photo_front", frontTexture);
        if (selected.HasTideMark) overlay.SetShaderParameter("dried", true);
        if (selected.PhotoId == "S-NOW")
        {
            const float insertAspect = .1494150013f / .0994150639f;
            var aspect = (float)frontTexture.GetWidth() / frontTexture.GetHeight();
            overlay.SetShaderParameter("photo_fit", aspect >= insertAspect
                ? new Vector2(1f, insertAspect / aspect) : new Vector2(aspect / insertAspect, 1f));
        }
        isolatedMaterial.NextPass = overlay;
        insert.SetSurfaceOverrideMaterial(surface, isolatedMaterial);
        _bookInspectionPhotoInsert = insert;
        _bookInspectionPhotoSurface = surface;
        _bookInspectionPhotoOriginalSurfaceMaterial = previousOverride;
        _bookInspectionPhotoAppliedMaterial = isolatedMaterial;
        _bookInspectionPhotoAppliedPhotoId = selected.PhotoId;
        _bookInspectionPhotoAppliedPageId = selected.PageId;
        RefreshBookInspectionPhotoCaption(selected.Title);
        if (_bookInspectionViewport is not null)
            _bookInspectionViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private void ClearBookInspectionPhotoOverride()
    {
        ClearBookInspectionPhotoCaption();
        if (_bookInspectionPhotoInsert is { } insert
            && GodotObject.IsInstanceValid(insert)
            && _bookInspectionPhotoSurface >= 0
            && insert.Mesh is { } mesh
            && _bookInspectionPhotoSurface < mesh.GetSurfaceCount())
        {
            insert.SetSurfaceOverrideMaterial(_bookInspectionPhotoSurface, _bookInspectionPhotoOriginalSurfaceMaterial);
            if (_bookInspectionViewport is not null)
                _bookInspectionViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        }
        _bookInspectionPhotoInsert = null;
        _bookInspectionPhotoSurface = -1;
        _bookInspectionPhotoOriginalSurfaceMaterial = null;
        _bookInspectionPhotoAppliedMaterial = null;
        _bookInspectionPhotoAppliedPhotoId = null;
        _bookInspectionPhotoAppliedPageId = null;
    }

    private void SetBookInspectionPose(bool open)
    {
        if (_bookInspectionModel is not { } model) return;
        // Explicit still poses also respect reduced motion. No story page or
        // photo state changes when the player examines the book's construction.
        var clip = open ? "open" : "close";
        foreach (var player in model.FindChildren("*", nameof(AnimationPlayer), true, false).OfType<AnimationPlayer>())
        {
            if (!player.HasAnimation(clip)) continue;
            player.Play(clip);
            player.Seek(player.GetAnimation(clip).Length, update: true);
            player.Pause();
        }
        if (_bookInspectionOpenPose != open) UiFoley.Play(_foley, open ? "prints" : "book_close");
        _bookInspectionOpenPose = open;
        if (_inspectionPoseButton is not null) _inspectionPoseButton.Text = open ? "К обложке" : "Раскрыть";
        // The GLB is centred on the closed cover. In the spread its hinge
        // at X = -0.1125 m becomes the centre of rotation. Keep the chosen yaw.
        model.Position = new Vector3(open ? .1125f : 0f, 0, 0);
        if (_inspectionCamera is { } camera) camera.Fov = open ? 32 : 26;
        RefreshBookInspectionPhoto();
        if (_bookInspectionViewport is not null) _bookInspectionViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private void RotateBookInspection(float degrees)
    {
        if (_bookInspectionPivot is { } pivot)
            pivot.RotationDegrees = new Vector3(0, Mathf.Clamp(pivot.RotationDegrees.Y + degrees, -26, 26), 0);
        if (_bookInspectionViewport is not null) _bookInspectionViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private void CloseBookInspection()
    {
        if (_bookInspectionView is null) return;
        ClearBookInspectionPhotoOverride();
        if (GodotObject.IsInstanceValid(_bookInspectionPanel))
        {
            foreach (var child in _bookInspectionPanel.GetChildren())
            { _bookInspectionPanel.RemoveChild(child); child.QueueFree(); }
            _bookInspectionPanel.Visible = false;
        }
        _bookInspectionView = null;
        _bookInspectionViewport = null;
        _inspectionPoseButton = null;
        _inspectionCamera = null;
        _bookInspectionPivot = _bookInspectionModel = null;
        _bookInspectionSession = null;
        _bookInspectionOpenPose = false;
        if (GodotObject.IsInstanceValid(_photoBookAlbumSplit) && _photoBookImageReaderHeader?.Visible != true)
            _photoBookAlbumSplit.Show();
        if (IsInsideTree() && _screen.Visible) RefreshCloseHint();
    }
}
