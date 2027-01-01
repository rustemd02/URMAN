using Godot;

namespace Urman.Godot;

/// <summary>
/// Presentation-only occupancy on the inhabited residential glass: a bounded
/// pool of dark silhouette quads placed on the exterior face of the pane. It is
/// a sibling of the window-spill pool and the chimney-smoke pool: fixed slot
/// count, nearest-window selection at 4 Hz, nothing per-house, and an ordinary
/// frame touches only PoolBudget nodes.
///
/// Glass side (2026-10-05): the warm window shader writes only ALBEDO/EMISSION/
/// ROUGHNESS/SPECULAR and declares no blend mode (VillageWindowMaterials), so
/// the pane is fully opaque and a quad behind it renders zero pixels. The
/// occupant therefore sits <see cref="ExteriorLiftMeters"/> beyond the pane
/// centre along the outward normal plus the authored inset: in front of the
/// glass, occluded normally by scene geometry, reading as a dark figure or
/// shadow on the lit window at night and a faint impression by day.
///
/// The household director keeps its window list private, so windows are
/// rediscovered with the director's exact rule (visible mesh, "Window"+"Glass"
/// name or occupiedWindow meta, ResidentialOwner) and the pane AABB centre and
/// horizontal outward normal are recomputed the same way, never invented.
///
/// Budget: PoolBudget (10) MeshInstance3D nodes, 5 shared feathered masks
/// (two triangles per visible pane), no shadows. Selection is O(windows x pool)
/// every 0.25 s; per-frame work is O(pool) and allocates nothing. Opacity uses
/// the per-instance GeometryInstance3D.Transparency fade, and a window only
/// leaves selection beyond the fade end, so occupants never pop in or out.
///
/// Day/night: the authored AgentBSun energy (atmosphere.v1.json, 2026-10-07 colour
/// script: frost 1.12, overcast 0.72, golden 1.60, zirat 0.55; village green night
/// 0.30, Kara night 0.16 — VIS-037 re-checked the split) selects a fainter, shorter
/// day pool or the full night pool. SetNight is an optional explicit override;
/// without it the sun is read live, so a scene without the connected world still
/// works in the subtle day mode.
/// </summary>
public partial class WindowSilhouettes : Node3D
{
    public const int PoolBudget = 10;
    public const int DayPoolBudget = 6;
    public const int VariantCount = 5;
    public const float SelectionInterval = .25f;
    public const float NightSelectionDistance = 24f;
    public const float DaySelectionDistance = 16f;
    /// <summary>Extra gap beyond the pane centre so the quad clears the glass
    /// surface and never z-fights with it. The kit's window module puts the glass
    /// 120 mm behind the visible wall face and its backing plate 20-65 mm behind
    /// the glass (VIS-087), so a figure may stand at most 72 mm in front of the
    /// glass and still be inside the niche; <see cref="MaxNicheOffset"/> is that
    /// bound plus the safety margin, so a future, shallower niche cannot push an
    /// occupant out through the wall face.</summary>
    public const float ExteriorLiftMeters = .012f;
    public const float MaxNicheOffset = .085f;
    // A window is only unbound beyond the selection distance, which is past the
    // fade end; a dropped occupant is already fully faded out at that range.
    private const float NightFadeBegin = 11f, NightFadeEnd = 22f;
    private const float DayFadeBegin = 7f, DayFadeEnd = 15f;
    private const float NightOpacity = .78f, DayOpacity = .34f;
    // Squared-distance stickiness copied from the chimney-smoke pool: a bound
    // window keeps its slot unless a challenger is clearly closer, which stops
    // churn along the boundary between two rows of houses.
    private const float IncumbentFactor = .72f;
    // Every authored day state is >= 0.55 and both night states are <= 0.30.
    private const float NightSunEnergy = .35f;

    private static readonly float[] VariantWidth = [.85f, .92f, .85f, .62f, .85f];
    private static readonly float[] VariantHeight = [.80f, .60f, .42f, .50f, .95f];
    private static readonly bool[] VariantOnSill = [true, true, true, true, false];

