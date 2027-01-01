using Godot;

namespace Urman.Godot;

public partial class FirstPersonController
{
    private const string PhotoBookGripBookPath = "res://assets/models/photoworlds/family-book-v1.glb";

    private Node3D? _photoBookGripAnchor;
    private object? _photoBookGripSession;
    private bool _photoBookGripRequested;
    private object? _waterReturnSession;

    internal bool HasPhotoBookGrip => _photoBookGripRequested;
    internal bool ShowingPhotoBookGripModel => _photoBookGripAnchor is { } anchor
        && GodotObject.IsInstanceValid(anchor) && !anchor.IsQueuedForDeletion()
        && anchor.Visible && anchor.IsVisibleInTree();
    internal bool ShowingWaterReturn => _waterReturnSession is not null && _photoBookGripAnchor is not null;

    internal bool CanShowPhotoSceneReference(RuntimeBridge bridge, string photoId, bool allowJournalModal) =>
        PhotoSceneReference.CanShow(this, bridge, photoId, allowJournalModal);

    internal bool TryShowPhotoSceneReference(RuntimeBridge bridge, object session, string photoId, Texture2D front,
        bool loosePrint = false)
    {
        if (!ReferenceEquals(session, bridge.SessionIdentity)
            || !CanShowPhotoSceneReference(bridge, photoId, allowJournalModal: false)) return false;
        foreach (var previous in GetChildren().OfType<PhotoSceneReference>()) previous.Dismiss();
        var reference = new PhotoSceneReference();
        reference.Prepare(this, bridge, session, photoId, front, loosePrint);
        AddChild(reference);
        if (_photoBookGripRequested) RefreshPhotoBookGripPresentation(bridge);
        return true;
    }

    // Called by the album before its ordinary close completes, so invalid/missing
    // models can refuse without dismissing the journal. It creates and frees only
    // temporary imported instances; no player state or scene is changed.
    internal bool CanPreparePhotoBookGrip()
    {
        if (!CanRequestPhotoBookGrip(allowJournalModal: true)
            || !TryCreatePhotoBookGripModels(out var book, out var hands)) return false;
        book.Free();
        hands.Free();
        return true;
    }

    internal bool TrySetPhotoBookGrip(bool requested, object? expectedSession = null)
    {
        if (!requested)
        {
            ClearPhotoBookGrip();
            return true;
        }

        if (!CanRequestPhotoBookGrip(allowJournalModal: false)
            || GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge bridge
            || bridge.SessionIdentity is not { } session
            || expectedSession is not null && !ReferenceEquals(expectedSession, session)) return false;

        if (_photoBookGripRequested && _photoBookGripAnchor is { } current
            && GodotObject.IsInstanceValid(current)
            && ReferenceEquals(session, _photoBookGripSession)) return true;

        ClearPhotoBookGrip();
        if (!TryCreatePhotoBookGripModels(out var book, out var hands)) return false;
        GetNodeOrNull<PhotoSceneReference>("PhotoSceneReference")?.Dismiss();

        // The inspection camera looks from (-.10,.38,.26) to (-.10,.015,0):
        // about .46 m away and 54.6° down. Preserve its world-upright book pose,
        // then move it .10 m lower and .05 m toward the player for a lower view.
        var anchor = new Node3D
        {
            Name = "RequestedClosedPhotoBookGrip",
            Position = new Vector3(0, -.11f, -.41f),
            Rotation = new Vector3(Mathf.Atan2(.365f, .26f), 0, 0)
        };
        anchor.AddChild(book);
        anchor.AddChild(hands);
        _camera.AddChild(anchor);
        ApplyPhotoBookGripStaticPose(book, "close");
        ApplyPhotoBookGripStaticPose(hands, "hold_closed");
        _photoBookGripAnchor = anchor;
        _photoBookGripSession = session;
        _photoBookGripRequested = true;
        RefreshPhotoBookGripPresentation(bridge);
        return true;
    }

