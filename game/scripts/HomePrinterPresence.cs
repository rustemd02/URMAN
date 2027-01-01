using System.Linq;
using Godot;
using Urman.Core.Narrative;

namespace Urman.Godot;

/// <summary>
/// The desk printer gives the authored P-COMMON print its paper: the sheet
/// lies hidden inside the body until the authored print is completed, then it
/// slides out onto the output tray until the player mounts it. Visibility follows
/// runtime state on every change and on the first frame of a loaded session,
/// so a restored save shows the same paper without replaying the motion —
/// the presence keeps no latch of its own. The staged capture fact exists
/// only for one static frame and is never set in an ordinary session.
/// </summary>
internal partial class HomePrinterPresence : Node3D
{
    internal Node3D Sheet = null!;
    internal InteractionTarget? EntryTarget;
    internal float SheetInLocalZ = .075f;
    internal float SheetOutLocalZ = .215f;

    private RuntimeBridge? _bridge;
    private bool _appliedOnce;
    private object? _projectedSession;
    private bool _projectedInTray;
    private string? _sheetCaption;
    private Label3D? _ink;
    private Tween? _sheetTween;
    private bool _captureStaged;

    public override void _Ready() => SetProcess(true);

    public override void _Process(double delta)
    {
        if (_bridge is null && !TryBindBridge())
            return;
        if (!GodotObject.IsInstanceValid(Sheet) || !Sheet.IsNodeReady()
            || _bridge!.IsPhotoBookProjectionDeferred)
            return;

        Apply();
        SetProcess(false);
    }

    private bool TryBindBridge()
    {
        if (!IsInsideTree()
            || GetTree().GetFirstNodeInGroup("runtime_bridge") is not RuntimeBridge bridge)
            return false;

        _bridge = bridge;
        bridge.RuntimeStateChanged += Apply;
        bridge.PlayTimeBoundary += OnPlayTimeBoundary;
        return true;
    }

    private void OnPlayTimeBoundary(string boundary)
    {
        if (_captureStaged || boundary != "load-start") return;
        StopSheetTween();
        _appliedOnce = false;
        _projectedSession = null;
        SetProcess(true);
    }

    private void Apply()
    {
        if (_captureStaged || _bridge is not { } bridge || !GodotObject.IsInstanceValid(bridge)
            || bridge.IsPhotoBookProjectionDeferred
            || !IsInsideTree() || !GodotObject.IsInstanceValid(this)
            || !GodotObject.IsInstanceValid(Sheet))
            return;

        var session = bridge.SessionIdentity;
        var mounted = bridge.PhotoBookPhotos().Any(photo => photo.PhotoId == "P-COMMON" && photo.Mounted);
        var inTray = bridge.HasPrintedCommonPhoto && !mounted;
        var commonCompleted = session is not null
            && PhotoWorldState.IsWorldCompleted(session.SelectState(), "W04");
        // The printer can still open the album page on a revisit. The actual
        // print has moved to the book, and the first visit starts at the bank.
        if (EntryTarget is { } entry)
        {
            entry.Prompt = "Открыть общий кадр в книге";
            entry.SetPresentationEnabled(mounted && commonCompleted);
        }
        var sameSession = _appliedOnce && ReferenceEquals(session, _projectedSession);
        if (inTray) SetCaption(RuntimeBridge.CommonPrintLabel(bridge.PreparedCommonCaptionText()));
        if (sameSession && inTray == _projectedInTray) return;

        var animate = sameSession && !_projectedInTray && inTray;
        StopSheetTween();
        _projectedSession = session;
        _projectedInTray = inTray;
        _appliedOnce = true;
        Sheet.Visible = inTray;
        var goal = inTray ? SheetOutLocalZ : SheetInLocalZ;
        // A restored session places the paper straight into the tray; only a
        // print that happens while the room is open plays the slide.
        if (!animate || Mathf.IsEqualApprox(Sheet.Position.Z, goal))
        {
            Sheet.Position = new Vector3(Sheet.Position.X, Sheet.Position.Y, goal);
            return;
        }

        if (bridge.CurrentZoneId == "house_old_pc" && Sheet.IsVisibleInTree())
        {
            UiFoley.PlayWorld(this, Sheet.GlobalPosition, "home_printer", -6f, 6f, 1f);
            (GetTree().GetFirstNodeInGroup("old_pc_ui") as OldPcUi)?.ShowPrintTray(bridge, Sheet.GetParent<Node3D>());
        }
        _sheetTween = CreateTween();
        _sheetTween.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        // The feed rollers stop during both carriage sweeps. The last 1.4 mm
        // coast onto the tray after the motor releases the sheet at 2.26 s.
        _sheetTween.TweenProperty(Sheet, "position:z", Mathf.Lerp(SheetInLocalZ, goal, .32f), .48);
        _sheetTween.TweenInterval(.52);
        _sheetTween.TweenProperty(Sheet, "position:z", Mathf.Lerp(SheetInLocalZ, goal, .49f), .13);
        _sheetTween.TweenInterval(.56);
        _sheetTween.TweenProperty(Sheet, "position:z", Mathf.Lerp(SheetInLocalZ, goal, .99f), .57);
        _sheetTween.TweenProperty(Sheet, "position:z", goal, .14);
    }

