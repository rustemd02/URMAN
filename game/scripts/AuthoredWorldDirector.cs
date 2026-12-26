using System.Text.Json;
using Godot;
using Urman.Core.Narrative;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// Executes authored world plots whose <c>executor</c> is <c>generic</c>
/// (URMAN Studio's placeable content): props from the catalogue, characters,
/// pickups and trigger areas, each built from its stable ID. Story states of an
/// object ("gate closed / broken / repaired") are conditions over the one
/// runtime state; after every committed transaction the first matching state
/// is applied to visibility, collision and position together (spec STATE01,
/// STATE04). RuntimeBridge stays the only owner of narrative state: triggers
/// and pickups only dispatch compiled interactions.
/// </summary>
public partial class AuthoredWorldDirector : Node3D
{
    private static readonly System.Text.RegularExpressions.Regex YardFenceMesh =
        new(@"_Yard_(Post|\w*Rail|Gate|Picket|Fence|Paling|Board|Plank|Threshold|FoundationStone)", System.Text.RegularExpressions.RegexOptions.Compiled);

    public const string WorldDirectory = "res://content/world";
    public const string CatalogPath = "res://content/world/catalog.v1.json";
    private const string HouseVariantModelPathPrefix = "res://assets/models/studio/house-variant-";

    /// <summary>Test-only: world plots from a disposable Studio workspace instead of res://content/world.</summary>
    internal static string? WorldDirectoryOverrideForTest { get; set; }

    private static string PlotDirectory => WorldDirectoryOverrideForTest ?? WorldDirectory;

    private readonly Dictionary<string, AuthoredObject> _objects = new(StringComparer.Ordinal);
    private readonly Dictionary<string, JsonElement> _catalog = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PackedScene> _scenes = new(StringComparer.Ordinal);
    // Keep only packed, undressed components. Placed nodes, their transforms,
    // yard dressing and collision always belong to the newly built village.
    internal sealed class VisualTemplates
    {
        internal readonly Dictionary<(string ScenePath, string CatalogId), PackedScene> Entries = [];

        internal void Clear()
        {
            foreach (var template in Entries.Values) template.Dispose();
            Entries.Clear();
        }
    }

    private readonly VisualTemplates _visualTemplates = new();
    private VisualTemplates? _campaignTemplates;
    private RuntimeBridge? _bridge;
    private Node _interactionHost = null!;
    // Static objects need one initial projection. Only authored variants can
    // change again, and only blocked solids need a retry between transactions.
    private readonly List<AuthoredObject> _stateObjects = [];
    private readonly List<AuthoredObject> _blockedSolids = [];
    private bool _initialProjection = true;
    private bool _buildJobsStarted;
    private bool _contentReady;
    private bool _activated;

    private sealed class AuthoredObject
    {
        public required string Id;
        public required string Kind;
        public required Node3D Root;
        public required JsonElement Params;
        public CollisionObject3D? Body;
        public uint BodyLayer;
        public Area3D? Area;
        public InteractionTarget? Target;
        public Vector3 BasePosition;
        public float BaseYaw;
        public string? AppliedState;
        public JsonElement States;
        public readonly HashSet<ulong> Inside = [];
        public bool FiredThisRun;
    }

    public IReadOnlyCollection<string> ObjectIds => _objects.Keys;
    public string? AppliedState(string id) => _objects.TryGetValue(id, out var item) ? item.AppliedState : null;
    public Node3D? ObjectRoot(string id) => _objects.TryGetValue(id, out var item) ? item.Root : null;
    internal bool IsAddressedCatalogProp(string id, string catalogId) =>
        _objects.TryGetValue(id, out var item) && item.Kind == "prop"
        && item.Params.TryGetProperty("catalogId", out var catalog) && catalog.GetString() == catalogId
        && item.Params.TryGetProperty("address", out var address) && address.ValueKind == JsonValueKind.Object
        && address.TryGetProperty("id", out var addressId) && !string.IsNullOrWhiteSpace(addressId.GetString());

    internal bool HasHouseModelOverride(string id) =>
        _objects.TryGetValue(id, out var item) && item.Kind == "prop"
        && item.Params.TryGetProperty("modelPath", out _);

    public static AuthoredWorldDirector? Current(SceneTree tree) => tree.GetFirstNodeInGroup("authored_world_director") as AuthoredWorldDirector;

    public static AuthoredWorldDirector Build(Node3D parent, Node interactionHost)
    {
        var director = CreateForBuild(parent, interactionHost);
        foreach (var job in director.BuildJobs()) job();
        director.ActivateAfterBuild();
        return director;
    }

