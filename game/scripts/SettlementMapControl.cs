using Godot;
using Urman.Core.Persistence;

namespace Urman.Godot;

/// <summary>Notebook sketch of known settlement details with passive player and
/// objective markers. Geometry and the knowledge filter belong to SettlementRegistry;
/// the map never draws a route.</summary>
public partial class SettlementMapControl : Control, IAccessibilitySettingsTarget
{
    private SettlementRegistry? _registry;
    private readonly List<(Vector2 A, Vector2 B, bool Closed)> _knownLanes = [];
    private readonly List<Vector2> _knownHomes = [];
    private readonly Vector2[] _carArrow = new Vector2[4];
    private SettlementMap? _map;
    private object? _sessionIdentity;
    private string[] _located = [];
    private readonly HashSet<Vector2I> _exploredCells = [];
    private readonly HashSet<Vector2I> _pendingExplorationCells = [];
    private Vector2? _photoForestEntryMapPosition;
    private Vector2? _navigationPlayerPosition;
    private Vector2? _parkedNiva;
    private Vector2? _navigationPlayerForward;
    private Vector2? _navigationObjectivePosition;
    private string? _navigationObjectiveLabel;
    private bool _navigationNeedsInitialFit = true;
    private ulong _explorationRetryAfterMsec;
    private float _textScale = 1;
    private float _screenScale = 1;
    private bool _highContrast;
    private VBoxContainer _layout = null!;
    private HBoxContainer _toolbar = null!;
    private Label _heading = null!, _hint = null!, _empty = null!, _legend = null!;
    private Control _canvas = null!;
    private Button _zoomIn = null!, _zoomOut = null!, _fit = null!;
    private Rect2 _fitBounds = new(-10, -10, 20, 20);
    private Vector2 _center;
    private float _zoom = 1;
    private bool _dragging;
    private readonly List<(string AddressId, Rect2 Bounds)> _drawnLabels = [];
    private readonly HashSet<string> _drawnRoads = new(StringComparer.Ordinal);
    private readonly HashSet<string> _drawnStreetLabels = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Vector2> _drawnStreetAnchors = new(StringComparer.Ordinal);
    public int DisplayedAddressCount { get; private set; }
    public bool EmptyPageVisible => DisplayedAddressCount == 0 && _exploredCells.Count == 0
        && _photoForestEntryMapPosition is null && _navigationPlayerPosition is null
        && _navigationObjectivePosition is null;
    internal float ViewZoom => _zoom;
    internal Vector2 ViewCenter => _center;
    internal IReadOnlyList<(string AddressId, Rect2 Bounds)> DrawnAddressLabels => _drawnLabels;
    internal IReadOnlyCollection<string> DrawnRoadIds => _drawnRoads;
    internal IReadOnlyCollection<string> DrawnStreetIds => _drawnStreetLabels;
    internal IReadOnlyDictionary<string, Vector2> DrawnStreetAnchors => _drawnStreetAnchors;
    internal int DrawingFontSize => MapFontSize(14);

