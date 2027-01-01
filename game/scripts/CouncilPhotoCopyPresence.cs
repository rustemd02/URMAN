using Godot;
using System;
using System.Text.Json;
using System.Threading.Tasks;
using Urman.Core.Narrative;

namespace Urman.Godot;

/// <summary>Projects the authored S-BANK source and permission actions onto the existing council desk.</summary>
public partial class CouncilPhotoCopyPresence : Node3D
{
    private const string BankSceneId = "urman.fullgame:scene/pw-bank-approach";
    private const string HomeSceneId = "urman.fullgame:scene/pw-home";
    private const string SourceInteractionId = "urman.fullgame:interaction/pw-bank-copy-source";
    private const string PermissionInteractionId = "urman.fullgame:interaction/pw-bank-copy-permission";
    private const string SourceLabelId = "urman.fullgame:text/pw-label-bank-copy-source";
    internal const string PermissionLabelId = "urman.fullgame:text/pw-label-bank-copy-permission";
    private const string BankCopyFoundFactId = "bank_copy_found";
    private const string FrontTexturePath = JournalUi.SBankFrontImagePath;
    private static readonly JsonElement CopyAcquired = JsonSerializer.SerializeToElement(
        new { op = "photoworlds.photo.state", photoId = "S-BANK", state = "acquired" });

    private RuntimeBridge? _bridge;
    private Func<bool>? _inspection;
    private Node3D _desk = null!;
    private Node3D _print = null!;
    private InteractionTarget _sourceTarget = null!;
    private InteractionTarget _permissionTarget = null!;

    internal Node3D Desk => _desk;
    internal InteractionTarget SourceTarget => _sourceTarget;
    internal InteractionTarget PermissionTarget => _permissionTarget;

    internal static CouncilPhotoCopyPresence Create(Node3D desk)
    {
        var presence = new CouncilPhotoCopyPresence { Name = "CouncilPhotoCopyPresence" };
        presence._desk = desk;
        presence.CreatePhysicalCopy();
        presence._sourceTarget = presence.CreateTarget(presence._print, "SBankCopySourceTarget",
            SourceInteractionId, new(0, .009f, 0));
        presence._permissionTarget = presence.CreateTarget(presence._print, "SBankCopyPermissionTarget",
            PermissionInteractionId, presence._sourceTarget.Position);
        return presence;
    }

    public override void _Ready()
    {
        // Desk-owned targets may have entered the tree before this sibling.
        // Restore their configured ray layer after their own Ready callbacks.
        _sourceTarget.ConfigureRayOnly();
        _permissionTarget.ConfigureRayOnly();
        _sourceTarget.AfterDispatch = () => Task.FromResult(InspectCopy());
        // A dismissed inspection or a save between discovery and permission
        // reopens the same sheet without recording its discovery a second time.
        _permissionTarget.PresentationBeforeDispatch = () =>
        {
            InspectCopy();
            return false;
        };
        SetProcess(true);
    }

    public override void _ExitTree()
    {
        if (_inspection is { } current)
            (GetTree().GetFirstNodeInGroup("document_ui") as DocumentUi)?.CloseSourcePhotoInspection(current);
        _inspection = null;
    }

    private bool InspectCopy()
    {
        if (_bridge is not { } bridge || bridge.SessionIdentity is not { } session
            || !IsInteractionWindowOpen()
            || GetTree().GetFirstNodeInGroup("document_ui") is not DocumentUi reader) return false;
        var scene = bridge.ActiveSceneId;
        bool SameVisit() => GodotObject.IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion()
            && _permissionTarget.IsPresentationCurrent(bridge, session)
            && bridge.ActiveSceneId == scene && IsBankSceneCurrent();
        Func<bool> current = () => SameVisit()
            && bridge.PhotoWorldFactObserved(BankCopyFoundFactId) && !HasAcquiredSBank(bridge)
            && IsInteractionReady(bridge, PermissionInteractionId);
        bool CanContinue() => ReferenceEquals(_inspection, current) && SameVisit()
            && bridge.CapturePlayTimeBlocks() == RuntimeBridge.PlayTimeBlock.None;
        void ReleaseInspection()
        {
            if (ReferenceEquals(_inspection, current)) _inspection = null;
        }
        async Task<bool> TakeCopy()
        {
            if (!CanContinue() || !current() || !await bridge.DispatchInteractionAsync(PermissionInteractionId))
                return false;

            // Permission has its own checkpoint. A cancelled or declined comparison
            // must leave the acquired copy available for a later look in the album.
            try
            {
                if (!CanContinue() || !HasAcquiredSBank(bridge) || JournalUi.HasConfirmedBankEvidence(bridge)
                    || !IsInteractionReady(bridge, PhotoBankApproachPresence.VerifyBankInteractionId)
                    || GetTree().GetFirstNodeInGroup("journal_ui") is not JournalUi journal) return true;

                // The runtime notification may already have retired this reader.
                // Close only our sheet before giving the album control of the modal.
                if (GodotObject.IsInstanceValid(reader)) reader.CloseSourcePhotoInspection(current);
                if (IsInteractionWindowOpen()
                    && await bridge.DispatchInteractionAsync(PhotoBankApproachPresence.VerifyBankInteractionId)
                    && CanContinue() && IsInteractionWindowOpen() && GodotObject.IsInstanceValid(journal)
                    && journal.IsInsideTree() && !journal.IsQueuedForDeletion())
                    journal.OpenBankEvidenceResult(bridge);
            }
            catch (Exception error) { GD.PushWarning("Council bank comparison failed: " + error.Message); }
            finally { ReleaseInspection(); }
            return true;
        }
        if (!reader.OpenSourcePhotoInspection(bridge, "S-BANK", FrontTexturePath, "Мостки",
                "Семь свай уходят от берега в реку. У первой лежат четыре доски. Ромбом отмечено место съёмки.", current, TakeCopy,
                onDismissed: ReleaseInspection)) return false;
        _inspection = current;
        return true;
    }