    internal static AuthoredWorldDirector CreateForBuild(Node3D parent, Node interactionHost)
    {
        var director = new AuthoredWorldDirector
        {
            Name = "AuthoredWorldDirector", _interactionHost = interactionHost
        };
        director.SetMeta("runtimeStateOwner", "none: reads RuntimeBridge state, dispatches compiled interactions");
        parent.AddChild(director);
        return director;
    }

    internal IEnumerable<Action> BuildJobs()
    {
        if (_contentReady) yield break;
        if (_buildJobsStarted) throw new InvalidOperationException("Authored world construction is already in progress.");
        _buildJobsStarted = true;
        yield return () =>
        {
            if (!global::Godot.FileAccess.FileExists(CatalogPath)) return;
            if (WorldDirectoryOverrideForTest is null && !Act1ConnectedWorld.StudioPreviewMode)
            {
                for (Node? node = GetParent(); node is not null; node = node.GetParent())
                {
                    if (node is not Main main) continue;
                    _campaignTemplates = main.VillageVisualTemplates();
                    break;
                }
            }
            using var catalog = JsonDocument.Parse(global::Godot.FileAccess.GetFileAsString(CatalogPath));
            foreach (var entry in catalog.RootElement.GetProperty("entities").EnumerateArray())
            {
                _catalog[entry.GetProperty("id").GetString()!] = entry.Clone();
            }
        };

        foreach (var file in DirAccess.GetFilesAt(PlotDirectory).Where(file => file.EndsWith(".world.v1.json", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            foreach (var entity in Act1ConnectedWorld.VillagePlan.EntitiesAt($"{PlotDirectory}/{file}"))
                yield return () => BuildObject(entity);
        }

        yield return () =>
        {
            // The campaign keeps only the extracted templates between visits.
            // Live Studio upserts still own their original per-director cache.
            if (_campaignTemplates is not null) _scenes.Clear();
            _campaignTemplates = null; // Later Studio upserts stay director-local.
            _contentReady = true;
            GD.Print($"authored-world: {_objects.Count} objects from {PlotDirectory}");
        };
    }

    internal IEnumerable<(string Id, JsonElement Address)> AddressedObjects()
    {
        foreach (var item in _objects.Values)
            if (item.Params.TryGetProperty("address", out var address)) yield return (item.Id, address);
    }

    public override void _Ready()
    {
        // Staged construction may span frames. No global worker or state pass
        // observes its partial object dictionary before the world is published.
        SetPhysicsProcess(false);
    }

    internal void ActivateAfterBuild()
    {
        if (_activated) return;
        if (!_contentReady) throw new InvalidOperationException("Authored world cannot activate before all content exists.");
        _activated = true;
        IndexObjects();
        AddToGroup("authored_world_director");
        _bridge = GetTree().GetFirstNodeInGroup("runtime_bridge") as RuntimeBridge;
        if (_bridge is not null)
        {
            _bridge.RuntimeStateChanged += ApplyStates;
        }

        ApplyStates();
        SetPhysicsProcess(true);
    }

    public override void _ExitTree()
    {
        if (_bridge is not null) _bridge.RuntimeStateChanged -= ApplyStates;

        _campaignTemplates = null;
        _visualTemplates.Clear();
        // These are ResourceLoader-owned scenes; release our references without
        // disposing the globally cached resources.
        _scenes.Clear();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_activated) return;
        // Resolve once per step, never across scene changes or Studio previews.
        var player = GetTree().GetFirstNodeInGroup("player_controller") as Node3D;
        StepAmbientPresence(delta, player);
        StepGreetings(delta, player as FirstPersonController);
        StepRoutines((float)delta, player);
        // A state held back because the player stood where its collision
        // would appear is applied as soon as they step away (STATE05).
        if (_blockedSolids.Count > 0) RetryBlockedSolids(player);
    }

    /// <summary>
    /// URMAN Studio preview: rebuild one object from edited (possibly unsaved)
    /// data, or remove it. Presentation only; the saved file stays the source
    /// the game loads.
    /// </summary>
    public void PreviewUpsert(string entityJson)
    {
        using var document = JsonDocument.Parse(entityJson);
        var entity = document.RootElement.Clone();
        var id = entity.GetProperty("id").GetString()!;
        PreviewRemove(id);
        BuildObject(entity);
        if (!_objects.ContainsKey(id)) return;
        IndexObjects();
        ApplyStates();
    }

    public void PreviewRemove(string id)
    {
        RemoveRoutine(id);
        _ambientVisits.RemoveAll(visit => visit.Item.Id == id);
        if (!_objects.Remove(id, out var item)) return;
        _stateObjects.Remove(item);
        _blockedSolids.Remove(item);
        _greetingResidents.RemoveAll(resident => resident.Item == item);
        _greetings.Remove(id);
        item.Target?.QueueFree();
        item.Root.QueueFree();
    }

    // Rebuild after loading or editing, in the same order used to arbitrate
    // simultaneous greetings and apply trigger/prop projections.
    private void IndexObjects()
    {
        _initialProjection = true;
        _stateObjects.Clear();
        _greetingResidents.Clear();
        foreach (var item in _objects.Values)
        {
            item.Params.TryGetProperty("states", out item.States);
            if (item.AppliedState is null || item.States.ValueKind != JsonValueKind.Undefined) _stateObjects.Add(item);
            if (item.Kind == "npc") IndexGreeting(item);
        }
    }

    // ---- building --------------------------------------------------------------

    private void BuildObject(JsonElement entity)
    {
        var id = entity.GetProperty("id").GetString()!;
        var kind = entity.GetProperty("kind").GetString()!;
        var parameters = entity.GetProperty("params");
        string? modelPathOverride = null;
        if (kind == "prop" && !TryReadHouseVariantModelPath(parameters, id, out modelPathOverride)) return;
        var position = ReadVector(parameters, "position");
        var yaw = parameters.TryGetProperty("yawDegrees", out var yawValue) ? yawValue.GetSingle() : 0f;
        var root = new Node3D { Name = SafeName(id), Position = Ground(position), RotationDegrees = new Vector3(0, yaw, 0) };
        root.SetMeta(AuthoredWorldPlot.AuthoredIdMeta, id);
        AddChild(root);
        var item = new AuthoredObject { Id = id, Kind = kind, Root = root, Params = parameters, BasePosition = root.Position, BaseYaw = yaw };
        switch (kind)
        {
            case "prop":
                if (!BuildVisual(item, parameters.GetProperty("catalogId").GetString()!, parameters.TryGetProperty("scale", out var scale) ? scale.GetSingle() : 1f, modelPathOverride)
                    && modelPathOverride is not null)
                {
                    root.QueueFree();
                    return;
                }

                if (!parameters.TryGetProperty("collision", out var collision) || collision.GetString() != "none")
                {
                    BuildCollision(item);
                }

                break;
            case "pickup":
                if (parameters.TryGetProperty("catalogId", out var visual)) BuildVisual(item, visual.GetString()!, 1f);
                item.Target = Target(item, parameters.GetProperty("interactionId").GetString()!, Text(parameters, "prompt", "Взять"), null, new Vector3(.9f, 1.2f, .9f));
                break;
            case "npc":
                var characterId = parameters.GetProperty("characterId").GetString()!;
                var character = GeneratedCharacterKitDressing.Attach(root, characterId, Text(parameters, "kitPrefix", "Resident"), Vector3.Zero);
                ConfigureResidentPresentation(character, parameters);
                RegisterAmbientVisit(item);
                GeneratedCharacterKitDressing.PlayClip(character, Text(parameters, "clip", "Idle"));
                RegisterRoutine(item, character);
                if (parameters.TryGetProperty("talk", out var talk))
                {
                    item.Target = Target(item, talk.GetProperty("interactionId").GetString()!, Text(talk, "prompt", "Поговорить"),
                        talk.TryGetProperty("dialogueId", out var dialogue) ? dialogue.GetString() : null, new Vector3(1f, 1.8f, 1f));
                }

                break;
            case "trigger":
                BuildTrigger(item);
                break;
            case "scatter":
                BuildScatter(item);
                break;
            default:
                GD.PushWarning($"authored-world: {id} has kind {kind} with no executor; it is shown only in Studio.");
                break;
        }

        _objects[id] = item;
    }

    private bool BuildVisual(AuthoredObject item, string catalogId, float scale, string? modelPathOverride = null)
    {
        if (!_catalog.TryGetValue(catalogId, out var entry))
        {
            GD.PushError($"authored-world: {item.Id} uses unknown catalogue entry {catalogId}.");
            return false;
        }

        var source = entry.GetProperty("source");
        var wholeSource = source.TryGetProperty("whole", out var whole) && whole.GetBoolean();
        if (modelPathOverride is not null)
        {
            var hasNode = source.TryGetProperty("node", out var node);
            var hasPrefix = source.TryGetProperty("prefix", out var prefix);
            if (wholeSource || (hasNode
                    ? node.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(node.GetString())
                    : !hasPrefix || prefix.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(prefix.GetString())))
            {
                GD.PushError($"authored-world: {item.Id} cannot use a house model override because catalogue entry {catalogId} has no compatible component selector.");
                return false;
            }
        }

        var scenePath = modelPathOverride ?? source.GetProperty("scene").GetString()!;
        var templateKey = (scenePath, catalogId);
        var templates = (modelPathOverride is null ? _campaignTemplates ?? _visualTemplates : _visualTemplates).Entries;
        if (!wholeSource && scenePath.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)
            && templates.TryGetValue(templateKey, out var cachedTemplate))
        {
            var cachedHolder = cachedTemplate.Instantiate<Node3D>();
            if (cachedHolder is not null)
            {
                ClearDescendantOwners(cachedHolder);
                cachedHolder.Name = "Visual";
                cachedHolder.Scale = Vector3.One * scale;
                cachedHolder.Position = -ReadVector(entry, "origin") * scale;
                item.Root.AddChild(cachedHolder);
                item.Root.SetMeta("catalogId", catalogId);
                return true;
            }

            // A corrupt/obsolete template must not prevent the original source
            // path from producing the same visual as before this cache existed.
            templates.Remove(templateKey);
            cachedTemplate.Dispose();
        }

        Node3D instance;
        var importedPackedScene = false;
        if (ResourceLoader.Exists(scenePath))
        {
            if (!_scenes.TryGetValue(scenePath, out var packed))
            {
                packed = ResourceLoader.Load<PackedScene>(scenePath);
                if (packed is not null) _scenes[scenePath] = packed;
            }

            var sceneInstance = packed?.Instantiate();
            if (sceneInstance is not Node3D visualInstance)
            {
                sceneInstance?.Free();
                GD.PushError($"authored-world: {item.Id} model {scenePath} could not be loaded as a 3D scene.");
                return false;
            }

            instance = visualInstance;
            importedPackedScene = true;
        }
        else
        {
            // A model the author just imported, before Godot's own import ran:
            // read the glTF directly (no code in the file is executed).
            var document = new GltfDocument();
            var state = new GltfState();
            var error = document.AppendFromFile(ProjectSettings.GlobalizePath(scenePath), state);
            if (error != Error.Ok || document.GenerateScene(state) is not Node3D generated)
            {
                GD.PushError($"authored-world: {item.Id} model {scenePath} could not be read ({error}).");
                return false;
            }

            instance = generated;
        }

        if (wholeSource)
        {
            var wholeHolder = new Node3D { Name = "Visual", Scale = Vector3.One * scale };
            wholeHolder.AddChild(instance);
            item.Root.AddChild(wholeHolder);
            item.Root.SetMeta("catalogId", catalogId);
            return true;
        }

        var top = instance.GetChildCount() == 1 && instance.GetChild(0) is Node3D only && only.GetChildCount() > 1 ? only : instance;
        var holder = new Node3D { Name = "Visual" };
        var corrected = source.TryGetProperty("axisCorrection", out var axis) && axis.GetString() == "x+90";
        var correction = corrected ? Basis.FromEuler(new Vector3(Mathf.Pi * .5f, 0, 0)) : Basis.Identity;
        var origin = ReadVector(entry, "origin");
        void ClearSourceOwner(Node node)
        {
            node.Owner = null;
            foreach (var member in node.GetChildren()) ClearSourceOwner(member);
        }

        Node3D? selectedRoot = null;
        if (source.TryGetProperty("node", out var sourceNode))
        {
            var sourceNodeName = sourceNode.GetString();
            if (instance.Name.ToString() == sourceNodeName) selectedRoot = instance;
            else if (top.Name.ToString() == sourceNodeName) selectedRoot = top;
        }
        var reparentedInstance = ReferenceEquals(selectedRoot, instance);
        if (selectedRoot is not null)
        {
            var transform = new Transform3D(correction, Vector3.Zero) * selectedRoot.Transform;
            ClearSourceOwner(selectedRoot);
            if (!reparentedInstance) instance.RemoveChild(selectedRoot);
            holder.AddChild(selectedRoot);
            selectedRoot.Transform = transform;
        }
        else
        {
            foreach (var child in top.GetChildren().OfType<Node3D>())
            {
                var name = child.Name.ToString();
                var matches = source.TryGetProperty("node", out var node) ? name == node.GetString()
                    : source.TryGetProperty("prefix", out var prefix) && GroupKey(name) == prefix.GetString()
                      && !name.Contains("LOD1", StringComparison.Ordinal) && !name.Contains("LOD2", StringComparison.Ordinal) && !name.EndsWith("-col", StringComparison.Ordinal);
                if (!matches) continue;
                var transform = new Transform3D(correction, Vector3.Zero) * (top == instance ? child.Transform : top.Transform * child.Transform);
                ClearSourceOwner(child);
                top.RemoveChild(child);
                holder.AddChild(child);
                child.Transform = transform;
            }
        }

        if (modelPathOverride is not null && holder.GetChildCount() == 0)
        {
            GD.PushError($"authored-world: {item.Id} model override {scenePath} does not contain the catalogue-selected component.");
            holder.Free();
            instance.Free();
            return false;
        }

        if (importedPackedScene && scenePath.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)
            && holder.GetChildCount() > 0 && IsCacheableGlbSubtree(holder))
        {
            // PackedScene preserves imported resource-local-to-scene behavior,
            // unlike Node.Duplicate's UseInstantiation semantics. Owners are
            // assigned only for packing; placed copies are cleared below to
            // retain the runtime ownership of the previous extraction path.
            SetDescendantOwners(holder, holder);
            var template = new PackedScene();
            if (template.Pack(holder) == Error.Ok)
            {
                templates[templateKey] = template;
            }
            else
            {
                template.Dispose();
            }
            ClearDescendantOwners(holder);
        }

