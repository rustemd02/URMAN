using Godot;
using System.Threading.Tasks;

namespace Urman.Godot;

/// <summary>Projects the arriving player's book onto the existing table, then lets the book UI own it.</summary>
internal partial class FamilyBookTablePresence : Node
{
    private Node3D? _book;
    private Node3D? _hands;
    private RuntimeBridge? _bridge;
    private FirstPersonController? _player;
    private object? _session;
    private Transform3D _tablePose;
    private bool _carryVisible;
    private Vector3? _carryDirection;
    private bool _placing;
    private bool _placed;
    private bool _lastBookReceived;
    private bool _handoffAwaitingPlacement;
    private string? _zone;

    public override void _Ready()
    {
        _book = GetParentOrNull<Node3D>();
        if (_book is not null)
        {
            _tablePose = _book.Transform;
            _book.Visible = false;
        }
        TryBindBridge();
    }

    public override void _Process(double delta)
    {
        TryBindBridge();
        if (_bridge is null || _book is not { } book || !GodotObject.IsInstanceValid(book)) return;
        if (_zone != _bridge.CurrentZoneId) ApplyVisibility();
        else RefreshBookVisibility();
        if (_placing || !_carryVisible) return;
        if (ArrivalCamera() is not { } camera)
        {
            _carryDirection = null;
            book.Visible = false;
            return;
        }
        book.Visible = true;
        var pose = new Transform3D(new Basis(Vector3.Right, Mathf.DegToRad(35f)), new Vector3(.18f, -.40f, -.72f));
        var eyes = camera.GlobalTransform;
        if (_player is { HeadBobEnabled: true, ModalOpen: false, VehicleControlled: false } player && !GetTree().Paused)
        {
            // Forearms steady the album against the actual step and follow a turn just behind the eyes.
            var aim = -eyes.Basis.Z;
            var held = (_carryDirection ?? aim).Lerp(aim, 1f - Mathf.Exp(-10f * (float)delta));
            _carryDirection = held;
            var lag = eyes.Basis.Inverse() * held;
            var sway = new Vector3(lag.X, lag.Y, 0).LimitLength(.32f) * .115f - player.StepEyeOffset * .85f;
            pose.Origin += sway;
            pose.Basis = new Basis(Vector3.Back, -sway.X * .85f) * pose.Basis;
        }
        else _carryDirection = null;
        book.GlobalTransform = eyes * pose;
    }

    private void TryBindBridge()
    {
        if (_bridge is not null || !IsInsideTree()
            || GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge bridge) return;
        _bridge = bridge;
        bridge.RuntimeStateChanged += ApplyVisibility;
        ApplyVisibility();
    }

    private Camera3D? ArrivalCamera()
    {
        if (_player is null || !GodotObject.IsInstanceValid(_player))
            _player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        return _player?.GetNodeOrNull<Camera3D>("Head/Camera3D") is { Current: true } camera ? camera : null;
    }