    public override void _Process(double delta)
    {
        if (!TryBindBridge() || !IsBankSceneCurrent())
        {
            _print.Visible = false;
            _sourceTarget.SetPresentationEnabled(false);
            _permissionTarget.SetPresentationEnabled(false);
            return;
        }

        var bridge = _bridge!;
        var copyFound = bridge.PhotoWorldFactObserved(BankCopyFoundFactId);
        _print.Visible = !copyFound || !HasAcquiredSBank(bridge);
        var interactionWindowOpen = _print.Visible && IsInteractionWindowOpen();
        if (interactionWindowOpen && _sourceTarget.Prompt.Length == 0)
            _sourceTarget.Prompt = _permissionTarget.Prompt = bridge.ResolveText(SourceLabelId);
        SetTarget(_sourceTarget,
            interactionWindowOpen && !copyFound && IsInteractionReady(bridge, SourceInteractionId));
        SetTarget(_permissionTarget,
            interactionWindowOpen && copyFound && IsInteractionReady(bridge, PermissionInteractionId));
    }

    private void CreatePhysicalCopy()
    {
        var texture = ResourceLoader.Load<Texture2D>(FrontTexturePath)
            ?? throw new System.InvalidOperationException("The published S-BANK front is missing: " + FrontTexturePath);
        _print = new Node3D
        {
            Name = "SBankAuthorizedCopy", Position = new(.26f, Act1ConnectedWorld.CouncilBlotterTop + .0015f, .02f),
            RotationDegrees = new(0, -7, 0), Visible = false
        };
        _print.SetMeta("photoId", "S-BANK");
        _print.SetMeta("assetSource", FrontTexturePath);
        _desk.AddChild(_print);

        var paper = new StandardMaterial3D
        {
            AlbedoColor = Color.FromHtml("e8dfc8"),
            Roughness = 1,
            MetallicSpecular = 0
        };
        _print.AddChild(new MeshInstance3D
        {
            Name = "PrintedCardBody",
            Mesh = new BoxMesh { Size = new(.15f, .003f, .10f) },
            MaterialOverride = paper
        });
        var front = new StandardMaterial3D
        {
            AlbedoTexture = texture,
            AlbedoColor = Colors.White,
            Roughness = 1,
            MetallicSpecular = 0,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        _print.AddChild(new MeshInstance3D
        {
            Name = "PrintedCardFront",
            Position = new(0, .0016f, 0),
            RotationDegrees = new(-90, 0, 0),
            Mesh = new QuadMesh { Size = new(.15f, .10f) },
            MaterialOverride = front
        });
    }

    private InteractionTarget CreateTarget(Node3D parent, string name, string interactionId, Vector3 at)
    {
        var target = new InteractionTarget
        {
            Name = name,
            InteractionId = interactionId,
            Position = at,
            Prompt = string.Empty,
            CollisionLayer = 4,
            CollisionMask = 0
        };
        target.ConfigureRayOnly();
        target.AddChild(new CollisionShape3D
        {
            Name = name + "Ray",
            Shape = new SphereShape3D { Radius = .075f }
        });
        target.PresentationGate = () => IsBankRouteCurrent()
            && _bridge is { } bridge
            && (interactionId == SourceInteractionId
                ? !bridge.PhotoWorldFactObserved(BankCopyFoundFactId)
                : bridge.PhotoWorldFactObserved(BankCopyFoundFactId) && !HasAcquiredSBank(bridge));
        target.SetMeta("photoId", "S-BANK");
        target.SetMeta("sourceInteractionId", SourceInteractionId);
        target.SetMeta("permissionInteractionId", PermissionInteractionId);
        target.SetMeta("runtimeStateOwner", "RuntimeBridge campaign action; no local state write");
        parent.AddChild(target);
        target.SetPresentationEnabled(false);
        return target;
    }

    private bool TryBindBridge()
    {
        if (_bridge is { } current && GodotObject.IsInstanceValid(current)) return true;
        _bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
        return _bridge is not null;
    }

    private bool IsBankRouteCurrent()
        => IsBankSceneCurrent() && IsInteractionWindowOpen();

    internal static bool IsCouncilRoute(RuntimeBridge bridge) =>
        bridge.CurrentZoneId == "village_day" && bridge.ActiveSceneId is HomeSceneId or BankSceneId
        && bridge.CanInspectReceivedPhotoBook;

    private bool IsBankSceneCurrent()
    {
        if (_bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge) || !IsCouncilRoute(bridge))
            return false;

        var route = bridge.CurrentFullGamePhotoWorldRouteProjection();
        var session = bridge.SessionIdentity;
        return route is not null && session is not null
            && ReferenceEquals(route.SessionIdentity, session)
            && bridge.ActiveSceneId == route.ActiveSceneId;
    }

    private bool IsInteractionWindowOpen() => !MainMenuUi.AnyUndismissed(GetTree())
        && GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController { ModalOpen: false, VehicleControlled: false };

    private static bool IsInteractionReady(RuntimeBridge bridge, string interactionId) =>
        bridge.IsInteractionAvailable(interactionId) && bridge.CanPhysicallyUseInteraction(interactionId);

    private static bool HasAcquiredSBank(RuntimeBridge bridge) =>
        PhotoWorldState.EvaluateCondition(CopyAcquired, bridge.SelectRuntimeState());

    private static void SetTarget(InteractionTarget target, bool enabled) =>
        target.SetPresentationEnabled(enabled);
}