    private bool CanRequestPhotoBookGrip(bool allowJournalModal)
    {
        if (_sessionTransition || (!allowJournalModal && ModalOpen) || VehicleControlled
            || IsClimbingLadder || _camera is null || !GodotObject.IsInstanceValid(_camera)) return false;
        if (GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge bridge
            || !bridge.CanInspectReceivedPhotoBook || bridge.SessionIdentity is null) return false;

        RefreshCarryCoordinator();
        return _carryCoordinator is not { HeldItem: not null }
            && _carryCoordinator is not { ActionInProgress: true };
    }

    private static bool TryCreatePhotoBookGripModels(out Node3D book, out Node3D hands, bool opened = false)
    {
        book = null!;
        hands = null!;
        if (!ResourceLoader.Exists(PhotoBookGripBookPath)) return false;
        var bookScene = ResourceLoader.Load<PackedScene>(PhotoBookGripBookPath);
        if (bookScene is null) return false;

        var bookNode = bookScene.Instantiate();
        if (bookNode is not Node3D bookModel)
        {
            bookNode?.Free();
            return false;
        }
        PainterlyMaterialLibrary.DressFamilyBookCover(bookModel);
        var handsModel = PhotoBookHands.Create();

        if (!PreparePhotoBookGripAnimation(bookModel, opened ? "open" : "close")
            || !PreparePhotoBookGripAnimation(handsModel, opened ? "hold_open" : "hold_closed")
            || ContainsPhotoBookGripCollider(bookModel)
            || ContainsPhotoBookGripCollider(handsModel)
            || !FindPhotoBookGripGeometry(bookModel).Any()
            || !FindPhotoBookGripGeometry(handsModel).Any())
        {
            bookModel.Free();
            handsModel.Free();
            return false;
        }

        foreach (var geometry in FindPhotoBookGripGeometry(bookModel)
                     .Concat(FindPhotoBookGripGeometry(handsModel)))
            geometry.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

        book = bookModel;
        hands = handsModel;
        return true;
    }

    private static IEnumerable<GeometryInstance3D> FindPhotoBookGripGeometry(Node3D model) =>
        new[] { model }.OfType<GeometryInstance3D>()
            .Concat(model.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>());

    private static bool PreparePhotoBookGripAnimation(Node3D model, string clip)
    {
        var players = model.FindChildren("*", nameof(AnimationPlayer), true, false)
            .OfType<AnimationPlayer>().ToArray();
        if (!players.Any(player => player.HasAnimation(clip))) return false;
        foreach (var player in players)
        {
            player.Autoplay = "";
            player.Stop();
        }
        return true;
    }

    private static void ApplyPhotoBookGripStaticPose(Node3D model, string clip)
    {
        foreach (var player in model.FindChildren("*", nameof(AnimationPlayer), true, false)
                     .OfType<AnimationPlayer>())
        {
            if (!player.HasAnimation(clip)) continue;
            player.Play(clip);
            player.Seek(player.GetAnimation(clip).Length, update: true);
            player.Pause();
        }
    }

    private static bool ContainsPhotoBookGripCollider(Node3D model) => model is CollisionObject3D
        || model.FindChildren("*", nameof(CollisionObject3D), true, false).OfType<CollisionObject3D>().Any();

    private void RefreshPhotoBookGrip()
    {
        if (_waterReturnSession is not null) RefreshWaterPrintReturn();
        if (!_photoBookGripRequested) return;
        var bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
        if (_sessionTransition || bridge is null || bridge.SessionIdentity is not { } session
            || !ReferenceEquals(_photoBookGripSession, session) || !bridge.CanInspectReceivedPhotoBook)
        {
            ClearPhotoBookGrip();
            return;
        }

        RefreshPhotoBookGripPresentation(bridge);
    }

    // Both the physical exit and the book can finish the first visit. The
    // latter still has the journal up until its post-return save completes.
    internal void QueueWaterPrintReturn(object session) => _waterReturnSession = session;