    private void ApplyVisibility()
    {
        if (!IsInsideTree() || _book is not { } book || !GodotObject.IsInstanceValid(book)
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)) return;
        if (!ReferenceEquals(_session, bridge.SessionIdentity))
        {
            _session = bridge.SessionIdentity;
            _carryDirection = null;
            _placed = false;
            _handoffAwaitingPlacement = false;
            _lastBookReceived = bridge.CanInspectReceivedPhotoBook;
        }
        var received = bridge.CanInspectReceivedPhotoBook;
        if (!_lastBookReceived && received && _carryVisible && !_placed) _handoffAwaitingPlacement = true;
        _lastBookReceived = received;
        _zone = bridge.CurrentZoneId;
        var carryVisible = !_placed && bridge.ActiveSceneId == "urman.fullgame:scene/pw-home"
            && _zone == "house_old_pc"
            && (bridge.CanShowFamilyBookOnTable || _handoffAwaitingPlacement);
        if (_carryVisible != carryVisible) _carryDirection = null;
        _carryVisible = carryVisible;
        // The received volume remains a real table object after its handoff,
        // including Continue and a return from a photo, unless its real hand
        // model is visible. The reader owns only its modal presentation.
        RefreshBookVisibility();
        if (_carryVisible && _hands is null)
        {
            _hands = PhotoBookHands.Create();
            book.AddChild(_hands);
        }
        if (_hands is { } hands && !_placing)
        {
            hands.Transform = Transform3D.Identity;
            hands.Visible = _carryVisible;
        }
        if (!_carryVisible && !_placing) book.Transform = _tablePose;
    }

    private void RefreshBookVisibility()
    {
        if (_book is not { } book || !GodotObject.IsInstanceValid(book)
            || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)) return;
        var received = bridge.CanInspectReceivedPhotoBook;
        var onHomeTable = received && bridge.ActiveSceneId is
                ("urman.fullgame:scene/pw-home" or PhotoWorldEpiloguePresence.EpilogueSceneId)
            && _zone == "house_old_pc" && !_carryVisible && !PlayerGripModelVisible();
        book.Visible = _placing || _carryVisible || onHomeTable;
    }

    private bool PlayerGripModelVisible()
    {
        if (_player is null || !GodotObject.IsInstanceValid(_player) || _player.IsQueuedForDeletion())
            _player = GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController;
        return _player is { } player && GodotObject.IsInstanceValid(player)
            && !player.IsQueuedForDeletion() && player.ShowingPhotoBookGripModel;
    }

    internal async Task<bool> PlaceForArrivalAsync(RuntimeBridge bridge)
    {
        if (_placing) return false;
        if (!_carryVisible || _placed) return true;
        if (_book is not { } book || !GodotObject.IsInstanceValid(book)
            || bridge.SessionIdentity is not { } session || ArrivalCamera() is not { } camera) return false;
        var tree = GetTree();
        var pause = tree.GetFirstNodeInGroup("pause_menu") as PauseMenuUi;
        if (_player?.ModalOpen == true && pause?.IsOpen != true)
        {
            _placed = true;
            _handoffAwaitingPlacement = false;
            ApplyVisibility();
            return true;
        }
        var start = book.GlobalTransform;
        var destination = book.GetParent<Node3D>().GlobalTransform * _tablePose;
        // Release at the near edge. The tabletop turn belongs to the cover,
        // not to the forearms, which withdraw towards the player's chest.
        const float letGo = .24f;
        var release = start;
        release.Origin = start.Origin.Lerp(destination.Origin, Mathf.SmoothStep(0f, 1f, letGo));
        var withdraw = camera.GlobalBasis * new Vector3(0f, -.23f, .29f);
        _placing = true;
        const double contactAt = .5;
        var elapsed = 0.0;
        while (elapsed < contactAt + .15)
        {
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()
                || !GodotObject.IsInstanceValid(book) || !GodotObject.IsInstanceValid(bridge)
                || !ReferenceEquals(bridge.SessionIdentity, session)
                || bridge.IsPhotoBookProjectionDeferred || bridge.CurrentZoneId != "house_old_pc"
                || bridge.ActiveSceneId != "urman.fullgame:scene/pw-home")
            {
                _placing = false;
                _placed = true;
                _handoffAwaitingPlacement = false;
                if (GodotObject.IsInstanceValid(this) && IsInsideTree()) ApplyVisibility();
                return false;
            }
            if (tree.Paused || pause is { IsOpen: true } || MainMenuUi.AnyUndismissed(tree)) continue;
            var previous = elapsed;
            elapsed += GetProcessDeltaTime();
            var t = (float)(elapsed / contactAt);
            book.GlobalTransform = new Transform3D(
                start.Basis.Slerp(destination.Basis, Mathf.SmoothStep(letGo, 1f, t)),
                start.Origin.Lerp(destination.Origin, Mathf.SmoothStep(0f, 1f, t)));
            if (_hands is { } hands)
            {
                hands.Visible = t < .58f;
                if (t > letGo && hands.Visible)
                    hands.GlobalTransform = release.Translated(withdraw * Mathf.SmoothStep(letGo, .58f, t));
            }
            if (previous < contactAt && elapsed >= contactAt && book.IsVisibleInTree()
                && !start.Origin.IsEqualApprox(destination.Origin))
            {
                var thump = UiFoley.PlayWorld(book, book.GlobalPosition, "book_close", -15f, 5f, 1.4f);
                if (thump is not null) thump.MaxDb = -15f;
            }
        }
        _placing = false;
        _placed = true;
        _handoffAwaitingPlacement = false;
        ApplyVisibility();
        return true;
    }

    public override void _ExitTree()
    {
        if (_bridge is { } bridge && GodotObject.IsInstanceValid(bridge))
            bridge.RuntimeStateChanged -= ApplyVisibility;
        _bridge = null;
        _book = null;
    }
}