    private void SetCaption(string caption)
    {
        if (_sheetCaption == caption || Sheet.GetNodeOrNull<MeshInstance3D>("PrinterSheetFront") is not { } front) return;
        _sheetCaption = caption;
        var text = string.Join(" ", caption.Split((char[]?)null, System.StringSplitOptions.RemoveEmptyEntries));
        // Look down from the keyboard (+Z). Keep the photograph's aspect and
        // reserve 10 mm of the original 148 x 100 mm stock for the lower margin.
        front.RotationDegrees = new(-90f, 0f, 0f);
        front.Scale = text.Length == 0 ? Vector3.One : new(.925f, .925f, 1f);
        front.Position = front.Position with { Z = text.Length == 0 ? 0f : -.0038f };
        if (text.Length == 0)
        {
            if (_ink is not null) _ink.Visible = false;
            return;
        }

        const int size = 42;
        var font = UrmanUiTheme.BodyFont;
        var width = font.GetStringSize(text, fontSize: size).X;
        var height = font.GetHeight(size);
        if (width * .0075f > height * .126f && text.Contains(' '))
        {
            var middle = text.Length / 2;
            var left = text.LastIndexOf(' ', middle);
            var right = text.IndexOf(' ', middle);
            var split = left < 0 || right >= 0 && right - middle < middle - left ? right : left;
            var first = text[..split];
            var second = text[(split + 1)..];
            text = first + "\n" + second;
            width = Mathf.Max(font.GetStringSize(first, fontSize: size).X, font.GetStringSize(second, fontSize: size).X);
            height *= 2f;
        }
        if (_ink is null)
        {
            _ink = new Label3D
            {
                Name = "PrinterSheetCaption", Position = new(0f, .0011f, .0446f),
                RotationDegrees = front.RotationDegrees, Font = font, FontSize = size, LineSpacing = 0f,
                OutlineSize = 0, DoubleSided = false, Shaded = true, Modulate = Color.FromHtml("302920"),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            Sheet.AddChild(_ink);
        }
        _ink.PixelSize = Mathf.Min(.126f / Mathf.Max(width, 1f), .0075f / height);
        _ink.Text = text;
        _ink.Visible = true;
    }

    private void StopSheetTween()
    {
        _sheetTween?.Kill();
        _sheetTween = null;
    }

    /// <summary>Static capture frame only: shows the authored sheet in the tray
    /// without claiming the ordinary print happened. Never used in gameplay.</summary>
    internal void ApplyCaptureFacts(bool sheetInTray)
    {
        StopSheetTween();
        _captureStaged = true;
        SetCaption(string.Empty);
        EntryTarget?.SetPresentationEnabled(false);
        Sheet.Visible = sheetInTray;
        Sheet.Position = new Vector3(Sheet.Position.X, Sheet.Position.Y,
            sheetInTray ? SheetOutLocalZ : SheetInLocalZ);
    }

    public override void _ExitTree()
    {
        StopSheetTween();
        if (_bridge is { } bridge && GodotObject.IsInstanceValid(bridge))
        {
            bridge.RuntimeStateChanged -= Apply;
            bridge.PlayTimeBoundary -= OnPlayTimeBoundary;
        }
        _bridge = null;
        _projectedSession = null;
        _appliedOnce = false;
    }
}