        if (!reparentedInstance) instance.QueueFree();
        holder.Scale = Vector3.One * scale;
        holder.Position = -origin * scale;
        item.Root.AddChild(holder);
        item.Root.SetMeta("catalogId", catalogId);
        return true;
    }

    internal static bool TryReadHouseVariantModelPath(JsonElement parameters, string entityId, out string? modelPath)
    {
        modelPath = null;
        if (!parameters.TryGetProperty("modelPath", out var value)) return true;
        if (value.ValueKind != JsonValueKind.String)
        {
            GD.PushError($"authored-world: {entityId} modelPath must be a private generated house-variant GLB path.");
            return false;
        }

        var path = value.GetString()!;
        if (!IsHouseVariantModelPath(path))
        {
            GD.PushError($"authored-world: {entityId} modelPath must match {HouseVariantModelPathPrefix}<32 lowercase hex characters>.glb.");
            return false;
        }

        if (!ResourceLoader.Exists(path) && !global::Godot.FileAccess.FileExists(path))
        {
            GD.PushError($"authored-world: {entityId} modelPath refers to a missing generated house model.");
            return false;
        }

        modelPath = path;
        return true;
    }

    private static bool IsHouseVariantModelPath(string path)
    {
        const string suffix = ".glb";
        if (path.Length != HouseVariantModelPathPrefix.Length + 32 + suffix.Length
            || !path.StartsWith(HouseVariantModelPathPrefix, StringComparison.Ordinal)
            || !path.EndsWith(suffix, StringComparison.Ordinal)) return false;

        for (var index = HouseVariantModelPathPrefix.Length; index < HouseVariantModelPathPrefix.Length + 32; index++)
        {
            var character = path[index];
            if (!((character >= '0' && character <= '9') || (character >= 'a' && character <= 'f'))) return false;
        }

        return true;
    }

    private static bool IsCacheableGlbSubtree(Node root)
    {
        foreach (var node in DescendantsAndSelf(root))
        {
            if (node.Get("script").VariantType != Variant.Type.Nil || !string.IsNullOrEmpty(node.SceneFilePath))
                return false;
        }

        return true;
    }

    private static IEnumerable<Node> DescendantsAndSelf(Node root)
    {
        yield return root;
        foreach (var child in root.GetChildren())
            foreach (var descendant in DescendantsAndSelf(child))
                yield return descendant;
    }

    private static void SetDescendantOwners(Node root, Node? owner)
    {
        foreach (var child in root.GetChildren())
        {
            child.Owner = owner;
            SetDescendantOwners(child, owner);
        }
    }

    private static void ClearDescendantOwners(Node root) => SetDescendantOwners(root, null);

    /// <summary>
    /// A vegetation brush stroke (spec WORLD11): instances are derived from the
    /// stroke's seed, so the same data always grows the same plants, and the
    /// whole stroke is one entity (one undo step). Roads and the authored
    /// exclusion circles stay clear; the count kept out is recorded.
    /// </summary>
    private void BuildScatter(AuthoredObject item)
    {
        var p = item.Params;
        var radius = p.GetProperty("radius").GetSingle();
        var roadClearance = p.TryGetProperty("roadClearance", out var roadMargin) ? roadMargin.GetSingle() : .6f;
        var density = p.GetProperty("density").GetSingle();
        var seed = p.GetProperty("seed").GetUInt64();
        var models = p.GetProperty("catalogIds").EnumerateArray().Select(model => model.GetString()!).ToArray();
        var minScale = p.TryGetProperty("scaleMin", out var min) ? min.GetSingle() : .8f;
        var maxScale = p.TryGetProperty("scaleMax", out var max) ? max.GetSingle() : 1.2f;
        var excludes = p.TryGetProperty("exclude", out var exclude)
            ? exclude.EnumerateArray().Select(circle => (Center: new Vector2(circle[0].GetSingle(), circle[1].GetSingle()), Radius: circle[2].GetSingle())).ToArray()
            : [];
        var rng = new RandomNumberGenerator { Seed = seed };
        var count = Mathf.RoundToInt(Mathf.Pi * radius * radius * density);
        var center = item.Root.GlobalPosition;
        var kept = 0;
        var skipped = 0;
        for (var index = 0; index < count; index++)
        {
            var angle = rng.Randf() * Mathf.Tau;
            var distance = Mathf.Sqrt(rng.Randf()) * radius;
            var yaw = rng.RandfRange(0, 360);
            var size = rng.RandfRange(minScale, maxScale);
            var model = models[rng.RandiRange(0, models.Length - 1)];
            var at = new Vector2(center.X + Mathf.Cos(angle) * distance, center.Z + Mathf.Sin(angle) * distance);
            var road = Urman.Experiments.AgentBAct1.AgentBAct1HeightField.RoadInfo(at.X, at.Y);
            if (road.Distance < road.HalfWidth + roadClearance || excludes.Any(circle => at.DistanceTo(circle.Center) < circle.Radius))
            {
                skipped++;
                continue; // passages stay clear of the brush
            }

            var plant = new Node3D { Name = $"Plant{index}" };
            item.Root.AddChild(plant);
            plant.GlobalPosition = Ground(new Vector3(at.X, 0, at.Y));
            plant.RotationDegrees = new Vector3(0, yaw, 0);
            var holder = new AuthoredObject { Id = item.Id, Kind = "prop", Root = plant, Params = item.Params };
            BuildVisual(holder, model, size);
            kept++;
        }

        item.Root.SetMeta("scatterKept", kept);
        item.Root.SetMeta("scatterSkippedOnPassages", skipped);
    }

    // The visible object and its physical twin share one parent transform, so
    // moving or hiding the object always moves or removes its collision (WORLD13).
    private void BuildCollision(AuthoredObject item)
    {
        if (item.Root.GetNodeOrNull<Node3D>("Visual") is not { } visual) return;
        var catalogId = (string)item.Root.GetMeta("catalogId");
        var size = ReadVector(_catalog[catalogId], "size") * visual.Scale.X;
        var body = new StaticBody3D { Name = "Collision", CollisionLayer = 1u, CollisionMask = 0u };
        if (item.Params.TryGetProperty("collision", out var policy) && policy.GetString() == "surfaces")
        {
            // A complete household parcel contains empty yard and gate space.
            // Its catalogue bounding box cannot serve as a solid collision.
            var villageParcel = catalogId.Contains("villageparcel", StringComparison.Ordinal);
            if (!villageParcel) OpenYardGateway(visual);
            // Yard fences of every plot are rebuilt as one village-wide system along the real lot
            // lines (Act1ConnectedWorld.YardFences); the parcel's own short rails would double them.
            // A parcel squeezed into a narrow lot keeps its yard layout, but its house stays
            // full-size: the dwelling and outbuilding grow back about their own base to the
            // ordinary 0.9 kit scale (walls ~2.6 m, not a toy house).
            if (villageParcel && visual.Scale.X < .895f)
            {
                var toVisual = visual.GlobalTransform.AffineInverse();
                Aabb? Bounds(Node3D root)
                {
                    Aabb? result = null;
                    foreach (var mesh in root.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
                    {
                        if (mesh.Mesh is null || !mesh.Visible) continue;
                        var box = toVisual * mesh.GlobalTransform * mesh.GetAabb();
                        result = result is { } r ? r.Merge(box) : box;
                    }
                    return result;
                }
                if (Bounds(visual) is { } parcel)
                    foreach (var piece in visual.FindChildren("*", "Node3D", true, false).OfType<Node3D>()
                                 .Where(n => n.Name.ToString().EndsWith("_Dwelling", StringComparison.Ordinal)
                                     || n.Name.ToString().EndsWith("_Outbuilding", StringComparison.Ordinal)).ToArray())
                    {
                        piece.Scale *= .9f / visual.Scale.X;
                        // Keep the grown house inside its own parcel: shift it back from any edge.
                        if (Bounds(piece) is not { } extent) continue;
                        float Push(float lo, float hi, float min, float max) =>
                            lo < min ? min - lo : hi > max ? max - hi : 0f;
                        var shift = new Vector3(Push(extent.Position.X, extent.End.X, parcel.Position.X + .3f, parcel.End.X - .3f), 0,
                            Push(extent.Position.Z, extent.End.Z, parcel.Position.Z + .3f, parcel.End.Z - .3f));
                        piece.Position += piece.GetParent<Node3D>().Basis.Inverse() * shift;
                    }
            }
            if (villageParcel)
            {
                TimberHomeStyle.DressParcel(visual, item.Id, parcelWidth: size.X, street:
                    item.Params.TryGetProperty("address", out var parcelAddress)
                    && parcelAddress.TryGetProperty("street", out var parcelStreet) ? parcelStreet.GetString() : null);
                Act1ConnectedWorld.ArrangeHouseholdYard(visual, item.Id);
                foreach (var rail in visual.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>()
                             .Where(mesh => YardFenceMesh.IsMatch(mesh.Name.ToString())).ToArray())
                {
                    rail.Visible = false;
                    rail.SetMeta("suppressionReason", "yard fences rebuilt along lot lines");
                }
            }
            var faces = new List<Vector3>();
            var toRoot = item.Root.GlobalTransform.AffineInverse();
            foreach (var mesh in visual.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
            {
                if (mesh.Mesh is null || !mesh.IsVisibleInTree()) continue;
                var name = mesh.Name.ToString();
                if (new[] { "_Moss_", "_Sedge_", "_Shrub_", "_Branch_" }.Any(name.Contains)) continue;
                // Thin secondary trim sits on the structural opening. Leaving it
                // out of the triangle soup keeps door jambs and roof supports solid.
                if (mesh.HasMeta("exteriorJoineryDetail")) continue;
                var relative = toRoot * mesh.GlobalTransform;
                foreach (var vertex in mesh.Mesh.GetFaces()) faces.Add(relative * vertex);
            }
            if (faces.Count == 0) throw new InvalidOperationException("Surface collision has no visible source faces: " + item.Id);
            body.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = faces.ToArray() } });
            body.SetMeta("collisionPolicy", "actual static source triangles; open yard and gate spaces remain empty");
            body.SetMeta("sourceTriangleCount", faces.Count / 3);
        }
        else body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = new Vector3(0, size.Y / 2, 0) });
        item.Root.AddChild(body);
        item.Body = body;
        item.BodyLayer = body.CollisionLayer;
    }

    private InteractionTarget Target(AuthoredObject item, string interactionId, string prompt, string? dialogueId, Vector3 size)
    {
        var target = new InteractionTarget
        {
            Name = "Interaction",
            InteractionId = interactionId,
            Prompt = prompt,
            DialogueId = dialogueId ?? string.Empty,
            CollisionLayer = 4u,
            CollisionMask = 0u
        };
        target.SetMeta(AuthoredWorldPlot.AuthoredIdMeta, item.Id);
        target.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        // Interaction targets live under the zone host, which gates them by
        // zone; they follow the authored object through a remote transform.
        _interactionHost.AddChild(target);
        target.GlobalPosition = item.Root.GlobalPosition + new Vector3(0, size.Y / 2, 0);
        var follow = new RemoteTransform3D { Name = "InteractionFollow", Position = new Vector3(0, size.Y / 2, 0), UpdateRotation = false, UpdateScale = false };
        item.Root.AddChild(follow);
        follow.RemotePath = follow.GetPathTo(target);
        return target;
    }

    private void BuildTrigger(AuthoredObject item)
    {
        var size = ReadVector(item.Params, "size");
        var area = new Area3D { Name = "Trigger", CollisionLayer = 0u, CollisionMask = 2u | 1u, Monitoring = true };
        area.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = new Vector3(0, size.Y / 2, 0) });
        area.BodyEntered += body => OnTriggerEntered(item, body);
        area.BodyExited += body => item.Inside.Remove(body.GetInstanceId());
        item.Root.AddChild(area);
        item.Area = area;
    }

    private async void OnTriggerEntered(AuthoredObject item, Node3D body)
    {
        // Actor filter: only the player unless the author chose otherwise (TRIG02).
        if (Text(item.Params, "actor", "player") == "player" && !body.IsInGroup("player_controller")) return;
        if (!item.Inside.Add(body.GetInstanceId())) return;
        if (!item.Root.Visible || _bridge is null) return;
        var repeat = Text(item.Params, "repeat", "once-per-run");
        if (repeat == "once-per-run" && item.FiredThisRun) return;
        // The compiled interaction's own conditions decide whether it applies;
        // its occurrence is recorded by the kernel, so a repeat never pays twice.
        if (await _bridge.DispatchInteractionAsync(item.Params.GetProperty("interactionId").GetString()!))
        {
            item.FiredThisRun = true;
            GD.Print($"authored-world: trigger {item.Id} fired");
        }
    }

    /// <summary>Re-check a trigger when its step becomes active while the player already stands inside (TRIG05).</summary>
    private void RecheckInside(AuthoredObject item)
    {
        if (item.Area is null || !item.Params.TryGetProperty("countIfInside", out var inside) || !inside.GetBoolean()) return;
        foreach (var body in item.Area.GetOverlappingBodies())
        {
            item.Inside.Remove(body.GetInstanceId());
            OnTriggerEntered(item, body);
        }
    }

    // ---- story states ---------------------------------------------------------------

    private void ApplyStates()
    {
        if (!_activated) return;
        if (_bridge?.SelectRuntimeState() is not { ValueKind: JsonValueKind.Object } state)
        {
            return;
        }

        var player = GetTree().GetFirstNodeInGroup("player_controller") as Node3D;
        _blockedSolids.Clear();
        var triggerChanged = false;
        foreach (var item in _stateObjects)
        {
            var before = item.AppliedState;
            if (!TryApplyState(item, state, player)) _blockedSolids.Add(item);
            if (item.Area is not null && item.AppliedState != before) triggerChanged = true;
        }
        if (_initialProjection)
        {
            _stateObjects.RemoveAll(static item => item.States.ValueKind == JsonValueKind.Undefined);
            _initialProjection = false;
        }

        // A newly active trigger can synchronously dispatch an interaction
        // from RecheckInside. Preserve the post-trigger snapshot for routines.
        if (triggerChanged && _bridge?.SelectRuntimeState() is { ValueKind: JsonValueKind.Object } updated)
            state = updated;
        ApplyRoutines(state);
        ApplyAmbientPresence(player);
    }

    private void RetryBlockedSolids(Node3D? player)
    {
        // A transaction may have reverted a proposed solid since the last
        // physics frame. Resolve against the live state, never a saved pose.
        if (_bridge?.SelectRuntimeState() is not { ValueKind: JsonValueKind.Object } state) return;
        var kept = 0;
        for (var i = 0; i < _blockedSolids.Count; i++)
        {
            var item = _blockedSolids[i];
            if (!TryApplyState(item, state, player)) _blockedSolids[kept++] = item;
        }
        _blockedSolids.RemoveRange(kept, _blockedSolids.Count - kept);
    }

    private bool TryApplyState(AuthoredObject item, JsonElement state, Node3D? player)
    {
        JsonElement? chosen = null;
        if (item.States.ValueKind != JsonValueKind.Undefined)
        {
            foreach (var candidate in item.States.EnumerateArray())
            {
                if (!ContentRuleEngine.EvaluateAll(candidate.GetProperty("when"), state)) continue;
                chosen = candidate;
                break;
            }
        }

        var stateId = chosen?.GetProperty("id").GetString() ?? "base";
        if (stateId == item.AppliedState) return true;

        var visible = chosen is not { } visibleState || !visibleState.TryGetProperty("visible", out var visibleValue) || visibleValue.GetBoolean();
        var solid = visible && (chosen is not { } solidState || !solidState.TryGetProperty("collision", out var solidValue) || solidValue.GetBoolean());
        var position = chosen is { } placed && placed.TryGetProperty("position", out _) ? Ground(ReadVector(placed, "position")) : item.BasePosition;
        var yaw = chosen is { } turned && turned.TryGetProperty("yawDegrees", out var yawValue) ? yawValue.GetSingle() : item.BaseYaw;

        // Collision appearing on top of the player waits until they leave;
        // the player is never pushed or trapped by a story change (STATE05).
        if (solid && item.Body is not null && item.Body.CollisionLayer == 0 && player is not null
            && OverlapsBody(item, position, player.GlobalPosition)) return false;

        item.Root.Visible = visible;
        if (!_routines.ContainsKey(item.Id))
        {
            // A character with a routine is placed by the routine alone.
            item.Root.Position = position;
            item.Root.RotationDegrees = new Vector3(0, yaw, 0);
        }

        if (item.Body is not null) item.Body.CollisionLayer = solid ? item.BodyLayer : 0u;
        if (item.Target is not null)
        {
            item.Target.Visible = visible;
            item.Target.CollisionLayer = visible ? 4u : 0u;
        }

        if (item.Area is not null) item.Area.Monitoring = visible;
        item.AppliedState = stateId;
        RecheckInside(item);
        return true;
    }

    private bool OverlapsBody(AuthoredObject item, Vector3 position, Vector3 player)
    {
        var size = item.Body?.GetChild<CollisionShape3D>(0).Shape is BoxShape3D box ? box.Size : Vector3.One;
        var local = (player - position).Rotated(Vector3.Up, -Mathf.DegToRad(item.Root.RotationDegrees.Y));
        return Mathf.Abs(local.X) < size.X / 2 + .45f && Mathf.Abs(local.Z) < size.Z / 2 + .45f;
    }

    // ---- helpers ---------------------------------------------------------------------

    private static Vector3 Ground(Vector3 point) =>
        new(point.X, point.Y + AgentBAct1HeightField.CollisionGround(point.X, point.Z), point.Z);

    private static Vector3 ReadVector(JsonElement owner, string property) =>
        owner.TryGetProperty(property, out var value) ? AuthoredWorldPlot.ToVector3(value) : Vector3.Zero;

    private static string Text(JsonElement owner, string property, string fallback) =>
        owner.TryGetProperty(property, out var value) ? value.GetString() ?? fallback : fallback;

    private static string GroupKey(string name)
    {
        var parts = name.Split('_');
        return parts.Length > 1 && parts[1].Length > 0 && parts[1].All(char.IsDigit) ? $"{parts[0]}_{parts[1]}" : parts[0];
    }

    private static string SafeName(string id) => id[(id.LastIndexOf('/') + 1)..].Replace(":", "_").Replace(".", "_");
}
