using Godot;

namespace Urman.Godot;

/// <summary>
/// Presentation bridge for the fitted Rocketbox cast and the legacy Blender kits.
/// One authored character prefix is selected per NPC placement; the adapter
/// never creates physics bodies or owns dialogue/progression state.
/// </summary>
public static class GeneratedCharacterKitDressing
{
    public const string ScenePath = "res://assets/generated/urman_character_kit.glb";

    /// <summary>
    /// Legacy village kit retained for the uniformed officer. Individual
    /// residents are exported by tools/world/rocket_village.py.
    /// </summary>
    public const string HumanScenePath = "res://assets/generated/urman_character_kit_v2.glb";
    private static readonly HashSet<string> HumanPrefixes = new(StringComparer.Ordinal) { "Mansur", "Gulsina", "Naila", "TimurHazrat", "Alsu", "Rinat", "Resident", "Tamara", "PhoneGuy" };
    private static PackedScene? _humanKit;
    private static readonly Dictionary<string, PackedScene> ResidentScenes = new(StringComparer.Ordinal);
    private const int WinterFleece = 6;
    private const uint StreetSnowBounce = 1u << 8;

    // Keep the officer's authored uniform and catalogue seat. The three
    // pupils have independent bodies even though their story prefixes are shared.
    private static string? ResidentModel(string id, string prefix, bool sheltered) => (id, prefix) switch
    {
        ("police-duty-officer", _) => null,
        ("resident-kid-1", "PhoneGuy") => "Kid1",
        ("resident-kid-2", "Alsu") => "Kid2",
        ("resident-kid-3", "PhoneGuy") => "Kid3",
        // The F08 rig includes her long-sleeved fleece and its own fitted braid.
        (_, "Alsu") when (!VillageSeason.Winter || !sheltered) && VillageFabric.IsAlsu(id) => "AlsuSummer",
        _ => prefix
    };

    private static PackedScene LoadResident(string source)
    {
        if (!ResidentScenes.TryGetValue(source, out var scene) || !GodotObject.IsInstanceValid(scene))
            ResidentScenes[source] = scene = ResourceLoader.Load<PackedScene>(source);
        return scene;
    }

    public static bool UsesHumanKit(string prefix) => HumanPrefixes.Contains(prefix);

    /// <summary>
    /// VIS-044/VIS-103: the people a conversation camera actually holds at 1–2 m.
    /// Used to tag the close-camera skin response.
    /// </summary>
    public static readonly IReadOnlyCollection<string> HeroConversationPrefixes =
        new HashSet<string>(StringComparer.Ordinal) { "Mansur", "Gulsina", "Alsu", "TimurHazrat" };

    /// <summary>VIS-048 prototype: the woodpile resident has no authored resident ID.</summary>
    private const string GovernedDistantCharacterId = "background_resident";

    // Without a managed owner the cached PackedScene C#
    // wrapper can be collected between two loads while Godot still caches the
    // native scene; the next Load then swaps a dead GC handle ("Handle is not
    // initialized") and the NPC is not attached. Keep the wrapper alive.
    private static PackedScene? _kit;

    private const float Lod0End = 18f;
    private const float Lod0EndMargin = 2f;
    private const float Lod1Begin = 14f;
    private const float Lod1BeginMargin = 2f;
    private const float Lod1End = 48f;
    private const float Lod1EndMargin = 4f;

    /// <summary>Test-only: release the retained kit so shutdown leak checks stay clean.</summary>
    public static void ClearCacheForHeadlessTests()
    {
        _kit = null;
        _humanKit = null;
        ResidentScenes.Clear();
        HumanMaterials.Clear();
        VillageFabric.ClearCache();
        VillageGarmentMotion.ClearCache();
    }

    public static Node3D Attach(
        Node3D parent,
        string characterId,
        string prefix,
        Vector3 anchor,
        bool sheltered = false)
    {
        var human = UsesHumanKit(prefix);
        var model = human ? ResidentModel(characterId, prefix, sheltered) : null;
        var source = model != null ? $"res://assets/third_party/rocketbox/{model}.glb"
            : human ? HumanScenePath : ScenePath;
        // VIS-048 step 1: startup is measured in its own phases so a station receipt
        // can separate "the kit was loaded" from "this person is being animated".
        var startupBegin = Time.GetTicksUsec();
        var packed = model != null ? LoadResident(source) : human
            ? _humanKit is not null && GodotObject.IsInstanceValid(_humanKit) ? _humanKit : _humanKit = ResourceLoader.Load<PackedScene>(source)
            : _kit is not null && GodotObject.IsInstanceValid(_kit) ? _kit : _kit = ResourceLoader.Load<PackedScene>(source);
        if (packed is null)
        {
            throw new InvalidOperationException($"Generated character kit could not be loaded: {source}");
        }

        var loadedAt = Time.GetTicksUsec();
        var instance = packed.Instantiate<Node3D>();
        // Each placement needs one character. Other kit rigs are hidden below,
        // but retaining them also retains their skeletons and render instances.
        // Imported clips also carry rest tracks for the other kit rigs.
        // Give this instance its own selected clips before it enters the tree.
        foreach (var child in instance.GetChildren().OfType<Node3D>().ToArray())
        {
            var name = NodeName(child);
            if (name == $"{prefix}_Rig" || name == $"{prefix}_Anchor"
                || !(name.EndsWith("_Rig", StringComparison.Ordinal) || name.EndsWith("_Anchor", StringComparison.Ordinal))) continue;
            instance.RemoveChild(child);
            child.Free();
        }
        foreach (var player in instance.FindChildren("*", nameof(AnimationPlayer), true, false).OfType<AnimationPlayer>())
        {
            player.Autoplay = "";
            foreach (var libraryName in player.GetAnimationLibraryList())
            {
                var sourceLibrary = player.GetAnimationLibrary(libraryName);
                var selectedLibrary = new AnimationLibrary();
                foreach (var clipName in sourceLibrary.GetAnimationList())
                {
                    var name = clipName.ToString();
                    if (name != "RESET" && !name.StartsWith($"{prefix}_", StringComparison.Ordinal)) continue;
                    var clip = (Animation)sourceLibrary.GetAnimation(clipName).Duplicate();
                    for (var track = clip.GetTrackCount() - 1; track >= 0; track--)
                    {
                        var path = clip.TrackGetPath(track);
                        if (path.GetNameCount() == 0) continue;
                        var rootName = path.GetName(0).ToString();
                        if (rootName != $"{prefix}_Rig" && rootName != $"{prefix}_Anchor"
                            && (rootName.EndsWith("_Rig", StringComparison.Ordinal) || rootName.EndsWith("_Anchor", StringComparison.Ordinal)))
                            clip.RemoveTrack(track);
                    }
                    selectedLibrary.AddAnimation(clipName, clip);
                }
                player.RemoveAnimationLibrary(libraryName);
                player.AddAnimationLibrary(libraryName, selectedLibrary);
            }
        }
        var clipsSelectedAt = Time.GetTicksUsec();
        instance.Name = $"GeneratedCharacterKit_{characterId}";
        instance.SetMeta("assetSource", source);
        instance.SetMeta("characterKit", human ? "human-v2" : "procedural-v1");
        instance.SetMeta("characterId", characterId);
        instance.SetMeta("characterPrefix", prefix);
        instance.SetMeta("sheltered", sheltered);
        var bench = (characterId, prefix) is ("resident-sq1-sitter", "Gulsina") or ("resident-lookout-sitter", "Mansur");
        if (bench)
        {
            instance.SetMeta("fittedBench", true);
            // Random leg lengths would change the measured seat-to-sole distance.
            instance.SetMeta("proportionVariant", true);
        }
        if (!human) FitLegacyPortrait(instance, prefix);
        instance.SetMeta("lodPolicy", "LOD0 0-18m; LOD1 14-48m; self-fade");
        instance.SetMeta("collisionPolicy", "no character collision meshes; interaction targets and zone colliders own physics");
        parent.AddChild(instance);

        var winterFleece = model == "AlsuSummer" && VillageSeason.Winter;
        if (winterFleece) FitAlsuKnit(instance);
        var meshes = instance
            .FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false)
            .OfType<MeshInstance3D>()
            .ToArray();
        // The three schoolchildren share walk cycles with the villagers,
        // but have their own skinned heads, gaze, expressions and far meshes.
        var portrait = (characterId, prefix) switch
        {
            ("resident-kid-1", "PhoneGuy") or ("resident-kid-2", "Alsu") => "Kid",
            ("resident-kid-3", "PhoneGuy") => "Older",
            _ => ""
        };
        var selected = meshes
            .Where(mesh => NodeName(mesh).StartsWith($"{prefix}_", StringComparison.Ordinal))
            .Where(mesh => NodeName(mesh).Contains("_LOD0", StringComparison.Ordinal)
                           || NodeName(mesh).Contains("_LOD1", StringComparison.Ordinal))
            .ToArray();
        if (selected.Length == 0)
        {
            instance.QueueFree();
            throw new InvalidOperationException($"Generated character prefix '{prefix}' selected no meshes.");
        }
        if (model != null)
        {
            instance.SetMeta("rocketbox", model);
            // The authored placement already scales its walker to 80–84%.
            // Compensate on the model, leaving the actor and route untouched.
            if (portrait.Length != 0)
                instance.GetNode<Node3D>($"{prefix}_Rig").Scale = Vector3.One *
                    (model switch { "Kid1" => 1.15f, "Kid2" => 1.17f, _ => 1.22f });
        }
        var lead = prefix == "Alsu" && VillageFabric.IsAlsu(characterId);
        // Preserve the full head and private role costumes. Background
        // walkers already have a separate hair mesh below the winter hat.
        bool summerWalker = VillageSeason.Summer && prefix == "Resident" && !sheltered
            && selected.Any(mesh => NodeName(mesh).Contains("_Hair_LOD0", StringComparison.Ordinal));
        var coatDye = summerWalker ? (TimberHomeStyle.StableHash(characterId) % 5) switch
        {
            0 => "526253", 1 => "865043", 2 => "476677", 3 => "967e57", _ => "675968"
        } : null;
        int outfit = winterFleece ? WinterFleece : model == "AlsuSummer" ? AlsuOutfit() : -1;
        if (outfit >= 0) instance.SetMeta("alsuOutfit", outfit);
        foreach (var mesh in meshes)
        {
            var name = NodeName(mesh);
            var isSelected = selected.Contains(mesh);
            var piece = string.Empty;
            if (isSelected && model != null)
            {
                piece = name.Split('_')[1];
                isSelected = piece switch
                {
                    "Knit" => VillageSeason.Winter && !sheltered,
                    "Comb" or "Wisps" when winterFleece => false,
                    "Hoodie" or "Hood" or "Cord" or "HoodBraid" => outfit >= 3,
                    "Top" or "Tee" or "Forearms" or "Braid" when outfit >= 0 => outfit < 3,
                    "BenchSkirt" => bench,
                    "Skirt" => !bench,
                    _ => true
                };
            }
            else if (isSelected && human)
            {
                piece = name.Split('_')[1];
                isSelected = !piece.StartsWith("BenchCoat", StringComparison.Ordinal)
                    && !piece.StartsWith("Lead", StringComparison.Ordinal)
                    && !(lead && piece is "WinterWrap" or "Hat")
                    && !(summerWalker && piece == "Hat") && !(prefix == "Tamara" && piece == "FaceBrows")
                    && VillageFabric.WearLayer(prefix, piece, characterId, sheltered);
                if (piece.EndsWith("FaceBrows", StringComparison.Ordinal) || piece.EndsWith("FaceEyes", StringComparison.Ordinal))
                    isSelected &= piece == portrait + "FaceBrows" || piece == portrait + "FaceEyes";
                if ((prefix is "PhoneGuy" or "Alsu") && piece.EndsWith("Hair", StringComparison.Ordinal))
                    isSelected &= piece == portrait + "Hair";
            }
            mesh.Visible = isSelected;
            mesh.SetMeta("generatedCharacterVisible", mesh.Visible);
            if (!mesh.Visible)
            {
                continue;
            }

            ConfigureVisibilityRange(mesh);
            if (winterFleece) mesh.Layers |= StreetSnowBounce;
            if (model != null) DressResident(mesh, model, piece, prefix, outfit);
            else if (human) ApplyHumanMaterials(mesh, prefix, characterId, piece, sheltered, coatDye);
            else ApplyPainterlyMaterial(mesh, prefix, sheltered);
        }
        if (!human) FitLegacyClothes(selected, characterId, prefix);
        var dressedAt = Time.GetTicksUsec();