    private readonly MeshInstance3D[] _slots = new MeshInstance3D[PoolBudget];
    private readonly int[] _slotWindow = new int[PoolBudget];
    private readonly bool[] _retiring = new bool[PoolBudget];
    private readonly int[] _nearest = new int[PoolBudget];
    private readonly float[] _distances = new float[PoolBudget];
    private readonly Vector3[] _slotOrigin = new Vector3[PoolBudget];
    private readonly Basis[] _slotBasis = new Basis[PoolBudget];
    private readonly Vector3[] _slotRight = new Vector3[PoolBudget];
    private readonly Vector3[] _slotNormal = new Vector3[PoolBudget];
    private readonly float[] _slotPhase = new float[PoolBudget];
    private readonly float[] _slotSpeed = new float[PoolBudget];

    private Mesh[] _variants = [];
    private Window[] _windows = [];
    private int[] _boundSlot = [];
    private DirectionalLight3D? _sun;
    private bool? _nightOverride;
    private bool _night;
    private double _tick = SelectionInterval;
    private VillageHouseholdDirector? _spillOwner;
    private ImageTexture? _curtainProjection;
    private bool _projecting;

    // The existing spot pool moves with the viewer. Keep the pattern on
    // those lights so it falls on actual snow, steps and fences, even on a slope.
    private void SyncCurtainProjection()
    {
        var enabled = GraphicsQuality.Preset == "high" && VillageSeason.Winter;
        if (enabled == _projecting || _spillOwner is null || !IsInstanceValid(_spillOwner)) return;
        _projecting = enabled;
        for (var i = 0; i < VillageHouseholdDirector.SpillBudget; i++)
        {
            var light = _spillOwner.GetNodeOrNull<SpotLight3D>("WindowSpill" + i);
            if (light is null) continue;
            if (enabled && light.LightProjector is null)
                light.LightProjector = _curtainProjection ??= MakeCurtainProjection();
            else if (!enabled && light.LightProjector == _curtainProjection)
                light.LightProjector = null;
        }
    }