    public override void _Ready()
    {
        AddToGroup("notebook_street_sketch");
        AddToGroup(AccessibilityPresentation.TargetGroup);
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Pass;
        CustomMinimumSize = new(280, 260);
        _layout = new VBoxContainer { Name = "MapLayout", MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_layout);
        _empty = new Label { Text = "После первой прогулки здесь появятся знакомые улицы. Адреса я отмечу, когда прочту таблички.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsVertical = SizeFlags.ExpandFill };
        _layout.AddChild(_empty);
        _toolbar = new HBoxContainer { Name = "Tools" };
        _toolbar.AddThemeConstantOverride("separation", 10);
        _layout.AddChild(_toolbar);
        _heading = new Label { Text = "Карта деревни" };
        _toolbar.AddChild(_heading);
        _hint = new Label { Text = "Перетащите карту  ·  Колесо — масштаб",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _toolbar.AddChild(_hint);
        Button Tool(string name, string label, string tip, Action action)
        {
            var button = new Button { Name = name, Text = label, TooltipText = tip, FocusMode = FocusModeEnum.All };
            button.Pressed += action;
            _toolbar.AddChild(button);
            return button;
        }
        _zoomOut = Tool("ZoomOut", "−", "Уменьшить масштаб (−)", () => ZoomAt(1 / 1.35f, _canvas.Size * .5f));
        _zoomIn = Tool("ZoomIn", "+", "Увеличить масштаб (+)", () => ZoomAt(1.35f, _canvas.Size * .5f));
        _fit = Tool("Fit", "Обзор", "Показать все отмеченные места (Home)", ResetView);
        _canvas = new Control { Name = "Sketch", ClipContents = true, FocusMode = FocusModeEnum.All,
            MouseDefaultCursorShape = CursorShape.Drag, CustomMinimumSize = new(0, 100),
            SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Stop };
        _canvas.Draw += DrawSketch;
        _canvas.GuiInput += HandleMapInput;
        _canvas.Resized += () => _canvas.QueueRedraw();
        _canvas.VisibilityChanged += () => { _dragging = false; _canvas.QueueRedraw(); };
        _layout.AddChild(_canvas);
        _legend = new Label { Name = "MapKey", MouseFilter = MouseFilterEnum.Ignore,
            AccessibilityName = "Улица, пунктирная тропа, здание и вход. Стрелка показывает ваше направление, ромб отмечает цель." };
        _legend.Draw += DrawLegend;
        _layout.AddChild(_legend);
        Resized += ResizeLayout;
        ResizeLayout();
        ApplyAccessibilitySettings((GetTree().GetFirstNodeInGroup("player_controller") as FirstPersonController)?.Accessibility ?? AccessibilitySettingsSnapshot.Default);
        RefreshControls();
    }

    public void Bind(SettlementRegistry registry, IEnumerable<string> locatedAddressIds,
        IEnumerable<Vector2I>? exploredCells = null, object? sessionIdentity = null,
        Vector2? photoForestEntryMapPosition = null)
    {
        var sessionChanged = !ReferenceEquals(_sessionIdentity, sessionIdentity);
        if (sessionChanged)
        {
            ClearNavigation();
            _navigationNeedsInitialFit = true;
        }
        var located = locatedAddressIds.Select(registry.CanonicalAddressId).Where(id => id is not null)
            .Cast<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var explored = new HashSet<Vector2I>(exploredCells ?? []);
        foreach (var id in located)
            if (registry.Addresses.TryGetValue(id, out var address)
                && registry.Buildings.TryGetValue(address.BuildingId, out var building))
                explored.Add(RuntimeBridge.MapExplorationCell(new Vector3((float)building.Position.X, 0, (float)building.Position.Z)));
        var changed = !ReferenceEquals(_registry, registry) || sessionChanged
            || !_located.SequenceEqual(located) || !_exploredCells.SetEquals(explored)
            || _photoForestEntryMapPosition != photoForestEntryMapPosition;
        _registry = registry;
        _sessionIdentity = sessionIdentity;
        _located = located;
        _photoForestEntryMapPosition = photoForestEntryMapPosition;
        _exploredCells.Clear();
        _exploredCells.UnionWith(explored);
        _map = registry.MapForKnownAddresses(located);
        DisplayedAddressCount = located.Length;
        if (changed) { _fitBounds = FitKnownArea(); _center = _fitBounds.GetCenter(); _zoom = 1; _dragging = false; }
        RefreshControls();
    }

    /// <summary>Projects the current player and objective without persisting or revealing map data.</summary>
    internal void SetNavigation(Vector2? playerPosition, Vector2? playerForward,
        Vector2? objectivePosition, string? objectiveLabel)
    {
        playerPosition = IsFinite(playerPosition) ? playerPosition : null;
        playerForward = IsFinite(playerForward) && playerForward!.Value.LengthSquared() > .0001f
            ? playerForward!.Value.Normalized() : null;
        objectivePosition = IsFinite(objectivePosition) ? objectivePosition : null;
        objectiveLabel = objectivePosition is not null && !string.IsNullOrWhiteSpace(objectiveLabel)
            ? objectiveLabel.Trim() : null;
        if (objectiveLabel is null) objectivePosition = null;

        Vector2? parked = null;
        if (playerPosition.HasValue && IsInsideTree()
            && GetTree().GetFirstNodeInGroup("vehicle_fleet") is VehicleFleet fleet
            && fleet.ParkedNivaForNotebook(_sessionIdentity) is { } car && car.IsFinite()
            && _exploredCells.Contains(RuntimeBridge.MapExplorationCell(car)))
            parked = new Vector2(car.X, car.Z);
        var parkingChanged = parked != _parkedNiva;
        var objectiveLocationChanged = _navigationObjectivePosition != objectivePosition;
        var targetChanged = objectiveLocationChanged
            || !StringComparer.Ordinal.Equals(_navigationObjectiveLabel, objectiveLabel);
        var changed = _navigationPlayerPosition != playerPosition || _navigationPlayerForward != playerForward
            || targetChanged || parkingChanged;
        if (!changed) return;
        var navigationPointRemoved = (_navigationPlayerPosition is not null && playerPosition is null)
            || (_navigationObjectivePosition is not null && objectivePosition is null);

        _navigationPlayerPosition = playerPosition;
        _parkedNiva = parked;
        _navigationPlayerForward = playerForward;
        _navigationObjectivePosition = objectivePosition;
        _navigationObjectiveLabel = objectiveLabel;

        var initialFit = _navigationNeedsInitialFit && (playerPosition is not null || objectivePosition is not null);
        var fitNewObjective = objectivePosition is not null && objectiveLocationChanged;
        var pointsOutsideFit = (playerPosition is { } player && !_fitBounds.HasPoint(player))
            || (objectivePosition is { } objective && !_fitBounds.HasPoint(objective));
        if (initialFit || fitNewObjective || navigationPointRemoved || pointsOutsideFit || parkingChanged)
        {
            _fitBounds = FitKnownArea();
            if (initialFit || fitNewObjective)
            {
                _center = _fitBounds.GetCenter();
                _zoom = 1;
                _dragging = false;
            }
        }
        if (initialFit) _navigationNeedsInitialFit = false;
        RefreshControls();
    }

    private void ClearNavigation()
    {
        _navigationPlayerPosition = null;
        _parkedNiva = null;
        _navigationPlayerForward = null;
        _navigationObjectivePosition = null;
        _navigationObjectiveLabel = null;
    }

    private static bool IsFinite(Vector2? point) => point is { } value
        && float.IsFinite(value.X) && float.IsFinite(value.Y);

    internal void TrackExploration()
    {
        var bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
        if (bridge?.SessionIdentity is { } session && bridge.NotebookSettlement is { } registry
            && (!ReferenceEquals(_registry, registry) || !ReferenceEquals(_sessionIdentity, session)))
            Bind(registry, bridge.LocatedAddressIds(), bridge.ExploredMapCells(), session);
        if (bridge?.SessionIdentity is not { } activeSession || !ReferenceEquals(_sessionIdentity, activeSession)
            || _registry is null || !bridge.CanExploreSettlementMap
            || bridge.CapturePlayTimeBlocks() != RuntimeBridge.PlayTimeBlock.None
            || GetTree().GetFirstNodeInGroup("player_controller") is not FirstPersonController player || player.ModalOpen)
            return;
        var cell = RuntimeBridge.MapExplorationCell(player.GlobalPosition);
        if (_exploredCells.Contains(cell) || _pendingExplorationCells.Contains(cell)
            || Time.GetTicksMsec() < _explorationRetryAfterMsec) return;
        _pendingExplorationCells.Add(cell);
        _ = RememberExplorationCellAsync(bridge, activeSession, cell);
    }

    private async Task RememberExplorationCellAsync(RuntimeBridge bridge, object session, Vector2I cell)
    {
        var remembered = false;
        try { remembered = await bridge.RememberMapExplorationCellAsync(cell); }
        catch (Exception exception) { GD.PushWarning("Map exploration could not be saved: " + exception.Message); }
        finally { _pendingExplorationCells.Remove(cell); }
        if (!remembered || !ReferenceEquals(_sessionIdentity, session)
            || !ReferenceEquals(bridge.SessionIdentity, session))
        {
            _explorationRetryAfterMsec = Time.GetTicksMsec() + 2000;
            return;
        }
        if (!_exploredCells.Add(cell)) return;
        _fitBounds = FitKnownArea();
        _center = _fitBounds.GetCenter();
        _zoom = 1;
        RefreshControls();
    }

    public void ApplyAccessibilitySettings(AccessibilitySettingsSnapshot settings)
    {
        _textScale = Mathf.Clamp((float)settings.TextScale, .8f, 1.6f);
        _highContrast = settings.HighContrast;
        SetMeta("accessibilityTextScale", _textScale);
        SetMeta("accessibilityHighContrast", _highContrast);
        if (_layout is not null)
        {
            var ink = Ink();
            foreach (var label in new[] { _heading, _hint, _empty, _legend })
            {
                label.AddThemeColorOverride("font_color", ink);
                // The journal's dark theme applies offset black shadows to all
                // descendants. On this paper those shadows double the dark ink.
                label.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
                label.AddThemeConstantOverride("shadow_offset_x", 0);
                label.AddThemeConstantOverride("shadow_offset_y", 0);
                label.AddThemeConstantOverride("outline_size", 0);
            }
            foreach (var button in new[] { _zoomIn, _zoomOut, _fit })
            {
                button.AddThemeColorOverride("font_color", ink);
                button.AddThemeColorOverride("font_hover_color", ink);
                button.AddThemeColorOverride("font_pressed_color", ink);
                button.AddThemeColorOverride("font_focus_color", ink);
                button.AddThemeConstantOverride("outline_size", 0);
                foreach (var state in new[] { "normal", "hover", "pressed", "focus" })
                {
                    var box = new StyleBoxFlat { BgColor = state == "pressed" ? Paper().Darkened(.12f)
                            : state == "hover" ? Paper().Lightened(.38f) : Paper().Lightened(.15f),
                        BorderColor = ink, BorderWidthLeft = 1, BorderWidthRight = 1,
                        CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
                        BorderWidthTop = 1, BorderWidthBottom = 1, ContentMarginLeft = 9, ContentMarginRight = 9 };
                    if (state == "focus") { box.DrawCenter = false; box.BorderWidthLeft = box.BorderWidthRight = box.BorderWidthTop = box.BorderWidthBottom = 3; }
                    button.AddThemeStyleboxOverride(state, box);
                }
            }
        }
        RefreshScreenTypography(force: true);
        QueueRedraw();
        _canvas?.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        // Window stretch and parent presentation transforms can change without
        // a new accessibility setting. Measure the rendered scale, not DPI or
        // a guessed 720p ratio; only update font/layout values when it changes.
        if (IsVisibleInTree()) RefreshScreenTypography();
    }

    private int MapFontSize(int baseline) => Mathf.CeilToInt(baseline * _textScale / Math.Min(1f, _screenScale));

    private void RefreshScreenTypography(bool force = false)
    {
        if (_layout is null) return;
        // CanvasItem.GetScreenTransform uses popup_base_transform, which is
        // identity when the root embeds subwindows. Include the actual root
        // viewport stretch explicitly, as the normal pointer input path does.
        // A headless display has no screen: its placeholder window is tiny, and
        // measuring against it asked for 420 px text in automated checks.
        var transform = DisplayServer.GetName() == "headless"
            ? GetGlobalTransformWithCanvas()
            : GetViewport().GetScreenTransform() * GetGlobalTransformWithCanvas();
        var scale = Math.Max(.01f, Math.Min(transform.X.Length(), transform.Y.Length()));
        if (!force && Math.Abs(scale - _screenScale) < .0001f) return;
        _screenScale = scale;
        foreach (var label in new[] { _heading, _hint, _empty, _legend })
            label.AddThemeFontSizeOverride("font_size", MapFontSize(label == _heading ? 18 : 14));
        foreach (var button in new[] { _zoomIn, _zoomOut, _fit })
        {
            button.AddThemeFontSizeOverride("font_size", MapFontSize(15));
            button.CustomMinimumSize = new Vector2(36, 30) * (_textScale / Math.Min(1f, _screenScale));
        }
        FitMapTools();
        _canvas.QueueRedraw();
    }

    private int LegendColumns => _layout.Size.X < 26 * DrawingFontSize ? 2 : 4;

    private void FitMapTools()
    {
        var space = _layout.Size.X - _zoomIn.GetCombinedMinimumSize().X - _zoomOut.GetCombinedMinimumSize().X
            - _fit.GetCombinedMinimumSize().X - _heading.GetCombinedMinimumSize().X - 40;
        _heading.Visible = space >= 0;
        _hint.Visible = space >= 9 * DrawingFontSize;
        _legend.CustomMinimumSize = new(0, DrawingFontSize * (LegendColumns == 2 ? 3.9f : 2.2f));
        _legend.QueueRedraw();
    }

    private void ResizeLayout()
    {
        _layout.Position = new(12, 10);
        _layout.Size = new(Math.Max(0, Size.X - 24), Math.Max(0, Size.Y - 20));
        FitMapTools();
        QueueRedraw();
    }
    private void RefreshControls()
    {
        if (_layout is null) return;
        _empty.Visible = EmptyPageVisible;
        _empty.SizeFlagsVertical = _exploredCells.Count > 0 ? SizeFlags.ShrinkBegin : SizeFlags.ExpandFill;
        _toolbar.Visible = _canvas.Visible = _legend.Visible = _exploredCells.Count > 0 || !EmptyPageVisible;
        _zoomOut.Disabled = _zoom <= .6501f;
        _zoomIn.Disabled = _zoom >= 5.999f;
        QueueRedraw();
        _canvas.QueueRedraw();
    }
    private Color Ink() => _highContrast ? Colors.Black : Color.FromHtml("51422d");
    private Color Paper() => _highContrast ? Color.FromHtml("fff7dc") : Color.FromHtml("e5d9bc");
    public override void _Draw() => DrawRect(new Rect2(Vector2.Zero, Size), Paper());
    private static Vector2 Xz(SettlementPoint p) => new((float)p.X, (float)p.Z);
    private bool IsPrimary(SettlementBuilding b) => b.AddressId is not null
        && _registry!.Addresses.TryGetValue(b.AddressId, out var address) && address.BuildingId == b.BuildingId;

    private Rect2 FitKnownArea()
    {
        _knownLanes.Clear();
        _knownHomes.Clear();
        var points = new List<Vector2>();
        if (_registry is null) return new(-10, -10, 20, 20);
        foreach (var edge in _registry.Graph.Edges.Values.Where(IsDrawableRoad))
        {
            if (!_registry.Graph.Nodes.TryGetValue(edge.A, out var a)
                || !_registry.Graph.Nodes.TryGetValue(edge.B, out var b)) continue;
            foreach (var segment in ExploredSegments(a.Position, b.Position, edge.Width, edge.Modes))
            {
                points.Add(segment.Start);
                points.Add(segment.End);
                if ((edge.Modes & SettlementTravelMode.Car) != 0)
                    _knownLanes.Add((segment.Start, segment.End, edge.WinterBlocked));
            }
        }
        foreach (var building in _registry.Buildings.Values)
            if (IsPrimary(building) && IsExplored(building)) _knownHomes.Add(Xz(building.Position));
        points.AddRange(_registry.Buildings.Values.Where(SketchBuilding).SelectMany(building =>
            building.Footprint.Count > 0 ? building.Footprint.Select(Xz) : new[] { Xz(building.Position) }));
        points.AddRange(_registry.AccessPoints.Values.Where(access => IsExplored(access.Position)).Select(access => Xz(access.Position)));
        if (_photoForestEntryMapPosition is { } forestEntry) points.Add(forestEntry);
        if (_navigationPlayerPosition is { } playerPosition) points.Add(playerPosition);
        if (_parkedNiva is { } parked) points.Add(parked);
        if (_navigationObjectivePosition is { } objectivePosition) points.Add(objectivePosition);
        if (points.Count == 0) return new(-10, -10, 20, 20);
        var min = new Vector2(points.Min(p => p.X), points.Min(p => p.Y));
        var max = new Vector2(points.Max(p => p.X), points.Max(p => p.Y));
        // Keep the whole explored stretch in view. Short north-south walks
        // need little end padding; their captions can sit beside the street.
        var size = max - min;
        return new Rect2(min, size).Grow(Mathf.Clamp(Math.Max(size.X, size.Y) * .08f, 4f, 12f));
    }

    internal bool HasDrivingSketch(object? session) => session is not null
        && ReferenceEquals(session, _sessionIdentity) && _knownLanes.Count > 0;

    // North stays fixed like the notebook. Only the marker turns with the car.
    internal void DrawDrivingSketch(Control canvas, object? session, Vector3 position, Vector3 forward)
    {
        if (!HasDrivingSketch(session)) return;
        var rect = new Rect2(Vector2.Zero, canvas.Size);
        var centre = rect.GetCenter();
        var origin = new Vector2(position.X, position.Z);
        var scale = canvas.Size.X / 72f;
        var ink = new Color(.035f,.078f,.095f,.90f);
        var gold = new Color(1f,.77f,.39f);
        var paper = _highContrast ? Colors.White : new Color(.89f,.86f,.72f);
        canvas.DrawRect(rect, ink);
        var bounds = rect.Grow(-7f);
        foreach (var home in _knownHomes)
        {
            var dot = centre + (home - origin) * scale;
            if (bounds.HasPoint(dot)) canvas.DrawCircle(dot, 2.4f, gold);
        }
        foreach (var lane in _knownLanes)
        {
            var a = centre + (lane.A - origin) * scale;
            var b = centre + (lane.B - origin) * scale;
            if (!ClipSegment(bounds, ref a, ref b)) continue;
            var closed = lane.Closed && VillageSeason.Winter;
            canvas.DrawLine(a, b, closed ? new Color(.91f,.48f,.33f) : paper, closed ? 2f : 4f, true);
        }
        canvas.DrawRect(rect.Grow(-1), paper, false, 1f);
        var dir = new Vector2(forward.X, forward.Z).Normalized();
        var side = dir.Orthogonal();
        canvas.DrawCircle(centre, 10f, ink);
        _carArrow[0] = centre + dir * 9f;
        _carArrow[1] = centre - dir * 6f + side * 6f;
        _carArrow[2] = centre - dir * 3f;
        _carArrow[3] = centre - dir * 6f - side * 6f;
        canvas.DrawColoredPolygon(_carArrow, gold);
    }

    // The old straight zone connectors have no road surface in the live
    // village. In particular arrival-to-house-yard runs through a building.
    // Surface links are graph joins, not the surveyed path meshes themselves.
    private static bool IsDrawableRoad(SettlementGraphEdge edge) => IsMappedSurface(edge.RoadId);
    private static bool IsMappedSurface(string id) =>
        !id.StartsWith("route/", StringComparison.Ordinal)
        && !id.StartsWith("access/", StringComparison.Ordinal)
        && !id.StartsWith("connector/", StringComparison.Ordinal)
        && !id.StartsWith("surface-link/", StringComparison.Ordinal);

    private IEnumerable<(Vector2 Start, Vector2 End)> ExploredSegments(SettlementPoint from, SettlementPoint to,
        double width, SettlementTravelMode modes)
    {
        var start = Xz(from);
        var end = Xz(to);
        var size = RuntimeBridge.MapExplorationCellSize;
        // The middle of Tukaya is exactly on x = 0. Walking along the west
        // shoulder must reveal the same road as walking along the east one.
        var street = (modes & SettlementTravelMode.Car) != 0;
        var margin = street ? (float)width * .5f : 0f;
        var minX = Mathf.FloorToInt((Math.Min(start.X, end.X) - margin) / size);
        var maxX = Mathf.FloorToInt((Math.Max(start.X, end.X) + margin) / size);
        var minY = Mathf.FloorToInt((Math.Min(start.Y, end.Y) - margin) / size);
        var maxY = Mathf.FloorToInt((Math.Max(start.Y, end.Y) + margin) / size);
        // Merge overlaps, so joins and dash patterns don't restart at an
        // invisible grid boundary. Do not join across an unexplored gap.
        List<(float Lo, float Hi)>? spans = null;
        var delta = end - start;
        if (delta.LengthSquared() <= .0001f) yield break;
        void Include(Rect2 bounds)
        {
            var a = start;
            var b = end;
            if (!ClipSegment(bounds, ref a, ref b) || a.DistanceSquaredTo(b) <= .0001f) return;
            spans ??= [];
            spans.Add(((a - start).Dot(delta) / delta.LengthSquared(),
                (b - start).Dot(delta) / delta.LengthSquared()));
        }
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        {
            if (!_exploredCells.Contains(new Vector2I(x, y))) continue;
            Include(new Rect2(x * size, y * size, size, size).Grow(margin));
        }
        // Only nearby street surfaces extend to the edge of the view.
        // No names, entries, paths or exploration flags are granted here.
        if (street && _navigationPlayerPosition is { } player && _exploredCells.Count > 0)
            Include(new Rect2(player - Vector2.One * size, Vector2.One * (2 * size)));
        if (spans is null) yield break;
        spans.Sort(static (a, b) => a.Lo.CompareTo(b.Lo));
        var (lo, hi) = spans[0];
        for (int i = 1; i < spans.Count; i++)
        {
            var span = spans[i];
            if (span.Lo <= hi + .00001f) { hi = Math.Max(hi, span.Hi); continue; }
            yield return (start + delta * lo, start + delta * hi);
            (lo, hi) = span;
        }
        yield return (start + delta * lo, start + delta * hi);
    }

    private bool SketchBuilding(SettlementBuilding building)
    {
        if (IsExplored(building)) return true;
        if (!IsPrimary(building) || building.Footprint.Count < 3 || _exploredCells.Count == 0) return false;
        // A facade is visible even if the centre of the house is across the
        // cell line. Only its silhouette belongs on this part of the sketch.
        foreach (var corner in building.Footprint)
            if (IsExplored(corner) || (_navigationPlayerPosition is { } player
                && player.DistanceSquaredTo(Xz(corner)) <= 14f * 14f)) return true;
        return false;
    }

    private bool IsExplored(SettlementBuilding building) => IsExplored(building.Position);

    private bool IsExplored(SettlementPoint position) => _exploredCells.Contains(
        RuntimeBridge.MapExplorationCell(new Vector3((float)position.X, 0, (float)position.Z)));
    private float PixelsPerMetre => Math.Max(.001f, Math.Min(_canvas.Size.X / Math.Max(1, _fitBounds.Size.X), _canvas.Size.Y / Math.Max(1, _fitBounds.Size.Y)) * _zoom);
    private Vector2 Screen(Vector2 point) => (point - _center) * PixelsPerMetre + _canvas.Size * .5f;
    private Vector2 Screen(SettlementPoint p) => (Xz(p) - _center) * PixelsPerMetre + _canvas.Size * .5f;
    private void ResetView() { _fitBounds = FitKnownArea(); _center = _fitBounds.GetCenter(); _zoom = 1; RefreshControls(); }
    private void ZoomAt(float factor, Vector2 anchor)
    {
        var before = (anchor - _canvas.Size * .5f) / PixelsPerMetre + _center;
        _zoom = Mathf.Clamp(_zoom * factor, .65f, 6);
        _center = before - (anchor - _canvas.Size * .5f) / PixelsPerMetre;
        RefreshControls();
    }
    private void HandleMapInput(InputEvent input)
    {
        if (input is InputEventMouseButton mouse)
        {
            if (mouse.ButtonIndex == MouseButton.Left) { _dragging = mouse.Pressed; if (mouse.Pressed) _canvas.GrabFocus(); }
            else if (mouse.Pressed && mouse.ButtonIndex == MouseButton.WheelUp) ZoomAt(1.2f, mouse.Position);
            else if (mouse.Pressed && mouse.ButtonIndex == MouseButton.WheelDown) ZoomAt(1 / 1.2f, mouse.Position);
            else return;
            _canvas.AcceptEvent();
        }
        else if (input is InputEventMouseMotion motion && _dragging)
        {
            _center -= motion.Relative / PixelsPerMetre;
            _canvas.QueueRedraw(); _canvas.AcceptEvent();
        }
        else if (input is InputEventKey { Pressed: true } key)
        {
            var pan = key.Keycode switch { Key.Left => Vector2.Left, Key.Right => Vector2.Right, Key.Up => Vector2.Up, Key.Down => Vector2.Down, _ => Vector2.Zero };
            if (pan != Vector2.Zero) { _center += pan * (45 * _textScale / PixelsPerMetre); _canvas.QueueRedraw(); }
            else if (key.Keycode == Key.Home) ResetView();
            else if (key.Keycode is Key.Plus or Key.Equal or Key.KpAdd) ZoomAt(1.2f, _canvas.Size * .5f);
            else if (key.Keycode is Key.Minus or Key.KpSubtract) ZoomAt(1 / 1.2f, _canvas.Size * .5f);
            else return;
            _canvas.AcceptEvent();
        }
    }

    public void FocusSketch() => _canvas.GrabFocus();

    private void DrawLane(Control page, Vector2 a, Vector2 b, float width)
    {
        if (width <= 0)
        {
            page.DrawDashedLine(a, b, Ink(), DrawingFontSize * .14f, DrawingFontSize * .42f, true, true);
            return;
        }
        var verge = _highContrast ? Ink() : Color.FromHtml("978361");
        var centre = _highContrast ? Paper() : Color.FromHtml("d1bc95");
        page.DrawLine(a, b, verge, width, true);
        page.DrawLine(a, b, centre, width * .62f, true);
    }

    private void DrawBuildingMark(Control page, Vector2 at, float r)
    {
        page.DrawColoredPolygon([at + new Vector2(-1, -.14f) * r, at + Vector2.Up * r,
            at + new Vector2(1, -.14f) * r, at + new Vector2(.76f, -.14f) * r,
            at + new Vector2(.76f, .8f) * r, at + new Vector2(-.76f, .8f) * r,
            at + new Vector2(-.76f, -.14f) * r], Ink());
        page.DrawRect(new Rect2(at.X - .22f*r, at.Y + .08f*r, .44f*r, .74f*r), Paper());
    }

    private void DrawEntrance(Control page, Vector2 at, float radius)
    {
        page.DrawCircle(at, radius, Paper());
        page.DrawArc(at, radius, 0, Mathf.Tau, 24, Ink(), Math.Max(2, radius * .32f), true);
    }

    private void DrawLegend()
    {
        var font = ThemeDB.FallbackFont;
        var text = DrawingFontSize;
        var names = new[] { "Улица", "Тропа", "Здание", "Вход" };
        var columns = LegendColumns;
        var cell = Math.Min(_legend.Size.X / columns, text * 7.5f);
        var row = _legend.Size.Y / (names.Length / columns);
        var start = (_legend.Size.X - cell * columns) * .5f;
        var ink = Ink();
        _legend.DrawLine(Vector2.Zero, Vector2.Right * _legend.Size.X, ink.Lightened(.46f));
        for (int i = 0; i < names.Length; i++)
        {
            var x = start + cell * (i % columns) + text * .25f;
            var y = row * (i / columns + .5f);
            var at = new Vector2(x + text * .85f, y);
            var half = Vector2.Right * text * .85f;
            if (i < 2) DrawLane(_legend, at - half, at + half, i == 0 ? text * .58f : 0);
            else if (i == 2) DrawBuildingMark(_legend, at, text * .59f);
            else DrawEntrance(_legend, at, text * .34f);
            _legend.DrawString(font, new(x + text * 2.2f, y + font.GetAscent(text) - font.GetHeight(text) * .5f),
                names[i], fontSize: text, modulate: ink);
        }
    }

    private void DrawSketch()
    {
        _drawnLabels.Clear(); _drawnRoads.Clear(); _drawnStreetLabels.Clear(); _drawnStreetAnchors.Clear();
        if (_map is not { } map || _registry is null) return;
        var ink = Ink(); var paper = Paper(); var font = ThemeDB.FallbackFont;
        var text = DrawingFontSize;
        var viewport = new Rect2(Vector2.Zero, _canvas.Size);
        var features = new List<Rect2>();
        _canvas.DrawLine(Vector2.Zero, Vector2.Right * viewport.Size.X, ink.Lightened(.46f));
        var nodes = _registry.Graph.Nodes;
        foreach (var edge in _registry.Graph.Edges.Values.Where(IsDrawableRoad))
        {
            if (!nodes.TryGetValue(edge.A, out var a) || !nodes.TryGetValue(edge.B, out var b)) continue;
            foreach (var segment in ExploredSegments(a.Position, b.Position, edge.Width, edge.Modes))
            {
                var p = Screen(segment.Start);
                var q = Screen(segment.End);
                if (!ClipSegment(viewport.Grow(-1), ref p, ref q) || p.DistanceSquaredTo(q) < .01f) continue;
                _drawnRoads.Add(edge.RoadId);
                var width = edge.Modes.HasFlag(SettlementTravelMode.Car)
                    ? Mathf.Clamp((float)edge.Width * PixelsPerMetre * .34f, 5, text * .95f) : 0;
                DrawLane(_canvas, p, q, width);
                features.Add(new Rect2(p, q - p).Abs().Grow(Math.Max(2, width * .5f) + 3));
            }
        }
        foreach (var building in _registry.Buildings.Values.Where(SketchBuilding))
        {
            var polygon = building.Footprint.Select(Screen).ToArray();
            if (polygon.Length >= 3)
            {
                var bounds = new Rect2(polygon[0], Vector2.Zero);
                foreach (var corner in polygon) bounds = bounds.Expand(corner);
                if (viewport.Intersects(bounds)) features.Add(bounds.Grow(4));
                if (!IsExplored(building))
                {
                    _canvas.DrawColoredPolygon(polygon, paper.Darkened(.07f));
                    _canvas.DrawPolyline(polygon.Append(polygon[0]).ToArray(), ink.Lightened(.33f), 1f, true);
                    continue;
                }
                var primary = IsPrimary(building);
                _canvas.DrawColoredPolygon(polygon, paper.Darkened(primary ? .19f : .10f));
                _canvas.DrawPolyline(polygon.Append(polygon[0]).ToArray(), ink, primary ? 2 : 1, true);
                var r = Math.Min(text * .68f, Math.Min(bounds.Size.X, bounds.Size.Y) * .34f);
                if (r >= 4) DrawBuildingMark(_canvas, bounds.GetCenter(), r);
            }
            else
            {
                var centre = Screen(building.Position);
                DrawBuildingMark(_canvas, centre, text * .5f);
                features.Add(new Rect2(centre, Vector2.Zero).Grow(text * .5f + 3));
            }
        }
        foreach (var access in _registry.AccessPoints.Values.Where(access => IsExplored(access.Position)))
        {
            var entrance = Screen(access.Position);
            DrawEntrance(_canvas, entrance, text * .34f);
            features.Add(new Rect2(entrance, Vector2.Zero).Grow(text * .34f + 4));
        }
        var occupied = new List<Rect2> { new(_canvas.Size.X - 38 * _textScale, 0, 38 * _textScale, 52 * _textScale),
            new(0, _canvas.Size.Y - 32 * _textScale, 125 * _textScale, 32 * _textScale) };
        var navigationMarkerRadius = text * .72f;
        var objectiveScreenPosition = _navigationObjectivePosition is { } objectivePosition
            ? Screen(objectivePosition) : (Vector2?)null;
        var playerScreenPosition = _navigationPlayerPosition is { } playerPosition
            ? Screen(playerPosition) : (Vector2?)null;
        foreach (var markerPosition in new[] { objectiveScreenPosition, playerScreenPosition })
        {
            if (markerPosition is { } point && viewport.Grow(-navigationMarkerRadius).HasPoint(point))
                occupied.Add(new Rect2(point - Vector2.One * navigationMarkerRadius,
                    Vector2.One * navigationMarkerRadius * 2).Grow(2));
        }
        // Give the current task and the player's position first choice of
        // label space before parked vehicles and acquired address captions.
        DrawNavigationMarkers(viewport, occupied, features, ink, paper, text, playerScreenPosition,
            objectiveScreenPosition, navigationMarkerRadius);
        if (_parkedNiva is { } parked)
        {
            var p = Screen(parked);
            var r = navigationMarkerRadius;
            var box = new Rect2(p - Vector2.One * r, Vector2.One * (2f * r));
            if (viewport.Encloses(box) && !occupied.Any(other => other.Intersects(box)))
            {
                var paint = _highContrast ? ink : Color.FromHtml("355841");
                _canvas.DrawCircle(p, r, paper);
                _canvas.DrawCircle(p, .85f * r, paint);
                // A light car silhouette remains legible when no label fits.
                _canvas.DrawRect(new Rect2(p.X - .61f*r, p.Y - .1f*r, 1.22f*r, .4f*r), paper);
                _canvas.DrawRect(new Rect2(p.X - .37f*r, p.Y - .43f*r, .74f*r, .38f*r), paper);
                foreach (var side in new[] { -1f, 1f })
                    _canvas.DrawCircle(p + new Vector2(side * .39f, .32f) * r, .13f * r, paper);
                occupied.Add(box.Grow(2));
                var lines = new[] { "Нива бабая" };
                if (PlaceLabel(p, lines, occupied, text) is { } label)
                {
                    DrawLabel(lines, label, text, ink, paper);
                    occupied.Add(label.Grow(3));
                }
            }
        }
        foreach (var building in map.Buildings.Where(IsPrimary))
        {
            if (!IsExplored(building.Position)) continue;
            var p = Screen(building.Position);
            if (!viewport.Grow(-2).HasPoint(p)) continue;
            var address = _registry.Addresses[building.AddressId!];
            var street = map.KnownStreets.Single(s => s.Id == address.StreetId);
            var role = building.Role switch { "school" => "Школа", "shop" => "Магазин", "council" => "Сельсовет / ДК", "mosque" => "Мечеть", "clinic" => "ФАП", _ => "Дом" };
            var lines = new[] { role + " · " + address.HouseNumber, street.Tatar, street.Russian };
            var box = PlaceLabel(p, lines, occupied, text);
            if (box is null) continue;
            DrawLabel(lines, box.Value, text, ink, paper);
            occupied.Add(box.Value.Grow(3)); _drawnLabels.Add((address.AddressId, box.Value));
        }
        // Names come only from the registry's earned-name projection, never
        // from a context edge's internal StreetId or the global street catalog.
        foreach (var street in map.KnownStreets)
        {
            if (!map.Buildings.Any(building => IsPrimary(building) && IsExplored(building.Position)
                && _registry.Addresses[building.AddressId!].StreetId == street.Id)) continue;
            var anchor = StreetLabelAnchor(map, street.Id);
            if (anchor is null) continue;
            var point = (anchor.Value - _center) * PixelsPerMetre + _canvas.Size * .5f;
            if (!viewport.Grow(-2).HasPoint(point)) continue;
            var lines = new[] { street.Tatar + " / " + street.Russian };
            var box = PlaceLabel(point, lines, occupied, text);
            if (box is null) continue;
            DrawLabel(lines, box.Value, text, ink, paper); occupied.Add(box.Value.Grow(3)); _drawnStreetLabels.Add(street.Id);
            _drawnStreetAnchors[street.Id] = anchor.Value;
        }
        var forestEntryIsCurrentObjective = _photoForestEntryMapPosition is { } forestEntryPosition
            && _navigationObjectivePosition is { } currentObjective
            && currentObjective.DistanceTo(forestEntryPosition) <= 1;
        if (!forestEntryIsCurrentObjective && _photoForestEntryMapPosition is { } forestEntry)
        {
            var point = (forestEntry - _center) * PixelsPerMetre + _canvas.Size * .5f;
            if (viewport.Grow(-2).HasPoint(point))
            {
                _canvas.DrawCircle(point, 6 * _textScale, paper);
                _canvas.DrawArc(point, 6 * _textScale, 0, Mathf.Tau, 24, ink, 2, true);
                var lines = new[] { "Три ствола у опушки" };
                if (PlaceLabel(point, lines, occupied, text) is { } box)
                {
                    DrawLabel(lines, box, text, ink, paper);
                    occupied.Add(box.Grow(3));
                }
            }
        }
        var north = new Vector2(_canvas.Size.X - 22 * _textScale, 25 * _textScale);
        _canvas.DrawLine(north + Vector2.Down * 15 * _textScale, north, ink, 2, true);
        _canvas.DrawLine(north, north + new Vector2(-4, 6) * _textScale, ink, 2, true);
        _canvas.DrawLine(north, north + new Vector2(4, 6) * _textScale, ink, 2, true);
        _canvas.DrawString(font, north + new Vector2(-5 * _textScale, -5 * _textScale), "С", fontSize: text, modulate: ink);
        var metres = new[] { 1f, 2f, 5f, 10f, 20f, 50f }.LastOrDefault(m => m * PixelsPerMetre <= 90 * _textScale);
        if (metres <= 0) metres = 1;
        var start = new Vector2(10, _canvas.Size.Y - 9); var end = start + Vector2.Right * metres * PixelsPerMetre;
        _canvas.DrawLine(start, end, ink, 2);
        _canvas.DrawLine(start + Vector2.Up * 4, start + Vector2.Down * 2, ink, 2);
        _canvas.DrawLine(end + Vector2.Up * 4, end + Vector2.Down * 2, ink, 2);
        _canvas.DrawString(font, start + Vector2.Up * 7, metres.ToString(System.Globalization.CultureInfo.InvariantCulture) + " м", fontSize: text, modulate: ink);
    }

    private void DrawNavigationMarkers(Rect2 viewport, List<Rect2> occupied, List<Rect2> features, Color ink, Color paper, int textSize,
        Vector2? playerPosition, Vector2? objectivePosition, float radius)
    {
        bool Caption(Vector2 point, string[] lines, Color colour)
        {
            if (PlaceLabel(point, lines, occupied, textSize, features) is not { } box) return false;
            var edge = point.Clamp(box.Position, box.End);
            var direction = point.DirectionTo(edge);
            if (point.DistanceTo(edge) > radius + textSize * .8f)
                _canvas.DrawLine(point + direction * (radius + 3), edge, ink, 1, true);
            DrawLabel(lines, box, textSize, colour, paper);
            occupied.Add(box.Grow(3));
            return true;
        }

        var inside = viewport.Grow(-radius);
        // Merge symbols only at the scale where their silhouettes would overlap.
        // Never shift the objective to a fictitious position outside the house.
        var together = playerPosition is { } here && inside.HasPoint(here)
            && objectivePosition is { } goal && inside.HasPoint(goal)
            && here.DistanceTo(goal) < radius * 2.4f;
        if (!together && objectivePosition is { } target && inside.HasPoint(target))
        {
            var targetFill = _highContrast ? paper : Color.FromHtml("91352d");
            var diamond = new[] { target + Vector2.Up * radius, target + Vector2.Right * radius,
                target + Vector2.Down * radius, target + Vector2.Left * radius };
            _canvas.DrawCircle(target, radius * 1.16f, paper);
            _canvas.DrawColoredPolygon(diamond, targetFill);
            _canvas.DrawPolyline(diamond.Append(diamond[0]).ToArray(), ink, Math.Max(2, 2 * _textScale), true);
            _canvas.DrawCircle(target, radius * .24f, _highContrast ? ink : paper);
            if (_navigationObjectiveLabel is { } label)
                Caption(target, [label], _highContrast ? ink : targetFill);
        }

        if (playerPosition is not { } player || !inside.HasPoint(player)) return;
        var playerFill = _highContrast ? ink : Color.FromHtml("075b66");
        if (_navigationPlayerForward is { } forward)
        {
            var side = new Vector2(-forward.Y, forward.X);
            var tip = player + forward * (radius * .95f);
            var basePoint = player - forward * (radius * .62f);
            var arrow = new[] { tip, basePoint + side * (radius * .66f), basePoint - side * (radius * .66f) };
            _canvas.DrawPolyline(arrow.Append(arrow[0]).ToArray(), paper,
                Math.Max(4, 4 * _textScale), true);
            _canvas.DrawColoredPolygon(arrow, playerFill);
            _canvas.DrawPolyline(arrow.Append(arrow[0]).ToArray(), ink,
                Math.Max(2, 2 * _textScale), true);
        }
        else
        {
            _canvas.DrawCircle(player, 7 * _textScale, paper);
            _canvas.DrawArc(player, 7 * _textScale, 0, Mathf.Tau, 24, ink, 2 * _textScale, true);
            _canvas.DrawCircle(player, 3 * _textScale, playerFill);
        }

        var atHome = GetTree().GetFirstNodeInGroup("runtime_bridge") is RuntimeBridge { CurrentZoneId: "house_old_pc" } bridge
            && _sessionIdentity is not null && ReferenceEquals(bridge.SessionIdentity, _sessionIdentity);
        var location = atHome ? "Вы в доме бабая" : "Вы здесь";
        if (together && _navigationObjectiveLabel is { } subject && objectivePosition is { } destination)
        {
            var delta = destination - player;
            var metres = delta.Length() / PixelsPerMetre;
            var bearing = "рядом";
            if (metres >= .5f && _navigationPlayerForward is { } facing)
            {
                var ahead = facing.Dot(delta);
                var right = facing.Cross(delta);
                bearing = Math.Abs(ahead) >= Math.Abs(right)
                    ? ahead > 0 ? "впереди" : "позади"
                    : right > 0 ? "справа" : "слева";
            }
            if (metres >= 2f)
                bearing = (_navigationPlayerForward is null ? "" : bearing + " · ") + $"{Mathf.RoundToInt(metres)} м";
            if (!Caption(player, [location, $"{subject} · {bearing}"], playerFill)
                && !Caption(player, [location, subject, bearing], playerFill))
                Caption(player, [subject], playerFill);
        }
        else Caption(player, [location], playerFill);
    }

    private Vector2? StreetLabelAnchor(SettlementMap map, string streetId)
    {
        // Access validation splits graph edges. Use imported street geometry,
        // clipped to explored cells, so the label stays on a drawn road and a
        // known name never reveals the rest of an unvisited street.
        var known = map.Buildings.Where(b => IsPrimary(b) && _registry!.Addresses[b.AddressId!].StreetId == streetId)
            .OrderBy(b => b.BuildingId, StringComparer.Ordinal).Select(b => Xz(b.Position)).ToArray();
        if (known.Length == 0) return null;
        var reference = known.Aggregate(Vector2.Zero, (sum, point) => sum + point) / known.Length;
        var projectedRoadIds = map.Edges.Select(edge => edge.RoadId).ToHashSet(StringComparer.Ordinal);
        var candidates = new List<(double Distance, string RoadId, Vector2 Point)>();
        foreach (var road in _registry!.Graph.Roads.Values.Where(road => road.StreetId == streetId
            && projectedRoadIds.Contains(road.Id) && IsMappedSurface(road.Id)))
        for (var i = 1; i < road.Points.Count; i++)
        {
            var a = road.Points[i - 1]; var b = road.Points[i];
            foreach (var segment in ExploredSegments(new SettlementPoint(a.X, 0, a.Z),
                new SettlementPoint(b.X, 0, b.Z), road.Width, road.Modes))
            {
                var delta = segment.End - segment.Start;
                var squared = delta.LengthSquared();
                if (squared < .00000001f) continue;
                var t = Math.Clamp((reference - segment.Start).Dot(delta) / squared, 0, 1);
                var point = segment.Start + delta * t;
                candidates.Add((reference.DistanceSquaredTo(point), road.Id, point));
            }
        }
        if (candidates.Count == 0) return null;
        return candidates.OrderBy(candidate => candidate.Distance).ThenBy(candidate => candidate.RoadId, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.Point.X).ThenBy(candidate => candidate.Point.Y).First().Point;
    }

    private Rect2? PlaceLabel(Vector2 point, IReadOnlyList<string> lines, IReadOnlyList<Rect2> occupied, int fontSize,
        IReadOnlyList<Rect2>? features = null)
    {
        var font = ThemeDB.FallbackFont;
        var size = new Vector2(lines.Max(s => font.GetStringSize(s, fontSize: fontSize).X) + 12, lines.Count * (font.GetHeight(fontSize) + 2) + 8);
        var area = new Rect2(new(4, 4), _canvas.Size - new Vector2(8, 8));
        if (size.X > area.Size.X || size.Y > area.Size.Y) return null;
        var gap = Math.Max(14, fontSize * .85f + 3);
        if (features is not null)
        {
            // Look outwards from the marker for clear paper before falling
            // back to the compact placements used in a dense town centre.
            for (float offset = gap; offset < Math.Max(area.Size.X, area.Size.Y); offset += fontSize * .75f)
            {
                foreach (var shift in new[] { new Vector2(offset, -size.Y * .5f), new Vector2(-size.X - offset, -size.Y * .5f),
                    new Vector2(-size.X * .5f, -size.Y - offset), new Vector2(-size.X * .5f, offset) })
                {
                    var box = new Rect2(point + shift, size);
                    if (area.Encloses(box) && !occupied.Any(other => other.Intersects(box))
                        && !features.Any(feature => feature.Intersects(box))) return box;
                }
            }
        }
        foreach (var offset in new[] { new Vector2(gap, -size.Y - 8), new Vector2(-size.X - gap, -size.Y - 8),
            new Vector2(gap, 12), new Vector2(-size.X - gap, 12), new Vector2(-size.X * .5f, -size.Y - gap), new Vector2(-size.X * .5f, gap) })
        {
            var at = point + offset;
            at = at.Clamp(area.Position, area.End - size);
            var box = new Rect2(at, size);
            if (!box.HasPoint(point) && !occupied.Any(other => other.Intersects(box))) return box;
        }
        return null;
    }
    private void DrawLabel(IReadOnlyList<string> lines, Rect2 box, int size, Color ink, Color paper)
    {
        _canvas.DrawRect(box, paper);
        var font = ThemeDB.FallbackFont; var y = box.Position.Y + 4 + font.GetAscent(size);
        foreach (var line in lines) { _canvas.DrawString(font, new(box.Position.X + 6, y), line, fontSize: size, modulate: ink); y += font.GetHeight(size) + 2; }
    }
    private static bool ClipSegment(Rect2 rect, ref Vector2 a, ref Vector2 b)
    {
        var start = a; var d = b - a; var lo = 0f; var hi = 1f;
        ReadOnlySpan<(float, float)> planes = [(-d.X, start.X - rect.Position.X), (d.X, rect.End.X - start.X),
            (-d.Y, start.Y - rect.Position.Y), (d.Y, rect.End.Y - start.Y)];
        foreach (var (p, q) in planes)
        {
            if (Math.Abs(p) < .000001f) { if (q < 0) return false; continue; }
            var r = q / p;
            if (p < 0) lo = Math.Max(lo, r); else hi = Math.Min(hi, r);
            if (lo > hi) return false;
        }
        a = start + d * lo; b = start + d * hi; return true;
    }
}