        var lod0 = selected.Count(mesh => mesh.Visible && NodeName(mesh).Contains("_LOD0", StringComparison.Ordinal));
        var lod1 = selected.Count(mesh => mesh.Visible && NodeName(mesh).Contains("_LOD1", StringComparison.Ordinal));
        if (lod0 == 0 || lod1 == 0)
        {
            instance.QueueFree();
            throw new InvalidOperationException($"Generated character prefix '{prefix}' requires both LOD0 and LOD1 (got {lod0}/{lod1}).");
        }

        var anchorNode = instance
            .FindChildren("*", nameof(Node3D), recursive: true, owned: false)
            .OfType<Node3D>()
            .FirstOrDefault(node => NodeName(node) == $"{prefix}_Anchor");
        if (anchorNode is null)
        {
            instance.QueueFree();
            throw new InvalidOperationException($"Generated character prefix '{prefix}' has no ground anchor.");
        }

        var animationPlayer = FindAnimationPlayer(instance, prefix);
        if (animationPlayer is null)
        {
            instance.QueueFree();
            throw new InvalidOperationException(
                $"Generated character prefix '{prefix}' has no AnimationPlayer with '{prefix}_Idle' and '{prefix}_Tension'.");
        }

        var idleClip = bench && animationPlayer.HasAnimation($"{prefix}_Bench")
            ? $"{prefix}_Bench" : $"{prefix}_Idle";
        if (human)
        {
            // The human kit's clips are loops from the animation library; the
            // glTF carries no loop flag, so an idle otherwise froze after one pass.
            foreach (var suffix in new[] { "Idle", "Tension", "Talk", "Walk", "Bench" })
                if (animationPlayer.HasAnimation($"{prefix}_{suffix}"))
                    animationPlayer.GetAnimation($"{prefix}_{suffix}").LoopMode = Animation.LoopModeEnum.Linear;
        }
        animationPlayer.Play(idleClip);
        if (model != null)
        {
            var portraitMesh = selected.Single(m => NodeName(m) == $"{prefix}_FaceEyes_LOD0");
            var lashes = selected.FirstOrDefault(m => NodeName(m) == $"{prefix}_Hair_LOD0" && m.GetBlendShapeCount() == 12);
            instance.AddChild(new VillageExpression(portraitMesh, lashes ?? portraitMesh, animationPlayer,
                TimberHomeStyle.StableHash(characterId), portrait.Length != 0, lead));
        }
        else if (human && selected.FirstOrDefault(part => part.Visible && part.GetBlendShapeCount() == 8) is { } face
            && selected.FirstOrDefault(part => part.Visible && part.GetBlendShapeCount() == 7) is { } eyes)
            instance.AddChild(new VillageExpression(face, eyes, animationPlayer, TimberHomeStyle.StableHash(characterId),
                portrait.Length != 0, prefix == "Alsu" && lead));
        // Visible idle life is carried by the authored clip itself, which needs
        // the exported skin to reach the bones (see the skinning note in
        // tools/blender/generate_character_kit.py). Callers that drive their own
        // sway may stop the player after Attach. The neighbour by the woodpile
        // keeps the idle clip and blends a brief look over it.
        // Attach can run while a zone is still being assembled off-tree (for
        // example in the scene smoke test), so persist a stable node name
        // rather than calling GetPath before the instance enters SceneTree.
        instance.SetMeta("animationPlayer", animationPlayer.Name);
        instance.SetMeta("animationClips", $"{idleClip},{prefix}_Tension");
        instance.SetMeta("animationClip", idleClip);
        instance.SetMeta("animationStatus", "godot-animationplayer-idle-playing");
        AlignAnchor(instance, anchorNode, anchor);
        // The human kit's anchor is measured from its standing soles, so every
        // person built from it stands on the ground, not only those whose
        // staging grounds them explicitly.
        if (human) GroundSolesOnAnchor(instance);
        if (model == null && human && !bench)
            VillageGarmentMotion.Attach(instance, selected, characterId, prefix, sheltered || prefix == "TimurHazrat");
        instance.SetMeta("visibleMeshCount", lod0 + lod1);
        instance.SetMeta("lod0Count", lod0);
        instance.SetMeta("lod1Count", lod1);
        instance.SetMeta("generatedCharacterStatus", "godot-visibility-ranges-integrated");
        instance.SetMeta("anchor", anchor);
        instance.SetMeta("anchorReference", anchorNode.Name);
        instance.SetMeta("characterFocus", HeroConversationPrefixes.Contains(prefix) ? "hero-dialogue" : "cast");
        // VIS-048: startup receipt, in its own phases, separate from the steady-state
        // counters the governor below reports when its work state changes.
        instance.SetMeta("kitLoadMicroseconds", (long)(loadedAt - startupBegin));
        instance.SetMeta("kitClipSelectionMicroseconds", (long)(clipsSelectedAt - loadedAt));
        instance.SetMeta("kitMaterialMicroseconds", (long)(dressedAt - clipsSelectedAt));
        instance.SetMeta("kitStartupMicroseconds", (long)(Time.GetTicksUsec() - startupBegin));
        // Background residents have no dialogue target or quest ownership. Their
        // authored routines continue to move and change presentation state; the
        // governor only stops their mixer beyond the visual LOD and yields if a
        // routine starts a different clip while it is stopped.
        if (characterId == GovernedDistantCharacterId
            || characterId.StartsWith("resident-", StringComparison.Ordinal))
            AttachDistantWorkGovernor(instance, animationPlayer, idleClip);
        // Keep the selected imported surfaces and their authored proportions.
        // CodePerson hid these meshes with Layers=0 and replaced the adult
        // character with procedural parts; pose/clip owners remain unchanged.
        instance.SetMeta("characterPresentation", "imported-kit-meshes");
        return instance;
    }

    private static void FitAlsuKnit(Node3D instance)
    {
        var rig = instance.FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>().Single();
        var mount = new BoneAttachment3D { Name = "WinterCap", BoneName = "Head" };
        rig.AddChild(mount);
        // The turned cuff and crown are rigid. Refit both LODs in Alsu's bind
        // pose and follow her head, without bringing across another skin.
        var fit = rig.GetBoneGlobalRest(rig.FindBone("Head")).AffineInverse()
            * new Transform3D(Basis.FromScale(new(1.12f, 1.18f, 1.28f)), new(0, .049f, .006f));
        var source = LoadResident("res://assets/third_party/rocketbox/Kid2.glb").Instantiate<Node3D>();
        try
        {
            foreach (var cap in source.FindChildren("Alsu_Knit_LOD*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
                mount.AddChild(new MeshInstance3D { Name = cap.Name, Mesh = cap.Mesh, Transform = fit });
        }
        finally { source.Free(); }
        instance.AddChild(new OmniLight3D
        {
            Name = "SnowBounce", Position = new(-.45f, 1.36f, 1.15f),
            LightColor = new("fff0df"), LightEnergy = .55f, LightSpecular = .12f,
            LightCullMask = StreetSnowBounce, OmniRange = 2.25f, DistanceFadeEnabled = true,
            DistanceFadeBegin = 5f, DistanceFadeLength = 3f
        });
    }

    // Pick once when the village is built. Story lighting may shift during
    // a conversation, so never re-roll the wardrobe on a light transition.
    private static int AlsuOutfit() => (VillageSeason.Scene, VillageSeason.Light) switch
    {
        (VillageSeason.Setting.Lanterns, VillageSeason.Lighting.Day) => 5,
        (VillageSeason.Setting.Lanterns, _) => 4,
        (VillageSeason.Setting.Tea, VillageSeason.Lighting.Night) => 4,
        (_, VillageSeason.Lighting.Night) => 3,
        (VillageSeason.Setting.Tea, VillageSeason.Lighting.Story) => 2,
        (_, VillageSeason.Lighting.Day) => 1,
        _ => 0
    };

    private static Material Streetwear(StandardMaterial3D original, int outfit, string piece)
    {
        var cloth = new ShaderMaterial {
            Shader = ResourceLoader.Load<Shader>("res://assets/third_party/rocketbox/alsu_cloth.gdshader")
        };
        var color = outfit switch {
            0 => "201e26", 1 => "efdabe", 2 => "ab96c7",
            3 => "17423a", 4 => "432237", WinterFleece => "83374a", _ => "bdc1ce"
        };
        cloth.SetShaderParameter("dye", new Color(color));
        cloth.SetShaderParameter("fleece", outfit >= 3);
        if (outfit != WinterFleece && piece is "Top" or "Hoodie")
        {
            cloth.SetShaderParameter("printed", true);
            cloth.SetShaderParameter("tile", new Vector2(outfit % 3, outfit / 3));
            cloth.SetShaderParameter("prints", ResourceLoader.Load<Texture2D>(
                "res://assets/third_party/rocketbox/alsu_prints.svg"));
        }
        if (original.AlbedoTexture != null) cloth.SetShaderParameter("jersey", original.AlbedoTexture);
        return cloth;
    }

    private static void DressResident(MeshInstance3D mesh, string model, string piece, string prefix, int outfit)
    {
        var face = piece == "FaceEyes";
        for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            bool cloth = outfit >= 0 && piece is "Top" or "Tee" or "Hoodie" or "Hood";
            var key = $"rocket/{model}/{piece}/{i}/{(cloth ? outfit : -1)}";
            if (!HumanMaterials.TryGetValue(key, out var mat))
            {
                var original = (StandardMaterial3D)mesh.Mesh.SurfaceGetMaterial(i);
                var surface = face ? SoftSkinResponse(original, prefix) : (StandardMaterial3D)original.Duplicate();
                surface.VertexColorUseAsAlbedo = true;
                surface.VertexColorIsSrgb = false;
                surface.MetallicSpecular = face ? .16f : .22f;
                surface.Roughness = face ? .74f : .81f;
                if (prefix == "Mansur" && piece == "Beard")
                {
                    // Keep the glTF's per-vertex strand variation while muting its chalk-white default.
                    surface.AlbedoColor = new Color(.70f, .66f, .58f);
                    surface.Roughness = .92f;
                    surface.MetallicSpecular = .12f;
                }
                if (piece is "Silver" or "Comb")
                {
                    surface.Metallic = .62f;
                    surface.MetallicSpecular = .68f;
                    surface.Roughness = .25f;
                }
                var atlas = model switch
                {
                    "Mansur" or "Gulsina" => "elders",
                    "TimurHazrat" => "timur",
                    "Kid1" or "Kid2" or "Kid3" or "Rinat" => "family",
                    "Alsu" or "AlsuSummer" => "alsu",
                    _ => null
                };
                mat = surface;
                if (cloth) mat = Streetwear(original, outfit, piece);
                else if (atlas == "alsu" && piece is "Braid" or "Wisps" or "HoodBraid")
                {
                    mat = new ShaderMaterial {
                        Shader = ResourceLoader.Load<Shader>("res://assets/third_party/rocketbox/alsu_hair.gdshader")
                    };
                }
                else if (face && atlas != null)
                {
                    var portrait = new ShaderMaterial {
                        Shader = ResourceLoader.Load<Shader>("res://assets/third_party/rocketbox/portrait.gdshader")
                    };
                    portrait.SetShaderParameter("skin_map", original.AlbedoTexture);
                    portrait.SetShaderParameter("liner", atlas == "alsu");
                    portrait.SetShaderParameter("portrait", ResourceLoader.Load<Texture2D>(
                        $"res://assets/textures/characters/volga_{atlas}.png"));
                    mat = portrait;
                }
                HumanMaterials[key] = mat;
            }
            mesh.SetSurfaceOverrideMaterial(i, mat);
        }
        if (face) mesh.SetMeta("softSkinResponse", HeroConversationPrefixes.Contains(prefix) ? "hero" : "cast");
        if (piece == "Body") SetClothAnchorMeta(mesh, true);
        mesh.SetMeta("painterlyMaterial", "skinned resident");
    }

    private static void FitLegacyClothes(MeshInstance3D[] pieces, string characterId, string prefix)
    {
        // CouncilWitness also supplies the articulated first-person body and camera feed.
        // Only these four later-chapter placements use the standing costume.
        if (characterId is not ("council-witness" or "archive-clerk" or "council-elder" or "pact-keeper")) return;
        Aabb Rest(string part) => pieces.First(m => NodeName(m) == $"{prefix}_{part}_LOD0").Mesh.GetAabb();
        var body = Rest("Body");
        var left = Rest("BootLeft").GetCenter().X;
        var right = Rest("BootRight").GetCenter().X;
        var centre = new Vector3((right + left) * .5f, 0, 0);
        var stance = (right - left) * .5f;
        var heavy = prefix is "CouncilElder" or "PactKeeper";
        var witness = prefix == "CouncilWitness";
        static float Ramp(float x, float lo, float hi)
        {
            float t = Mathf.Clamp((x - lo) / (hi - lo), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        foreach (var mesh in pieces)
        {
            var part = NodeName(mesh).Split('_')[1];
            if (part == "CoatHem")
            {
                // Both body meshes already have a closed hem. The separate rigid band
                // protrudes under the seat of the coat when the spine turns.
                mesh.Visible = false;
                mesh.SetMeta("generatedCharacterVisible", false);
                continue;
            }
            bool sleeve = part.StartsWith("Sleeve", StringComparison.Ordinal);
            bool cuff = part.StartsWith("ShoulderCuff", StringComparison.Ordinal);
            bool hand = part.StartsWith("HeadHand", StringComparison.Ordinal);
            bool trouser = part.StartsWith("Trouser", StringComparison.Ordinal);
            if (!(sleeve || cuff || hand || trouser || part is "BootLeft" or "BootRight" or "Body" or "CoatFrontPlacket" or "ScarfBand")
                || mesh.Mesh is not ArrayMesh source) continue;

            Vector3 Fit(Vector3 p)
            {
                float x = p.X, y = p.Y, z = p.Z, side = Mathf.Sign(x);
                float t = (y - body.Position.Y) / body.Size.Y;
                if (part is "Body" or "CoatFrontPlacket")
                {
                    float waist = Ramp(t, 0, .33f) * (1 - Ramp(t, .33f, .68f));
                    float flare = 1 - Ramp(t, .02f, .36f), shoulder = Ramp(t, .68f, .94f);
                    float radius = x / (body.Size.X * .5f);
                    x *= .94f + .075f * flare - .057f * waist + .027f * shoulder;
                    z *= .98f + .12f * flare - .07f * waist - .10f * shoulder + (heavy ? .05f : 0f);
                    z += .008f * waist - .017f * shoulder;
                    if (part == "Body")
                        y += flare * (.006f * Mathf.Cos(x * 36) - .012f) - .023f * shoulder * radius * radius;
                    else { z += .004f; y -= .008f * shoulder; }
                }
                else if (part == "ScarfBand")
                {
                    float neck = body.End.Y;
                    x *= 1 - .08f * Ramp(y, neck, neck + .085f);
                    z *= .86f;
                    y = neck + (y - neck) * .85f - .21f * Mathf.Max(0, z) - .085f * x - .004f;
                }
                else if (trouser)
                {
                    // Tuck the upper leg under the coat and the ankle into its boot.
                    float thigh = Ramp(y, .13f, .8f), tuck = Ramp(y, .47f, .86f), ankle = 1 - Ramp(y, .1f, .31f);
                    float width = .98f - .045f * thigh - .21f * tuck - .12f * ankle;
                    x = side * (.119f - .025f * thigh - .024f * tuck + width * (Mathf.Abs(x) - stance + .009f));
                    z *= .94f - .315f * tuck - .19f * ankle;
                    z += .012f * Mathf.Sin((y - .2f) * 10) + .013f * ankle - .004f * tuck;
                    if (witness) // This cut alone has a sharply offset knee ring.
                        z = z * (1 - .12f * Ramp(y, .1f, .3f))
                            - .023f * Mathf.Cos((y - .47f) * 17) * Ramp(y, .11f, .27f) * (1 - Ramp(y, .47f, .69f));
                }
                else if (sleeve || cuff || hand)
                {
                    float shoulder = Ramp(t, .53f, .98f), wrist = 1 - Ramp(t, .15f, .55f);
                    x += side * (.022f * wrist + .009f - .018f * shoulder);
                    z += (witness ? .041f : .074f) * wrist - .024f + .015f * shoulder;
                    if (sleeve) y -= .024f * shoulder;
                    if (cuff)
                    {
                        x = side * (.248f + .86f * (Mathf.Abs(x) - .248f));
                        z = .86f * z + .008f;
                        y += .003f;
                    }
                    if (hand)
                    {
                        x = side * (.258f + .84f * (Mathf.Abs(x) - .258f));
                        z = .8f * z + .012f;
                    }
                }
                else x -= side * (stance - .119f);
                return new(x, y, z);
            }

            var result = new ArrayMesh();
            for (int surface = 0; surface < source.GetSurfaceCount(); surface++)
            {
                using var arrays = source.SurfaceGetArrays(surface);
                var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                for (int i = 0; i < vertices.Length; i++)
                {
                    var p = vertices[i] - centre;
                    var fitted = Fit(p);
                    var n = normals[i];
                    // Transform a tangent pair with the local deformation. Work in
                    // actor coordinates so the bind board offset cannot erase small deltas.
                    var u = (Mathf.Abs(n.X) < .9f ? Vector3.Right : Vector3.Up).Cross(n).Normalized() * .0001f;
                    var normal = (Fit(p + u) - fitted).Cross(Fit(p + n.Cross(u)) - fitted);
                    normals[i] = normal.Normalized();
                    vertices[i] = fitted + centre;
                }
                arrays[(int)Mesh.ArrayType.Vertex] = vertices;
                arrays[(int)Mesh.ArrayType.Normal] = normals;
                using var lods = Act1ConnectedWorld.MosqueSockSurfaceLods(source, surface);
                result.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, lods: lods,
                    flags: source.SurfaceGetFormat(surface) & Mesh.ArrayFormat.FlagUse8BoneWeights);
                result.SurfaceSetMaterial(surface, source.SurfaceGetMaterial(surface));
            }
            mesh.Mesh = result;
        }
    }

    private static void FitLegacyPortrait(Node3D instance, string prefix)
    {
        // The old kit contains both the sculpted head with its own eyes and
        // an earlier set of stand-in features. Remove the latter before the
        // surveillance camera can turn all head pieces back on.
        foreach (var mesh in instance.FindChildren($"{prefix}_*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            var piece = NodeName(mesh).Split('_')[1];
            if (piece is "FaceEyeIrisL" or "FaceEyeIrisR" or "FaceEyeWhiteL" or "FaceEyeWhiteR"
                or "FaceNoseBridge" or "FaceNoseTip" or "FaceMouthLine" or "EarL" or "EarR")
            {
                mesh.Free();
                continue;
            }
            if (piece != "Hat" || mesh.Mesh is not ArrayMesh source) continue;
            // The skinned hat shares a bind board with the other actors.
            // Narrow it around this head, keeping the skin weights and both LODs.
            var bounds = source.GetAabb();
            var pivot = new Vector3(bounds.GetCenter().X, bounds.Position.Y, 0f);
            var fit = new Vector3(.625f, .62f, .76f);
            var result = new ArrayMesh();
            for (int surface = 0; surface < source.GetSurfaceCount(); surface++)
            {
                using var arrays = source.SurfaceGetArrays(surface);
                var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                for (int i = 0; i < vertices.Length; i++)
                {
                    vertices[i] = pivot + (vertices[i] - pivot) * fit + new Vector3(0, -.04f, -.014f);
                    normals[i] = (normals[i] / fit).Normalized();
                }
                arrays[(int)Mesh.ArrayType.Vertex] = vertices;
                arrays[(int)Mesh.ArrayType.Normal] = normals;
                using var lods = Act1ConnectedWorld.MosqueSockSurfaceLods(source, surface);
                result.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, lods: lods,
                    flags: source.SurfaceGetFormat(surface) & Mesh.ArrayFormat.FlagUse8BoneWeights);
                result.SurfaceSetMaterial(surface, source.SurfaceGetMaterial(surface));
            }
            mesh.Mesh = result;
        }
    }

    // The room can be posed before the staged village has registered its
    // conversation actors. Keep the standing yaw for that late registration.
    internal const string FamilyStandingYaw = "familyStandingYaw";

    internal static void SetFamilySeated(Node3D actor, bool seated)
    {
        if (actor.HasMeta(FamilyStandingYaw) == seated
            || actor.GetMeta("characterId", "").AsString() is not ("gulsina" or "mansur")) return;
        var prefix = actor.GetMeta("characterPrefix").AsString();
        if (StartClip(actor, seated ? "Bench" : "Idle", 0) is not { } player) return;
        if (seated)
        {
            actor.SetMeta(FamilyStandingYaw, actor.Rotation.Y);
            if (actor.GetParent()?.GetParent() is StyleBenchmarkZone home && home.GetParent() is Act1ConnectedWorld world)
                world.StopFamilyTurn(actor);
        }
        else actor.RemoveMeta(FamilyStandingYaw);

        if (prefix == "Gulsina")
        {
            foreach (MeshInstance3D skirt in actor.FindChildren("Gulsina_*Skirt_LOD*", nameof(MeshInstance3D), true, false))
            {
                var folded = NodeName(skirt).StartsWith("Gulsina_BenchSkirt_", StringComparison.Ordinal);
                if (folded && seated && !skirt.HasMeta("visibilityRange"))
                {
                    // This cut was hidden when the standing wardrobe was dressed.
                    ConfigureVisibilityRange(skirt);
                    DressResident(skirt, prefix, "BenchSkirt", prefix, -1);
                }
                skirt.Visible = folded == seated;
                skirt.SetMeta("generatedCharacterVisible", skirt.Visible);
            }
        }
        if (actor.FindChild("NpcSoleSupport", true, false) is NpcSoleSupport support)
        {
            support.Active = !seated;
            if (seated)
                foreach (Decal shade in actor.FindChildren("BootShade*", nameof(Decal), false, false))
                    shade.Visible = false;
        }
        // Both seated takes use the same motion. Offset them once, before the
        // first rendered frame, without restarting either at each refresh.
        player.Seek(seated && prefix == "Mansur" ? player.CurrentAnimationLength * .43 : 0, update: true);
    }

    internal static void LookAtFamilyPrint(Node3D actor, Camera3D view, bool reducedMotion)
    {
        if (!actor.HasMeta(FamilyStandingYaw)
            || actor.FindChild("Gulsina_FaceEyes_LOD0", true, false) is not MeshInstance3D face
            || face.GetNodeOrNull<Skeleton3D>(face.Skeleton) is not { } rig) return;
        var head = rig.FindBone("Head");
        if (head < 0 || rig.GetBoneParent(head) < 0) return;
        if (rig.GetNodeOrNull<FamilyReplyGlance>("FamilyReplyGlance") is not { } glance)
        {
            glance = new FamilyReplyGlance { Name = "FamilyReplyGlance", Active = false };
            rig.AddChild(glance);
        }
        glance.Focus(actor, view, head, reducedMotion);
    }

    /// <summary>
    /// Select one of the authored presentation clips without touching runtime
    /// narrative state. The caller supplies the suffix used by the Blender
    /// source (for example, <c>Idle</c> or <c>Tension</c>).
    /// </summary>
    public static bool PlayClip(Node3D instance, string clipSuffix, double blendSeconds = -1) =>
        StartClip(instance, clipSuffix, blendSeconds) is not null;

    private static AnimationPlayer? StartClip(Node3D instance, string clipSuffix, double blendSeconds)
    {
        var prefix = instance.GetMeta("characterPrefix").AsString();
        if (prefix.Length == 0 || clipSuffix.Length == 0)
        {
            return null;
        }

        if (clipSuffix == "Idle" && instance.HasMeta("fittedBench")) clipSuffix = "Bench";
        var clip = $"{prefix}_{clipSuffix}";
        var player = FindAnimationPlayer(instance, prefix);
        if (player is null || !player.HasAnimation(clip))
        {
            return null;
        }

        player.Play(clip, blendSeconds);
        instance.SetMeta("animationClip", clip);
        instance.SetMeta("animationStatus", $"godot-animationplayer-{clipSuffix.ToLowerInvariant()}-playing");
        return player;
    }

    private static void ConfigureVisibilityRange(MeshInstance3D mesh)
    {
        mesh.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
        if (NodeName(mesh).Contains("_LOD1", StringComparison.Ordinal))
        {
            mesh.VisibilityRangeBegin = Lod1Begin;
            mesh.VisibilityRangeBeginMargin = Lod1BeginMargin;
            mesh.VisibilityRangeEnd = Lod1End;
            mesh.VisibilityRangeEndMargin = Lod1EndMargin;
            mesh.SetMeta("visibilityRange", "14-48m");
        }
        else
        {
            mesh.VisibilityRangeBegin = 0f;
            mesh.VisibilityRangeBeginMargin = 0f;
            mesh.VisibilityRangeEnd = Lod0End;
            mesh.VisibilityRangeEndMargin = Lod0EndMargin;
            mesh.SetMeta("visibilityRange", "0-18m");
        }
    }

    /// <summary>
    /// VIS-102: one soft material response for every face the game shows, so no
    /// character reads as an asset-pack plastic mannequin and none reads as a skin
    /// scan. Soft diffuse with skin scattering and only a broad faint specular, and — the part that actually removes
    /// the photoreal smell — the authored normal map is held down to a third of its
    /// strength. Pores are not the target; the skull's form and the light are
    /// (VIS-044, VIS-103), so the face must survive a grayscale close-up.
    /// </summary>
    private const float SkinRoughness = .74f;
    private const float SkinScanDetailCeiling = .35f;

    internal static StandardMaterial3D SoftSkinResponse(StandardMaterial3D source, string prefix)
    {
        var face = (StandardMaterial3D)source.Duplicate();
        // P2 / VIS-102/103: a soft, living face rather than a banded toon mask. Burley
        // diffuse turns the light smoothly over brow, cheek and jaw; screen-space
        // skin scattering warms the terminator and softens the shadow side; a faint
        // broad specular and rim keep the head readable against any wall.
        face.DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Burley;
        face.SpecularMode = BaseMaterial3D.SpecularModeEnum.SchlickGgx;
        face.Roughness = SkinRoughness;
        face.MetallicSpecular = .16f;
        face.Metallic = 0f;
        face.SubsurfScatterEnabled = true;
        face.SubsurfScatterSkinMode = true;
        face.SubsurfScatterStrength = .32f;
        face.RimEnabled = true;
        face.Rim = .12f;
        face.RimTint = .6f;
        // A full-strength scan normal makes the CC0 head answer light with pores
        // instead of with brow, nose, cheek and jaw. Cap it, keep the map.
        // Godot 4 calls the normal map's strength `normal_scale` (BaseMaterial3D.NormalScale).
        if (face.NormalEnabled && face.NormalScale > SkinScanDetailCeiling)
            face.NormalScale = SkinScanDetailCeiling;
        face.SetMeta("softSkinResponse", HeroConversationPrefixes.Contains(prefix) ? "hero" : "cast");
        return face;
    }

    /// <summary>
    /// VIS-031/VIS-104/VIS-102: which anchor a cloth piece actually uses. Written on the
    /// mesh so a capture receipt can prove the contract instead of trusting the call site.
    /// </summary>
    private static void SetClothAnchorMeta(MeshInstance3D mesh, bool uvLocal) =>
        mesh.SetMeta("clothAnchor", uvLocal ? "uv-local" : "world-pending-kit");

    private static void ApplyPainterlyMaterial(MeshInstance3D mesh, string prefix, bool sheltered)
    {
        var (coat, accent) = prefix switch
        {
            "Mansur" => ("5e4638", "80654a"),
            "Gulsina" => ("6b5960", "b6a389"),
            "Alsu" => ("7b594c", "c0a884"),
            "TimurHazrat" => ("4f5b55", "8c795a"),
            "CouncilElder" => ("5f5145", "806c50"),
            "CouncilWitness" => ("4d5960", "9a775d"),
            "Naila" => ("a0aaa3", "728887"),
            "ArchiveClerk" => ("50575c", "9a7b62"),
            "PactKeeper" => ("4e4542", "a27b58"),
            _ => throw new ArgumentOutOfRangeException(nameof(prefix), prefix, "Unknown generated character prefix.")
        };

        var name = NodeName(mesh);
        var isHead = name.StartsWith(prefix + "_Head_", StringComparison.Ordinal);
        var isFaceEyes = name.StartsWith(prefix + "_FaceEyes_", StringComparison.Ordinal);
        if ((isHead || isFaceEyes)
            && mesh.Mesh?.SurfaceGetMaterial(0) is StandardMaterial3D sourceFace)
        {
            var face = SoftSkinResponse(sourceFace, prefix);
            if (prefix == "Mansur" && isHead)
            {
                const string ageAlbedoPath = "res://assets/textures/characters/mansur_age_v1_albedo.png";
                face.AlbedoTexture = ResourceLoader.Load<Texture2D>(ageAlbedoPath)
                    ?? throw new InvalidOperationException($"Mansur age albedo is missing: {ageAlbedoPath}.");
            }
            mesh.MaterialOverride = face;
            mesh.SetMeta("painterlyMaterial", "CC0 textured face; soft matte response");
            mesh.SetMeta("softSkinResponse", HeroConversationPrefixes.Contains(prefix) ? "hero" : "cast");
            return;
        }
        var skin = prefix switch
        {
            "Mansur" => "a77b67",
            "Gulsina" => "b18470",
            "Alsu" => "ae7967",
            "TimurHazrat" => "a27a67",
            "CouncilWitness" => "a87d69",
            "Naila" => "b27f6d",
            _ => "a47c68"
        };
        var hair = prefix switch
        {
            "Mansur" => "8f887a",
            "Gulsina" => "817970",
            "Alsu" or "Naila" => "3b302e",
            "TimurHazrat" => "40342f",
            "CouncilWitness" => "4b3b35",
            _ => "332e2b"
        };
        var isFaceInk = name.Contains("FaceEyeIris", StringComparison.Ordinal)
            || name.Contains("FaceBrow", StringComparison.Ordinal)
            || name.Contains("FaceMouth", StringComparison.Ordinal);
        var faceInk = name.Contains("FaceMouth", StringComparison.Ordinal)
            ? "684039"
            : name.Contains("FaceBrow", StringComparison.Ordinal)
                ? hair
                : "3f302c";
        var isEyeWhite = name.Contains("FaceEye", StringComparison.Ordinal)
            && !name.Contains("Eyelid", StringComparison.Ordinal)
            && !isFaceInk;
        var isHand = name.Contains("Hand", StringComparison.Ordinal);
        var color = isHand || name.Contains("Head", StringComparison.Ordinal) || name.Contains("FaceNose", StringComparison.Ordinal)
            || name.Contains("FaceEyelid", StringComparison.Ordinal)
            || name.Contains("FaceMouthLowerLip", StringComparison.Ordinal)
            || name.Contains("FaceChin", StringComparison.Ordinal)
            || name.Contains("Ear", StringComparison.Ordinal) || name.Contains("Neck", StringComparison.Ordinal)
            ? skin
            : name.Contains("Hair", StringComparison.Ordinal) || name.Contains("FaceBeard", StringComparison.Ordinal)
                ? hair
                : name.Contains("Hat", StringComparison.Ordinal)
                    ? prefix == "Gulsina" ? "bbb09a" : hair
                    : name.Contains("Boot", StringComparison.Ordinal)
                        ? "494640"
                        : name.Contains("Trouser", StringComparison.Ordinal)
                    ? "494640"
                    : isEyeWhite
                    ? "d8cbb4"
                    : isFaceInk
                    ? faceInk
                    : name.Contains("ShoulderCuff", StringComparison.Ordinal) || name.Contains("Scarf", StringComparison.Ordinal)
                      || name.Contains("Apron", StringComparison.Ordinal) || name.Contains("TeaTowel", StringComparison.Ordinal)
                      || name.Contains("CardiganPlacket", StringComparison.Ordinal)
                      || name.Contains("CoatFrontPlacket", StringComparison.Ordinal)
                    ? accent
                    : coat;
        // Rinat's folded winter scarf must read as cloth beside his skin.
        // His existing cuffs/placket and the other eight palettes stay authored.
        if (prefix == "CouncilWitness" && name.StartsWith("CouncilWitness_ScarfBand_", StringComparison.Ordinal))
            color = "667874";
        var surface = isHand || name.Contains("Head", StringComparison.Ordinal)
            || name.Contains("Hair", StringComparison.Ordinal)
            || name.Contains("Face", StringComparison.Ordinal)
            || name.Contains("Ear", StringComparison.Ordinal)
            || name.Contains("Neck", StringComparison.Ordinal)
            ? string.Empty
            : "cloth";
        // Living characters do not carry the roof/furniture snow blanket on
        // shoulders and boots. Reuse the existing no-deposit material variant.
        var uvCloth = surface == "cloth" && (prefix == "CouncilWitness" || HasMetricClothUv(mesh));
        mesh.MaterialOverride = uvCloth
            ? PainterlyMaterialLibrary.ForMovingCloth(color)
            : PainterlyMaterialLibrary.ForColor(color, surface, sheltered: true);
        SetClothAnchorMeta(mesh, uvCloth);
        mesh.SetMeta("painterlyMaterial", surface.Length == 0 ? "shader" : surface);
    }

    private static readonly Dictionary<string, Material> HumanMaterials = new(StringComparer.Ordinal);

    /// <summary>
    /// VIS-104: the generators mark cloth that has metric rest UVs with the
    /// "cloth_uv_units" property (glTF node extras). Only such meshes may take the
    /// UV-bound cloth material; without the mark the UVs are not metric and the
    /// world-space projection stays, so an unregenerated kit looks as before.
    /// </summary>
    internal static bool HasMetricClothUv(MeshInstance3D mesh) =>
        mesh.HasMeta("extras") && mesh.GetMeta("extras").VariantType == Variant.Type.Dictionary
        && mesh.GetMeta("extras").AsGodotDictionary().ContainsKey("cloth_uv_units");

    /// <summary>Cloth for an address-specific recolour of a skinned NPC piece.</summary>
    internal static Material ClothFor(MeshInstance3D mesh, string htmlColor)
    {
        var uvCloth = HasMetricClothUv(mesh);
        SetClothAnchorMeta(mesh, uvCloth);
        return uvCloth
            ? PainterlyMaterialLibrary.ForMovingCloth(htmlColor)
            : PainterlyMaterialLibrary.ForColor(htmlColor, "cloth", sheltered: true);
    }

    /// <summary>
    /// Human kit materials are named "&lt;hex&gt;__&lt;surface&gt;": clothing and hair
    /// take the world's painterly shader; the textured skin, eyes and brows keep their
    /// CC0 albedo under <see cref="SoftSkinResponse"/> — the same soft matte answer the
    /// first kit's faces get, with the scan normal held down (VIS-102).
    /// </summary>
    // The entire face, ears and neck share one native HM08 chart.
    // The four additional swatches carry only skin grain. Landmarks,
    // pigment and animation all follow the anatomical mesh.
    // The two hemispheres of brownlight_eye use separate UV islands. Keep
    // the limbus dark even in full sun without tinting the whites brown.
    private static readonly Shader IrisShader = new()
    {
        Code = """
            shader_type spatial;
            render_mode diffuse_burley, cull_disabled;
            uniform sampler2D iris_map : source_color, filter_linear_mipmap;
            uniform float hazel;
            void fragment() {
                vec2 a = UV - vec2(.293,.703);
                vec2 b = UV - vec2(.705,.297);
                vec2 st = dot(a,a) < dot(b,b) ? a : b;
                float r = length(st);
                vec3 source = texture(iris_map,UV).rgb;
                vec3 iris = mix(vec3(.245,.148,.109),vec3(.37,.267,.172),hazel);
                iris *= 1. - .56*smoothstep(.077,.110,r);
                vec3 eye = source * mix(iris,vec3(.76,.72,.69),smoothstep(.110,.123,r));
                float shade = smoothstep(-.093,.055,st.y);
                ALBEDO = eye * mix(.54,1.,shade);
                ROUGHNESS = .47;
                SPECULAR = .13;
            }
            """
    };

    private static readonly Shader BrowShader = new()
    {
        Code = """
            shader_type spatial;
            render_mode cull_disabled;
            uniform sampler2D strand_map : source_color, filter_linear_mipmap;
            uniform float density;
            void fragment() {
                vec4 hair = texture(strand_map, UV);
                ALBEDO = hair.rgb * .42 + vec3(.016,.008,.004);
                ALPHA = min(hair.a * density, .91) * COLOR.a;
                ROUGHNESS = .84;
                SPECULAR = .11;
            }
            """
    };

    private static readonly Shader PortraitShader = new()
    {
        Code = """
            shader_type spatial;
            render_mode diffuse_burley, cull_disabled;
            uniform sampler2D skin_map : source_color, filter_linear_mipmap_anisotropic;
            uniform sampler2D detail : source_color, filter_linear_mipmap;
            uniform vec2 swatch;
            uniform vec3 tone;
            uniform float amount;
            void fragment() {
            vec3 base = texture(skin_map, UV).rgb * COLOR.rgb * tone;
                vec2 st = vec2(-UV.y, UV.x) * 8.3;
                vec2 tile = swatch + vec2(.01) + .48*fract(st);
                vec3 grain = textureGrad(detail, tile, .48*dFdx(st), .48*dFdy(st)).rgb;
                float pore = clamp(grain.g * 4.1 - 1., -.55, .55);
                ALBEDO = base * (1. + pore * amount);
                ROUGHNESS = .69 - .16*pore;
                SPECULAR = .155;
                SSS_STRENGTH = .055;
            }
            """
    };

    private static Material Complexion(string prefix, string piece, StandardMaterial3D skin)
    {
        var child = piece.StartsWith("Kid", StringComparison.Ordinal)
            || piece.StartsWith("Older", StringComparison.Ordinal);
        var key = $"skin|{prefix}|{piece}|{skin.ResourceName}";
        if (HumanMaterials.TryGetValue(key, out var saved)) return saved;
        var (swatch, tone, amount) = child
            ? (new Vector2(.5f, .5f), new Vector3(.69f,.58f,.505f), .26f)
            : prefix switch
            {
                "Gulsina" or "Tamara" => (new Vector2(0, .5f), new Vector3(.80f,.69f,.60f), .56f),
                "Mansur" => (new Vector2(0, .5f), new Vector3(.75f,.63f,.56f), .67f),
                "Alsu" => (Vector2.Zero, new Vector3(.68f,.55f,.49f), .60f),
                "Naila" => (Vector2.Zero, new Vector3(.73f,.63f,.59f), .55f),
                _ => (new Vector2(.5f, 0), new Vector3(.73f,.64f,.58f), .74f)
            };
        var material = new ShaderMaterial { Shader = PortraitShader };
        material.SetShaderParameter("skin_map", skin.AlbedoTexture);
        material.SetShaderParameter("detail", ResourceLoader.Load<Texture2D>(
            "res://assets/textures/characters/urman_skin_detail.png"));
        material.SetShaderParameter("swatch", swatch);
        material.SetShaderParameter("tone", tone);
        material.SetShaderParameter("amount", amount);
        return HumanMaterials[key] = material;
    }

    private static void ApplyHumanMaterials(MeshInstance3D mesh, string prefix, string characterId,
        string piece, bool sheltered, string? coatDye)
    {
        var sawCloth = false;
        var sawSoftSkin = false;
        var uvClothApplied = false;
        for (var surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
        {
            var authored = mesh.Mesh.SurfaceGetMaterial(surface);
            var name = authored?.ResourceName ?? string.Empty;
            bool iris = name == "PortraitIrisBrown";
            if ((iris || name.StartsWith("PortraitBrow", StringComparison.Ordinal) || name == "PortraitLashes")
                && authored is StandardMaterial3D detail)
            {
                var detailKey = $"anatomy|{name}|{prefix}|{piece}";
                if (!HumanMaterials.TryGetValue(detailKey, out var saved))
                {
                    var mat = new ShaderMaterial { Shader = iris ? IrisShader : BrowShader };
                    mat.SetShaderParameter(iris ? "iris_map" : "strand_map", detail.AlbedoTexture);
                    if (iris) mat.SetShaderParameter("hazel", prefix is "Alsu" or "Gulsina" or "Rinat" ? .75f : .12f);
                    else mat.SetShaderParameter("density", name == "PortraitLashes" ? 1.38f :
                        piece.StartsWith("Kid") || piece.StartsWith("Older") ? 1.48f :
                        prefix is "Mansur" or "Gulsina" or "Tamara" ? 1.42f : 1.27f);
                    HumanMaterials[detailKey] = saved = mat;
                }
                mesh.SetSurfaceOverrideMaterial(surface, saved);
                continue;
            }
            // These authored surfaces already carry their own colour and
            // transparency. Keep an explicit override on every dressed surface.
            if (name is "PortraitCornea" or "PortraitTeeth" or "KazanCap")
            {
                mesh.SetSurfaceOverrideMaterial(surface, authored);
                continue;
            }
            if (name == "PortraitHair")
            {
                if (!HumanMaterials.TryGetValue(name, out var locks))
                    HumanMaterials[name] = locks = new StandardMaterial3D
                    {
                        VertexColorUseAsAlbedo = true, VertexColorIsSrgb = false,
                        Roughness = .76f, MetallicSpecular = .18f,
                        CullMode = BaseMaterial3D.CullModeEnum.Disabled
                    };
                mesh.SetSurfaceOverrideMaterial(surface, locks);
                continue;
            }
            if (name == "PortraitEyes")
            {
                if (!HumanMaterials.TryGetValue(name, out var gaze))
                {
                    gaze = new StandardMaterial3D
                    {
                        VertexColorUseAsAlbedo = true, VertexColorIsSrgb = false,
                        Roughness = .38f, MetallicSpecular = .34f,
                        CullMode = BaseMaterial3D.CullModeEnum.Disabled
                    };
                    HumanMaterials[name] = gaze;
                }
                mesh.SetSurfaceOverrideMaterial(surface, gaze);
                continue;
            }
            if (VillageFabric.ForPiece(prefix, characterId, piece, surface, coatDye) is { } fabric)
            {
                mesh.SetSurfaceOverrideMaterial(surface, fabric);
                sawCloth = uvClothApplied = true;
                continue;
            }
            if (name.StartsWith("portrait_", StringComparison.Ordinal) && authored is StandardMaterial3D skin)
            {
                mesh.SetSurfaceOverrideMaterial(surface, Complexion(prefix, piece, skin));
                sawSoftSkin = true;
                continue;
            }
            var uvCloth = prefix == "Alsu" || HasMetricClothUv(mesh);
            var parts = name.Split("__", 2);
            // Blender keeps copied skin/hair resources distinct with a numeric
            // suffix. That suffix is resource identity, not a new cloth family.
            if (parts.Length == 2)
            {
                var dot = parts[1].LastIndexOf('.');
                if (dot > 0 && dot < parts[1].Length - 1
                    && parts[1][..dot] is "skin_textured" or "hair"
                    && parts[1][(dot + 1)..].All(char.IsDigit))
                    parts[1] = parts[1][..dot];
            }
            var namedFamily = parts.Length == 2 && parts[0].Length == 6;
            var isCloth = namedFamily && parts[1] is not ("skin_textured" or "hair");
            // Exactly the pieces the second branch below turns into the soft response:
            // the authored skin (and the CC0 eyes and brows that carry no family name).
            var isTexturedSkin = authored is StandardMaterial3D
                && (!namedFamily || parts[1] == "skin_textured");
            var key = $"{name}|{sheltered}|{uvCloth}|{parts[0]}";
            if (!HumanMaterials.TryGetValue(key, out var material))
            {
                if (parts.Length == 2 && parts[0].Length == 6 && parts[1] != "skin_textured")
                {
                    var surfaceKind = parts[1] is "hair" ? string.Empty : "cloth";
                    material = uvCloth && surfaceKind == "cloth"
                        ? PainterlyMaterialLibrary.ForMovingCloth(parts[0])
                        : PainterlyMaterialLibrary.ForColor(parts[0], surfaceKind, sheltered: true);
                }
                else if (authored is StandardMaterial3D textured)
                {
                    // VIS-102: skin, eyes and brows all answer light the same soft way,
                    // so the head is one material family beside the painterly cloth.
                    material = SoftSkinResponse(textured, prefix);
                }
                else
                {
                    material = authored ?? PainterlyMaterialLibrary.ForColor("808080", "cloth", sheltered: true);
                }
                HumanMaterials[key] = material;
            }
            mesh.SetSurfaceOverrideMaterial(surface, material);
            if (isTexturedSkin) sawSoftSkin = true;
            if (!isCloth) continue;
            // VIS-031/VIS-104: the anchor is a property of this mesh's own cloth surfaces,
            // so it is recorded per mesh even when the material itself came from the cache.
            sawCloth = true;
            uvClothApplied |= uvCloth;
        }
        if (sawCloth) SetClothAnchorMeta(mesh, uvClothApplied);
        if (sawSoftSkin)
            mesh.SetMeta("softSkinResponse", HeroConversationPrefixes.Contains(prefix) ? "hero" : "cast");
        mesh.SetMeta("painterlyMaterial", "human-kit named materials");
    }

    private static AnimationPlayer? FindAnimationPlayer(Node3D instance, string prefix)
    {
        var idle = $"{prefix}_Idle";
        var tension = $"{prefix}_Tension";
        return instance
            .FindChildren("*", nameof(AnimationPlayer), recursive: true, owned: false)
            .OfType<AnimationPlayer>()
            .FirstOrDefault(player => player.HasAnimation(idle) && player.HasAnimation(tension));
    }

    internal static void GroundSolesOnAnchor(Node3D instance)
    {
        if (instance.HasMeta("solesGroundedOnAnchor")) return;
        // Only the original procedural kit has a fixed display-board gap.
        // Keep the first-person body and the seated driver exactly as staged.
        var standing = instance.GetMeta("characterKit").AsString() == "human-v2"
            && instance.GetMeta("characterId").AsString() is not ("prologue-mansur" or "aidar-first-person");
        var exportedSoleClearance = standing ? 0f : .010f;
        if (standing && !instance.HasMeta("fittedBench")) NpcSoleSupport.Attach(instance);
        else if (!standing)
            foreach (var child in instance.GetChildren().OfType<Node3D>())
                child.Position -= Vector3.Up * exportedSoleClearance;
        instance.SetMeta("solesGroundedOnAnchor", true);
        instance.SetMeta("removedSoleClearance", exportedSoleClearance);
    }

    private static void AlignAnchor(Node3D instance, Node3D reference, Vector3 anchor)
    {
        // Exported characters share a display board. Rebase its root children
        // so every later yaw rotates around this character's feet, not x=0 of
        // the board. Animation tracks target bones, not these scene roots.
        var boardOffset = reference.Position;
        foreach (var child in instance.GetChildren().OfType<Node3D>()) child.Position -= boardOffset;
        instance.Position = anchor;
    }

    private static string NodeName(Node node) => node.Name.ToString();

    /// <summary>
    /// VIS-048: stops unnecessary animation work for far background residents
    /// without touching their route, presence, interaction, or narrative owners.
    /// Their meshes fade out by 52 m; a timer prefetches the mixer before they
    /// return to view and uses separate stop/resume distances to avoid chatter.
    ///
    /// Rules the card sets, and how they hold here:
    /// • only invisible *visual* work stops; nothing in this file moves a
    ///   interaction, a runtime state or a logical clock;
    /// • logical time is kept: the loop phase the current clip would have reached is
    ///   recomputed from the wall-clock time spent gated, so he returns in the
    ///   pose his own clock says, not restarted at frame zero;
    /// • no shared mutable state: the counters, the mixer reference and the timer
    ///   all belong to this one instance, and the AnimationLibrary built in Attach
    ///   stays private to him (it is never handed to another person);
    /// • a caller that drives the mixer itself wins: if the clip stops advancing
    ///   while the governor is not the one that stopped it, the governor disarms
    ///   for good and never resumes on that character's behalf.
    /// </summary>
    private static void AttachDistantWorkGovernor(Node3D instance, AnimationPlayer player, string clip)
    {
        // Godot's Timer node, not System.Threading.Timer: this tick has to run on
        // the scene thread inside the tree so it can read and stop the mixer.
        var timer = new global::Godot.Timer
        {
            Name = "KitDistantWorkGovernor",
            WaitTime = DistantWorkState.TickSeconds,
            OneShot = false,
            // The governor reads positions, so it must run in real time and stop
            // with the tree: a paused game must not accumulate gated seconds.
            // Godot 4 expresses "off while the tree is paused" as the node's
            // process mode, the successor of the old process_always flag.
            ProcessMode = Node.ProcessModeEnum.Pausable,
        };
        var state = new DistantWorkState(instance, player, clip, timer);
        instance.AddChild(timer);
        timer.Timeout += state.Tick;
        timer.Start();
        state.Report();
    }

    /// <summary>Instance-local state of the VIS-048 governor. Plain C#, not a
    /// Godot script class: nothing here is reachable from another character.</summary>
    private sealed class DistantWorkState
    {
        internal const float TickSeconds = .25f;
        private const float ResumeDistance = Lod1End + Lod1EndMargin + 4f;
        private const float StopDistance = Lod1End + Lod1EndMargin + 12f;

        private readonly Node3D _instance;
        private readonly AnimationPlayer _player;
        private readonly global::Godot.Timer _timer;
        private float _cycleSeconds;
        private string _clip;
        private double _lastPosition;
        private float _gatedSpeedScale = 1f;
        private bool _gated;
        private bool _disarmed;
        private int _stalledReads;
        private int _noOwnerReads;
        private double _gatedSeconds;
        private long _decisionMicrosecondsMax;
        private long _stopMicroseconds;
        private long _resumeMicroseconds;

        internal DistantWorkState(Node3D instance, AnimationPlayer player, string clip, global::Godot.Timer timer)
        {
            _instance = instance;
            _player = player;
            _timer = timer;
            _clip = clip;
            _cycleSeconds = ClipLength(clip);
            // Godot 4's mixer exposes the playing clip's cursor as
            // AnimationPlayer.CurrentAnimationPosition (there is no playback_position
            // member on the C# AnimationPlayer).
            _lastPosition = string.IsNullOrEmpty(player.CurrentAnimation) ? 0d : player.CurrentAnimationPosition;
        }

        internal void Tick()
        {
            if (_disarmed || !GodotObject.IsInstanceValid(_instance) || !GodotObject.IsInstanceValid(_player))
                return;
            var began = Time.GetTicksUsec();
            var camera = ViewerCamera();
            if (camera is null)
            {
                // No viewer means no evidence about visibility. Do not invent work
                // stopping in a headless test or before the player exists.
                if (_gated)
                {
                    var unownedAnimation = _player.GetCurrentAnimation().ToString();
                    if (_player.IsPlaying() || unownedAnimation.Length > 0 && unownedAnimation != _clip)
                    {
                        Disarm();
                        _gated = false;
                        Report();
                        return;
                    }
                    // Restore the mixer rather than leave a frozen resident when
                    // there is no camera left to drive its distance policy.
                    Disarm();
                    Resume();
                    Report();
                }
                else if (++_noOwnerReads >= 40)
                {
                    Disarm();
                    Report();
                }
                return;
            }
            _noOwnerReads = 0;

            var current = _player.GetCurrentAnimation().ToString();
            if (_gated)
            {
                // A routine may choose a new motion while the mixer is stopped.
                // Yield permanently to that owner instead of replaying a stale clip.
                if (_player.IsPlaying() || current.Length > 0 && current != _clip)
                {
                    Disarm();
                    _gated = false;
                    Report();
                    return;
                }
            }
            else
            {
                // A mixer with no current clip was stopped by its owner; their
                // stop wins, as it did for the original one-resident prototype.
                if (current.Length == 0) { Disarm(); Report(); return; }
                var position = _player.CurrentAnimationPosition;
                var advanced = position - _lastPosition;
                if (System.Math.Abs(advanced) < .000001) _stalledReads++;
                else _stalledReads = 0;
                if (_stalledReads >= 2) { Disarm(); Report(); return; }
                if (current != _clip)
                {
                    _clip = current;
                    _cycleSeconds = ClipLength(current);
                    _stalledReads = 0;
                }
                _lastPosition = position;
            }

            var distance = camera.GlobalPosition.DistanceTo(_instance.GlobalPosition);
            var visible = _instance.IsVisibleInTree();
            var stateChanged = false;
            if ((!visible || distance > StopDistance) && !_gated)
            {
                var stopped = Time.GetTicksUsec();
                // Keep the evaluated pose while suspending the mixer; Stop()'s
                // default resets animated properties and can make a distant actor
                // snap before it fades out. The pose is restored by the resumed loop.
                _gatedSpeedScale = _player.SpeedScale;
                _player.Stop(keepState: true);
                _stopMicroseconds = (long)(Time.GetTicksUsec() - stopped);
                _gated = true;
                _gatedSeconds = 0;
                _lastPosition = 0;
                stateChanged = true;
            }
            else if (_gated)
            {
                if (visible && distance <= ResumeDistance)
                {
                    Resume();
                    stateChanged = true;
                }
                else _gatedSeconds += TickSeconds;
            }

            _decisionMicrosecondsMax = System.Math.Max(_decisionMicrosecondsMax,
                (long)(Time.GetTicksUsec() - began));
            // Publish bounded receipt metadata only on a state transition, not
            // on every timer tick for every resident.
            if (stateChanged) Report();
        }

        private float ClipLength(string clip) => _player.HasAnimation(clip)
            ? (float)_player.GetAnimation(clip).Length : 0f;

        private void Disarm()
        {
            _disarmed = true;
            _timer.Stop();
        }

        private void Resume()
        {
            var began = Time.GetTicksUsec();
            // Logical continuation: the loop phase the idle would have reached while
            // the mixer was stopped, then one evaluation so the pose is in place
            // before the first frame that actually draws him.
            var phase = _cycleSeconds > 0f
                ? (float)(_gatedSeconds * _gatedSpeedScale % _cycleSeconds)
                : 0f;
            _player.Play(_clip);
            _player.SpeedScale = _gatedSpeedScale;
            if (_cycleSeconds > 0f) _player.Seek(phase);
            _player.Advance(0);
            _resumeMicroseconds = (long)(Time.GetTicksUsec() - began);
            _gated = false;
            _gatedSeconds = 0;
            _stalledReads = 0;
            _lastPosition = phase;
            _instance.SetMeta("kitWorkResumePhaseSeconds", phase);
            _instance.SetMeta("kitWorkResumeClip", _clip);
        }

        private Camera3D? ViewerCamera() => _instance.GetViewport()?.GetCamera3D()
            ?? (_instance.GetTree()?.GetFirstNodeInGroup("player_controller") as FirstPersonController)
                ?.GetNodeOrNull<Camera3D>("Head/Camera3D");

        internal void Report()
        {
            // Startup numbers live on the instance from Attach; these state
            // transition counters stay separate and are not written every tick.
            _instance.SetMeta("kitWorkPolicy", "lod1-prefetch-hysteresis-mixer-stop");
            _instance.SetMeta("kitWorkStopMetres", StopDistance);
            _instance.SetMeta("kitWorkResumeMetres", ResumeDistance);
            _instance.SetMeta("kitWorkTickSeconds", TickSeconds);
            _instance.SetMeta("kitWorkGated", _gated);
            _instance.SetMeta("kitWorkDisarmed", _disarmed);
            _instance.SetMeta("kitWorkGatedSeconds", (float)_gatedSeconds);
            _instance.SetMeta("kitWorkStopMicroseconds", _stopMicroseconds);
            _instance.SetMeta("kitWorkResumeMicroseconds", _resumeMicroseconds);
            _instance.SetMeta("kitWorkDecisionMicrosecondsMax", _decisionMicrosecondsMax);
            _instance.SetMeta("kitWorkCycleSeconds", _cycleSeconds);
        }
    }
}

// Follow the reply lens over the seated clip. Only Head moves: the kerchief
// is weighted to it, and the hands and shoulders keep the bench performance.
internal partial class FamilyReplyGlance : SkeletonModifier3D
{
    private Node3D _actor = null!;
    private Camera3D? _view;
    private int _head;
    private bool _reducedMotion;
    private float _weight;
    private Vector3 _target;

    internal void Focus(Node3D actor, Camera3D view, int head, bool reducedMotion)
    {
        _actor = actor;
        _view = view;
        _head = head;
        _reducedMotion = reducedMotion;
        _target = view.GlobalPosition;
        Active = true;
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (GetSkeleton() is not { } rig) return;
        var seated = _actor.HasMeta(GeneratedCharacterKitDressing.FamilyStandingYaw);
        if (seated && _view is { } view && IsInstanceValid(view)
            && !view.IsQueuedForDeletion() && view.IsInsideTree() && view.Current)
            _target = view.GlobalPosition;
        else _view = null;
        var goal = _view is null ? 0f : 1f;
        _weight = !seated || _reducedMotion ? goal
            : Mathf.MoveToward(_weight, goal, (float)delta / (goal > 0 ? .43f : .52f));
        if (_weight <= 0f)
        {
            Active = _view is not null;
            return;
        }

        // The GLB's head axis tilts down by nine degrees in bind pose.
        // Undo that bias and aim from eye level, a little below the lens.
        var pose = rig.GetBoneGlobalPose(_head);
        var face = (pose.Basis * rig.GetBoneGlobalRest(_head).Basis.Inverse()).Orthonormalized();
        var aim = rig.ToLocal(_target) - pose.Origin - Vector3.Up * .115f;
        var yaw = Mathf.Clamp(Mathf.Atan2(aim.X, aim.Z), -.70f, .70f);
        var pitch = Mathf.Clamp(Mathf.Atan2(aim.Y, aim.Slide(Vector3.Up).Length()), -.14f, .16f);
        var direction = new Vector3(0, Mathf.Sin(pitch), Mathf.Cos(pitch)).Rotated(Vector3.Up, yaw);
        var parent = rig.GetBoneGlobalPose(rig.GetBoneParent(_head)).Basis.Orthonormalized().Inverse();
        var turn = new Quaternion((parent * face.Z).Normalized(), (parent * direction).Normalized());
        var correction = Quaternion.Identity.Slerp(turn, .94f * Mathf.SmoothStep(0f, 1f, _weight));
        rig.SetBonePoseRotation(_head, (correction * rig.GetBonePoseRotation(_head)).Normalized());
    }
}