    internal static ImageTexture MakeCurtainProjection()
    {
        const int size = 96;
        var pixels = new byte[size * size * 4];
        for (var row = 0; row < size; row++)
        {
            var y = (row + .5f) * (2f / size) - 1f;
            var crossbar = 1f - Mathf.SmoothStep(.014f, .079f, Mathf.Abs(y + .15f));
            var opening = .39f + .11f * (1f - y * y);
            for (var col = 0; col < size; col++)
            {
                var x = (col + .5f) * (2f / size) - 1f;
                var side = Mathf.Abs(x);
                var mullion = 1f - Mathf.SmoothStep(.012f, .067f, side);
                var fabric = Mathf.SmoothStep(opening - .09f, opening + .08f, side);
                var folds = .17f + .045f * Mathf.Cos((side - opening) * 47f);
                // Diffuse room light fills the shadows; avoid black bars.
                var transmission = (1f - .23f * Mathf.Max(mullion, crossbar)) * (1f - fabric * folds);
                var value = (byte)Mathf.RoundToInt(255f * transmission);
                var offset = (row * size + col) * 4;
                pixels[offset] = pixels[offset + 1] = pixels[offset + 2] = value;
                pixels[offset + 3] = 255;
            }
        }
        using var image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
    private double _time;
    private float _life;
    private int _boundCount = -1;

    public int WindowCount => _windows.Length;
    public int BoundCount => _boundCount < 0 ? 0 : _boundCount;

    /// <summary>
    /// Discovers the director's windows once, builds the shared pool and prints
    /// the budget line. Must run after the village (and its inhabited windows)
    /// is mounted; running before or after VillageHouseholdDirector.Initialize
    /// is both valid, the filters do not depend on its metadata.
    /// </summary>
    public void Initialize(Node3D world)
    {
        if (_slots[0] is not null) return;
        if (DisplayServer.GetName() != "headless")
        {
            _spillOwner = world.GetNodeOrNull<VillageHouseholdDirector>("InhabitedVillage");
            SyncCurtainProjection();
        }
        _sun = world.FindChild("AgentBSun", true, false) as DirectionalLight3D;
        DirectionalLight3D? fallback = null;
        if (_sun is null)
            foreach (var light in world.FindChildren("*", nameof(DirectionalLight3D), true, false).OfType<DirectionalLight3D>())
            {
                fallback ??= light;
                if (light.Name.ToString().Contains("Sun", StringComparison.Ordinal)) { _sun = light; break; }
            }
        _sun ??= fallback;

        // One translucent film on the opening sashes, front faces only.
        // Leave the actual room visible and keep the original moving glass.
        ShaderMaterial? lamplight = null;
        var found = new List<Window>(64);
        foreach (var pane in world.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            if (pane.Mesh is null || !pane.IsVisibleInTree()) continue;
            if (VillageSeason.Winter && pane.HasMeta("babaiOperableGlass") && pane.MaterialOverlay is null)
            {
                lamplight ??= new ShaderMaterial { Shader = new Shader { Code = """
                    shader_type spatial;
                    render_mode unshaded, blend_add, cull_back, depth_draw_never;
                    varying float room;
                    void vertex() {
                        room = fract(sin(dot(floor(MODEL_MATRIX[3].xz * .36), vec2(3.43,7.19))) * 185.73);
                    }
                    void fragment() {
                        vec2 edge = min(UV,vec2(1.)-UV);
                        float rim = 1.-smoothstep(.0,.13,min(edge.x,edge.y));
                        float pleats = .88+.12*sin(33.*UV.x+2.*sin(4.*UV.y));
                        float centre = 1.-smoothstep(.1,.76,length(UV-vec2(.45,.43)));
                        float angle = smoothstep(.08,.58,abs(dot(VIEW,NORMAL)));
                        float lamp = (.26+.41*centre+.21*rim)*(.64+.36*room);
                        ALBEDO = vec3(1.,.405,.107)*pleats;
                        // From the porch let the actual table and curtains show through.
                        float street = smoothstep(2.4, 8.0, length(VERTEX));
                        ALPHA = lamp * angle * mix(.10 + .29 * rim, 1., street);
                    }
                    """ } };
                pane.MaterialOverlay = lamplight;
            }
            var name = pane.Name.ToString();
            var glass = name.Contains("Window", StringComparison.Ordinal) && name.Contains("Glass", StringComparison.Ordinal);
            if (!glass && !pane.HasMeta("occupiedWindow")) continue;
            if (VillageHouseholdDirector.ResidentialOwner(pane) is not { } owner) continue;
            var bounds = pane.Mesh.GetAabb();
            var centre = pane.GlobalTransform * bounds.GetCenter();
            var normal = pane.GlobalBasis * (bounds.Size.X < bounds.Size.Z ? Vector3.Right : Vector3.Back);
            normal.Y = 0;
            normal = normal.Normalized();
            if (normal.Dot(centre - owner.GlobalPosition) < 0) normal = -normal;
            var scale = pane.GlobalBasis.Scale;
            var width = bounds.Size.X < bounds.Size.Z ? bounds.Size.Z * scale.Z : bounds.Size.X * scale.X;
            var height = bounds.Size.Y * Mathf.Abs(scale.Y);
            if (width < .2f || height < .2f || !centre.IsFinite() || !normal.IsFinite()) continue;
            var hash = TimberHomeStyle.StableHash(owner.GetPath().ToString() + "|" + pane.GetPath().ToString());
            // Stable occupant: one pane keeps its variant, phase, speed and a
            // presence between 0.72 and 1.0 across sessions and rebinds.
            found.Add(new Window(
                pane, centre, normal, width, height,
                (int)(hash % VariantCount),
                .72f + (hash % 977) / 977f * .28f,
                // Stays inside the measured window niche: see MaxNicheOffset.
                Math.Min(.04f + hash % 3 * .01f, MaxNicheOffset - ExteriorLiftMeters),
                (hash % 733) / 733f,
                .05f + (hash % 53) / 530f,
                pane.GetPath().ToString()));
        }
        _windows = [.. found];
        _boundSlot = new int[_windows.Length];
        Array.Fill(_boundSlot, -1);

        _variants = BuildVariants();
        for (var slot = 0; slot < PoolBudget; slot++)
        {
            var node = new MeshInstance3D
            {
                Name = $"WindowSilhouette{slot}", Visible = false, Transparency = 1f,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            node.SetMeta("lightingRole", "presentation-only occupant silhouette on the exterior face of inhabited glass");
            AddChild(node);
            _slots[slot] = node;
            _slotWindow[slot] = -1;
        }
        Visible = false;
        UpdateCounters();
        SetMeta("windowSilhouetteBudget", PoolBudget);
        SetMeta("windowSilhouetteVariants", VariantCount);
        SetMeta("windowSilhouetteWindows", _windows.Length);
        SetMeta(
            "windowSilhouetteSurfaceOffset",
            $"exterior; pane centre + normal * (inset + {ExteriorLiftMeters:0.###} m)");
        SetMeta("presentationOnly", true);
        GD.Print($"village-window-silhouettes: windows={WindowCount} pool={PoolBudget} variants={VariantCount}");
    }

    /// <summary>
    /// Optional explicit day/night decision for tests or a caller that knows the
    /// zone. Without it the pool reads the authored sun energy every refresh.
    /// </summary>
    public void SetNight(bool night) => _nightOverride = night;

    /// <summary>
    /// Called at most once per frame by the world. <paramref name="audible"/> is
    /// the village-life gate (the same one the household voices use): false fades
    /// the pool out and freezes it, for interiors, dialogue, the modal debug
    /// panel and pause; true ramps it back in. The pool never allocates here.
    /// </summary>
    public void Tick(double delta, Vector3 viewer, bool audible)
    {
        if (_slots[0] is null || delta <= 0d) return;
        if (!audible && _life <= 0f)
        {
            if (Visible) Visible = false;
            return;
        }
        var step = (float)Math.Min(delta, .1);
        _life = Mathf.MoveToward(_life, audible ? 1f : 0f, step * (audible ? 2.5f : 4f));
        Visible = _life > 0f || audible;
        if (audible) _time += step;
        _tick += delta;
        if (_tick >= SelectionInterval)
        {
            _tick = 0d;
            SyncCurtainProjection();
            _night = _nightOverride ?? (_sun is not null && IsInstanceValid(_sun) && _sun.LightEnergy < NightSunEnergy);
            Select(viewer);
        }
        AnimatePool(viewer, step);
    }

    /// <summary>
    /// Rebuilds the nearest set with the bounded insertion pass the window spill
    /// and chimney pools use, then rebinds only the changed slots. A day refresh
    /// fills only DayPoolBudget slots, so fewer occupants show in daylight.
    /// </summary>
    private void Select(Vector3 viewer)
    {
        var pool = _night ? PoolBudget : DayPoolBudget;
        var maxDistance = _night ? NightSelectionDistance : DaySelectionDistance;
        var maxSquared = maxDistance * maxDistance;
        Array.Fill(_nearest, -1);
        Array.Fill(_distances, maxSquared);
        for (var index = 0; index < _windows.Length; index++)
        {
            var distance = viewer.DistanceSquaredTo(_windows[index].Centre);
            if (distance >= maxSquared) continue;
            var bound = _boundSlot[index];
            if (bound >= 0 && !_retiring[bound]) distance *= IncumbentFactor;
            if (distance >= _distances[pool - 1] || !_windows[index].Pane.IsVisibleInTree()) continue;
            for (var slot = 0; slot < pool; slot++)
            {
                if (distance >= _distances[slot]) continue;
                for (var shift = pool - 1; shift > slot; shift--)
                {
                    _distances[shift] = _distances[shift - 1];
                    _nearest[shift] = _nearest[shift - 1];
                }
                _distances[slot] = distance;
                _nearest[slot] = index;
                break;
            }
        }
        // Rank is not identity. Two panes swapping distance order must keep
        // both their fades and their reverse bindings. Release before binding
        // so an old slot cannot erase a newly assigned window's reverse link.
        var occupied = 0;
        for (var slot = 0; slot < PoolBudget; slot++)
        {
            var current = _slotWindow[slot];
            if (current < 0) continue;
            _retiring[slot] = Array.IndexOf(_nearest, current, 0, pool) < 0;
            if (_retiring[slot] && (!_slots[slot].Visible
                || viewer.DistanceSquaredTo(_windows[current].Centre) >= maxSquared
                || !_windows[current].Pane.IsVisibleInTree()))
                Unbind(slot);
            else occupied++;
        }
        // A switch to daylight reduces the hard budget immediately. Only
        // departing occupants may be removed to satisfy the smaller limit.
        for (var slot = PoolBudget - 1; occupied > pool && slot >= 0; slot--)
        {
            if (!_retiring[slot]) continue;
            Unbind(slot);
            occupied--;
        }
        var free = 0;
        for (var rank = 0; rank < pool && occupied < pool; rank++)
        {
            var next = _nearest[rank];
            if (next < 0 || _boundSlot[next] >= 0) continue;
            while (free < PoolBudget && _slotWindow[free] >= 0) free++;
            if (free == PoolBudget) break;
            Bind(free++, next);
            occupied++;
        }
        UpdateCounters();
    }

    private void Bind(int slot, int index)
    {
        var window = _windows[index];
        var width = window.Width * VariantWidth[window.Variant];
        var height = window.Height * VariantHeight[window.Variant];
        var right = Vector3.Up.Cross(window.Normal).Normalized();
        // Exterior face, not behind the opaque glass: see ExteriorLiftMeters.
        var origin = window.Centre + window.Normal * (window.Inset + ExteriorLiftMeters);
        // Variants with a floor line sit on the bottom of the glass (a figure at
        // the curtain, a silhouette above a table, a cat on the sill, a lamp).
        if (VariantOnSill[window.Variant]) origin += Vector3.Up * ((height - window.Height) * .5f);
        var basis = new Basis(right * width, Vector3.Up * height, window.Normal);
        var node = _slots[slot];
        node.Mesh = _variants[window.Variant];
        node.GlobalTransform = new Transform3D(basis, origin);
        node.Transparency = 1f;
        node.Visible = _life > 0f;
        node.SetMeta("silhouetteWindow", window.Path);
        _slotOrigin[slot] = origin;
        _slotBasis[slot] = basis;
        _slotRight[slot] = right;
        _slotNormal[slot] = window.Normal;
        _slotPhase[slot] = window.Phase;
        _slotSpeed[slot] = window.Speed;
        _slotWindow[slot] = index;
        _boundSlot[index] = slot;
    }

    private void Unbind(int slot)
    {
        var index = _slotWindow[slot];
        if (index < 0) return;
        _boundSlot[index] = -1;
        _slotWindow[slot] = -1;
        _retiring[slot] = false;
        var node = _slots[slot];
        node.Visible = false;
        node.Mesh = null;
    }

    /// <summary>
    /// O(pool): distance fade into GeometryInstance3D.Transparency and one slow
    /// pose per variant. Standing figures breathe and shift weight, the seated
    /// profile bobs above the table, the cat dips its head, the lamp shade
    /// breathes, the empty curtain drifts and billows. Every motion is a pair of
    /// sine terms; nothing here allocates.
    /// </summary>
    private void AnimatePool(Vector3 viewer, float step)
    {
        var fadeBegin = _night ? NightFadeBegin : DayFadeBegin;
        var fadeEnd = _night ? NightFadeEnd : DayFadeEnd;
        var opacity = _night ? NightOpacity : DayOpacity;
        var phaseBase = (float)_time;
        for (var slot = 0; slot < PoolBudget; slot++)
        {
            var index = _slotWindow[slot];
            if (index < 0) continue;
            var window = _windows[index];
            var node = _slots[slot];
            var fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp((viewer.DistanceTo(window.Centre) - fadeBegin) / (fadeEnd - fadeBegin), 0f, 1f));
            var target = _retiring[slot] ? 0f : _life * window.Presence * opacity * fade;
            var next = Mathf.MoveToward(1f - node.Transparency, target, step * 2.2f);
            node.Transparency = 1f - next;
            node.Visible = next > .004f;
            if (!node.Visible) continue;
            var phase = phaseBase * _slotSpeed[slot] + _slotPhase[slot];
            var sway = Mathf.Sin(phase * Mathf.Tau);
            var drift = Mathf.Sin(phase * Mathf.Tau * .37f + _slotPhase[slot] * 3.1f);
            float dx, dy, angle, breath;
            switch (window.Variant)
            {
                case 0: // standing figure: breath plus an occasional weight shift
                    dx = sway * .011f + drift * .009f;
                    dy = drift * .004f;
                    angle = drift * .010f;
                    breath = 1f;
                    break;
                case 1: // seated profile: a shoulder bob above the table line
                    dx = sway * .005f;
                    dy = sway * .003f;
                    angle = sway * .004f;
                    breath = 1f;
                    break;
                case 2: // cat: the head dips and rises, a hint of a stretch
                    dx = 0f;
                    dy = Mathf.Abs(sway) * .004f;
                    angle = sway * .012f;
                    breath = 1f;
                    break;
                case 3: // lamp: only the shade breathes, very slowly
                    dx = 0f;
                    dy = 0f;
                    angle = 0f;
                    breath = 1f + sway * .008f;
                    break;
                default: // empty curtain: cloth breathing and a slow rod drift
                    dx = sway * .016f + drift * .008f;
                    dy = 0f;
                    angle = sway * .005f;
                    breath = 1f + sway * .013f;
                    break;
            }
            var basis = _slotBasis[slot].Rotated(_slotNormal[slot], angle);
            if (breath != 1f) basis = basis.Scaled(Vector3.One * breath);
            node.GlobalTransform = new Transform3D(basis, _slotOrigin[slot] + _slotRight[slot] * dx + Vector3.Up * dy);
        }
    }

    private void UpdateCounters()
    {
        var bound = 0;
        for (var slot = 0; slot < PoolBudget; slot++)
            if (_slotWindow[slot] >= 0) bound++;
        if (bound == _boundCount) return;
        _boundCount = bound;
        SetMeta("windowSilhouetteCount", bound);
    }

    // Profiles, cast shadows and drapery are drawn once at bind time. Keep
    // the penumbra in the texture so nearby windows need no blur shader.
    private static Mesh[] BuildVariants() =>
    [
        Shadow("M68 193 Q73 164 78 149 C82 137 77 125 76 112 Q70 103 77 92 Q79 84 92 79 L98 73 L96 64 Q90 65 88 61 L88 56 L84 54 L88 48 Q87 34 100 31 Q113 26 121 37 C132 34 136 51 126 54 Q125 62 116 68 L118 76 Q136 83 137 94 L143 133 L135 154 L138 193 Z",3),
        Shadow("M0 151 H39 Q45 105 53 99 L63 94 L63 87 Q53 79 56 68 C56 51 85 48 89 66 L87 73 L91 80 L87 82 L84 90 L77 90 L76 95 Q83 98 86 110 L90 134 L114 141 Q125 135 130 147 L130 151 H192 V162 H93 L103 194 H37 L40 162 H0 Z",3),
        Shadow("M0 177 H48 C32 174 32 160 42 150 Q54 141 49 134 C45 129 51 124 55 130 Q65 141 51 153 Q38 165 57 170 C51 149 64 132 84 133 Q96 135 104 119 L102 103 L115 111 L125 111 L135 102 L134 120 L140 127 Q136 135 125 137 L123 160 L128 174 L137 177 H192 V193 H0 Z",2),
        Shadow("M0 172 H71 C71 164 91 169 91 151 L92 125 C85 119 85 112 90 106 L51 104 L70 55 Q94 51 118 55 L139 104 L128 105 L128 128 L125 128 L125 105 L100 106 Q106 116 98 125 L99 151 Q99 164 118 167 L119 172 H192 V193 H0 Z",2),
        Shadow("M0 0 H69 C65 44 43 90 23 107 Q39 143 43 188 L21 184 L0 192 Z M192 0 H132 Q143 82 164 117 Q155 133 146 192 L165 188 L174 192 H192 Z",4)
    ];

    private static QuadMesh Shadow(string contour, int radius)
    {
        const int size=192;
        using var mask=Image.CreateEmpty(1,1,false,Image.Format.Rgba8);
        var svg=$"<svg xmlns='http://www.w3.org/2000/svg' width='{size}' height='{size}'><path fill='white' d='{contour}'/></svg>";
        if(mask.LoadSvgFromString(svg)!=Error.Ok) throw new InvalidOperationException("Window shadow contour");
        mask.Convert(Image.Format.Rgba8);
        var data=mask.GetData();
        var temp=new byte[size*size];
        // Two separable box passes. Clamp at the edges of the window.
        for(int pass=0;pass<2;pass++)
        {
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                var sum=0;
                for(int d=-radius;d<=radius;d++) sum+=data[4*(y*size+Math.Clamp(x+d,0,size-1))+3];
                temp[y*size+x]=(byte)(sum/(2*radius+1));
            }
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                var sum=0;
                for(int d=-radius;d<=radius;d++) sum+=temp[Math.Clamp(y+d,0,size-1)*size+x];
                var offset=4*(y*size+x);
                data[offset]=data[offset+1]=data[offset+2]=255;
                data[offset+3]=(byte)(sum/(2*radius+1));
            }
        }
        using var image=Image.CreateFromData(size,size,false,Image.Format.Rgba8,data);
        image.GenerateMipmaps();
        return new QuadMesh { Size=Vector2.One, Material=new StandardMaterial3D {
            ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency=BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoTexture=ImageTexture.CreateFromImage(image),
            AlbedoColor=new Color(.065f,.045f,.036f,.75f),
            CullMode=BaseMaterial3D.CullModeEnum.Disabled
        }};
    }

    private readonly record struct Window(
        MeshInstance3D Pane, Vector3 Centre, Vector3 Normal, float Width, float Height,
        int Variant, float Presence, float Inset, float Phase, float Speed, string Path);
}