    internal void PresentPendingWaterPrint()
    {
        if (_waterReturnSession is not null && _photoBookGripAnchor is null && !ModalOpen)
            RefreshWaterPrintReturn();
    }

    private void RefreshWaterPrintReturn()
    {
        if (GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge bridge
            || !ReferenceEquals(bridge.SessionIdentity, _waterReturnSession) || _sessionTransition)
        {
            ClearPhotoBookGrip();
            return;
        }
        if (ModalOpen && _photoBookGripAnchor is null) return;
        if (!CanRequestPhotoBookGrip(allowJournalModal: false) || !_camera.Current)
        {
            ClearPhotoBookGrip();
            return;
        }
        if (_photoBookGripAnchor is not null) return;

        _waterReturnSession = null;
        var photos = bridge.PhotoBookPhotos();
        if (!photos.Any(photo => photo.PhotoId == "P-WATER" && photo.Mounted)
            || !TryCreatePhotoBookGripModels(out var book, out var hands, opened: true)) return;
        var insert = book.FindChildren("AlbumInsert", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().FirstOrDefault();
        if (insert is null || WaterPrint.Create(returning: true) is not { } print)
        {
            book.Free();
            hands.Free();
            return;
        }
        print.Position = new(0, .00065f, 0);
        print.RotationDegrees = new(-90f, 0, 0);
        insert.AddChild(print);
        if (photos.Any(photo => photo.PhotoId == "P-FOREST" && photo.Mounted)
            && (bridge.DevelopForestFieldPrint() ?? JournalUi.PhotoBookFrontTexture("P-FOREST")) is { } forest
            && book.FindChild("FrontCover_InnerEndpaper", owned: false) is MeshInstance3D endpaper)
        {
            // The cover opens through 180°. Put a loose print on its inside
            // face and leave the wider bottom margin of the player's 16:9 shot.
            var stock = new MeshInstance3D
            {
                Name = "ForestPrintStock", Mesh = insert.Mesh, Position = new(0, -.00055f, -.004f),
                RotationDegrees = new(0, 3f, 180f),
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new("fff6df"), Roughness = .8f },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            const float width = .141f;
            var height = Mathf.Min(.091f, width * forest.GetHeight() / forest.GetWidth());
            stock.AddChild(new MeshInstance3D
            {
                Name = "ForestExposure", Position = new(0, .00055f, (height - .091f) * .5f),
                RotationDegrees = new(-90f, 0, 0), Mesh = new QuadMesh { Size = new(width, height) },
                MaterialOverride = new StandardMaterial3D { AlbedoTexture = forest, Roughness = .82f },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            endpaper.AddChild(stock);
        }
        var raised = new Vector3(.052f, -.052f, -.243f);
        var lowered = new Vector3(.092f, -.435f, -.298f);
        var anchor = new Node3D
        {
            Name = "FirstWaterReturn",
            Position = ReducedMotion ? raised : lowered,
            RotationDegrees = ReducedMotion ? new(67f, -1f, 2f) : new(61f, -5f, -4f)
        };
        anchor.AddChild(book);
        anchor.AddChild(hands);
        _camera.AddChild(anchor);
        ApplyPhotoBookGripStaticPose(book, "open");
        ApplyPhotoBookGripStaticPose(hands, "hold_open");
        var restingRotation = anchor.Quaternion;
        var matchSpread = false;
        if (!ReducedMotion && print.Mesh is QuadMesh image
            && GetTree().GetFirstNodeInGroup("photo_exposure") is LoadingScreenUi spread)
        {
            // Match the projected centre, width and roll of the river print
            // before letting the hands tip the page towards the winter sky.
            var (center, span) = spread.ReturnPrintPose;
            var width = span.Length();
            if (width > 1f)
            {
                var focal = _camera.GetCameraProjection().X.X * _camera.GetViewport().GetVisibleRect().Size.X * .5f;
                var depth = Mathf.Max(_camera.Near + .05f, focal * image.Size.X * print.GlobalBasis.X.Length() / width);
                var localPage = anchor.GlobalBasis.Inverse() * print.GlobalBasis;
                anchor.Basis = new Basis(Vector3.Back, -span.Angle()) * localPage.Orthonormalized().Inverse();
                anchor.GlobalPosition += _camera.ProjectPosition(center, depth) - print.GlobalPosition;
                matchSpread = true;
            }
        }
        // A brief, non-blocking look. Never change the carry state or make
        // the player put the book down before interacting with the bank.
        _photoBookGripAnchor = anchor;
        _waterReturnSession = bridge.SessionIdentity;
        RefreshReticleVisibility();
        if (UiFoley.PlayWorld(anchor, print.GlobalPosition, "album_open", -16f, 3f, .8f) is { } rustle)
            rustle.MaxDb = -13f;
        var tween = anchor.CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        if (!ReducedMotion)
        {
            tween.TweenProperty(anchor, "position", raised, .46);
            if (matchSpread) tween.Parallel().TweenProperty(anchor, "quaternion", restingRotation, .46);
        }
        // The wet print is already visible on the first frame with reduced motion.
        tween.TweenCallback(Callable.From(() =>
        {
            if (!ModalOpen && ReferenceEquals(_photoBookGripAnchor, anchor))
                UiFoley.PlayTitlePhrase(anchor, "RiverPrintReturn", 1.35f, -21f, end: 5.78, sample: "river_memory");
        }));
        if (!ReducedMotion && print.MaterialOverride is ShaderMaterial paper)
        {
            paper.SetShaderParameter("spread", 0f);
            tween.TweenProperty(paper, "shader_parameter/spread", 1f, 1.9).SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.Parallel().TweenProperty(anchor, "rotation_degrees", new Vector3(67f, -1f, 2f), 1.9);
        }
        else tween.TweenInterval(1.3);
        tween.TweenCallback(Callable.From(() =>
        {
            if (!ReferenceEquals(_photoBookGripAnchor, anchor) || !GodotObject.IsInstanceValid(bridge)
                || !ReferenceEquals(bridge.SessionIdentity, _waterReturnSession) || _sessionTransition || ModalOpen
                || !string.IsNullOrEmpty(CurrentRemark)) return;
            ShowRemark("Айдар", bridge.PhotoWorldFactObserved("water_damp_print")
                ? "Мокрый… Я же его на ящике оставил."
                : "Откуда вода? Страница-то под снимком сухая…");
        }));
        tween.TweenInterval(3.2);
        if (!ReducedMotion) tween.TweenProperty(anchor, "position", lowered, .52);
        tween.TweenCallback(Callable.From(() =>
        {
            if (ReferenceEquals(_photoBookGripAnchor, anchor)) ClearPhotoBookGrip();
        }));
    }

    private void RefreshPhotoBookGripPresentation(RuntimeBridge bridge)
    {
        if (_photoBookGripAnchor is not { } anchor || !GodotObject.IsInstanceValid(anchor)) return;
        RefreshCarryCoordinator();
        anchor.Visible = !ModalOpen && !VehicleControlled && !IsClimbingLadder
            && !HasNode("PhotoSceneReference")
            && _carryCoordinator is not { HeldItem: not null }
            && _carryCoordinator is not { ActionInProgress: true }
            && bridge.CanInspectReceivedPhotoBook
            && ReferenceEquals(_photoBookGripSession, bridge.SessionIdentity);
    }

    private void ClearPhotoBookGrip()
    {
        var wasShowingWater = ShowingWaterReturn;
        if (_photoBookGripAnchor is { } anchor && GodotObject.IsInstanceValid(anchor))
        {
            anchor.Visible = false;
            anchor.QueueFree();
        }
        _photoBookGripAnchor = null;
        _waterReturnSession = null;
        if (wasShowingWater) RefreshReticleVisibility();
        _photoBookGripSession = null;
        _photoBookGripRequested = false;
    }
}
