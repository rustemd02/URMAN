using Godot;

namespace Urman.Godot;

public static partial class VehicleVisualFactory
{
    public const string NivaModelPath = "res://assets/generated/urman_niva.glb";
    private const string NivaTyreRubberTexturePath = "res://assets/textures/realism_20260929/moulded_rubber_black_v1_basecolor.png";
    private const float NivaTyreRubberRepeatMetres = 0.35f;
    private const string NivaInteriorVinylTexturePath = "res://assets/textures/painterly/urman_m09_v01_basecolor.png";
    private const float NivaInteriorVinylRepeatMetres = 0.5f;
    private static readonly Vector3 NivaInteriorVinylReferenceLinear = new(0.07446924f, 0.04984906f, 0.03598655f);

    // Retained like the character kit: every Niva build instantiates this one
    // scene, and a collected wrapper between loads can swap a dead GC handle.
    private static PackedScene? _nivaModel;
    private static readonly Dictionary<string, Material> ModelMaterials = new(StringComparer.Ordinal);

    /// <summary>Test-only: release the retained Niva model for shutdown leak checks.</summary>
    public static void ClearCacheForHeadlessTests()
    {
        _nivaModel = null;
        _nivaInteriorSource = null;
        ModelMaterials.Clear();
        NivaMeshes.Clear();
        // VIS-105 glass/snow finishes live in the same retained-material cache.
        FinishCache.Clear();
    }

    // Cache immutable resources, never tree nodes. Each car gets its own hinges
    // and lamp materials, but reads the large shell arrays only once per import.
    private static readonly Dictionary<string, (Mesh Mesh, Transform3D Pose)> NivaMeshes = new(StringComparer.Ordinal);

    private static (Mesh Mesh, Transform3D Pose) NivaSource(string name)
    {
        if (NivaMeshes.TryGetValue(name, out var cached) && GodotObject.IsInstanceValid(cached.Mesh)) return cached;
        if (_nivaModel is null || !GodotObject.IsInstanceValid(_nivaModel))
            _nivaModel = ResourceLoader.Load<PackedScene>(NivaModelPath)
                ?? throw new InvalidOperationException("Niva model is missing: " + NivaModelPath);
        var scene = _nivaModel.Instantiate<Node3D>();
        try
        {
            foreach (var source in scene.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
            {
                if (source.Name == "NivaInterior") continue; // Fitted live cabin owns this space.
                var mesh = source.Mesh;
                var expected = AuthoredCorners(source);
                var actual = 0;
                for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
                {
                    using var arrays = mesh.SurfaceGetArrays(surface);
                    var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                    actual += indices.Length > 0 ? indices.Length : arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
                }
                if (actual != expected)
                    throw new InvalidOperationException($"{source.Name} lost triangles on import: authored {expected}, imported {actual}.");
                mesh.SetMeta("expectedTriangleCorners", expected);
                mesh.SetMeta("manualTriangleCorners", expected);
                NivaMeshes[source.Name.ToString()] = (mesh, source.Transform);
            }
            return NivaMeshes[name];
        }
        finally { scene.Free(); }
    }

    private static void PrepareNivaModelResources()
    {
        _ = NivaSource("NivaBody");
        foreach (var (partName, (mesh, _)) in NivaMeshes)
        for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
        {
            var slot = mesh.SurfaceGetMaterial(surface)?.ResourceName ?? string.Empty;
            if (slot is "NivaMechanical" or "NivaTrim" or "NivaOptics"
                or "NivaEnamel" or "NivaHeadlamps" or "NivaTailLamps" or "83988c__glass")
                continue;
            _ = ModelMaterial(slot, isNivaWheel: partName == "NivaWheel");
        }
        // The procedural cabin owns its vinyl texture variant; warm that same
        // cached material before the cabin geometry is generated.
        _ = ModelMaterial("302f2b__vinyl", isNivaInterior: true);
    }

    private static MeshInstance3D NivaModelPart(Node3D parent, string partName, string instanceName, bool district = false)
    {
        var (mesh, pose) = NivaSource(partName);
        var part = new MeshInstance3D { Name = instanceName, Mesh = mesh, Transform = pose };
        for (var i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            var source = mesh.SurfaceGetMaterial(i);
            var slot = source?.ResourceName ?? string.Empty;
            // Keep the baked UV maps for worn steel, lenses, tyres and engine.
            // A colour-only replacement erases the stamped rim and radiator.
            if (slot is "NivaMechanical" or "NivaTrim" or "NivaOptics") continue;
            if (slot is "NivaEnamel" or "NivaHeadlamps" or "NivaTailLamps")
            {
                var finish = (StandardMaterial3D)source!.Duplicate();
                if (slot == "NivaEnamel")
                {
                    finish.AlbedoColor = new Color(district ? "e2e4df" : "769281");
                    finish.ClearcoatEnabled = true;
                    finish.Clearcoat = .44f;
                    finish.ClearcoatRoughness = .24f;
                }
                else
                {
                    finish.Emission = slot == "NivaHeadlamps" ? new Color("ffe6b4") : new Color("ff1c0c");
                    finish.EmissionTexture = finish.AlbedoTexture;
                    finish.EmissionEnabled = false;
                    part.SetMeta(slot, i);
                }
                part.SetSurfaceOverrideMaterial(i, finish);
            }
            else if (slot == "83988c__glass")
            {
                var pane = (StandardMaterial3D)GlassFinish("83988c").Duplicate();
                pane.AlbedoColor = new Color(.48f, .57f, .53f, district ? .29f : .14f);
                part.SetSurfaceOverrideMaterial(i, pane);
            }
            else part.SetSurfaceOverrideMaterial(i, ModelMaterial(slot, partName == "NivaWheel"));
        }
        part.SetMeta("assetSource", NivaModelPath);
        part.SetMeta("collisionAuthority", "none; vehicle or parked body owns collision");
        parent.AddChild(part);
        return part;
    }

    private static int AuthoredCorners(Node source)
    {
        var extras = source.HasMeta("extras") ? source.GetMeta("extras").AsGodotDictionary() : null;
        if (extras is null || !extras.ContainsKey("urman_triangle_corners"))
            throw new InvalidOperationException($"{source.Name} has no authored triangle count (glTF extras).");
        return extras["urman_triangle_corners"].AsInt32();
    }

    private static Material ModelMaterial(string authoredName, bool isNivaWheel = false, bool isNivaInterior = false)
    {
        // The generator authors each untextured finish as "<6 hex>__<surface>"
        // (tools/blender/generate_niva.py); anything else is a hand-renamed slot
        // that would silently take the old 808080 default grey. VIS-105 forbids a
        // default grey on transport, so it is a build-time error instead.
        var parts = authoredName.Split("__", 2);
        if (parts.Length != 2 || parts[1].Length == 0 || !IsHex6(parts[0]))
            throw new InvalidDataException(
                $"Niva finish '{authoredName}' is not authored as <hex6>__<surface>; "
                + "fix the generator material name rather than letting the model take a fallback.");
        var isNivaTyreRubber = isNivaWheel && StringComparer.Ordinal.Equals(parts[1], "rubber");
        var isNivaInteriorVinyl = isNivaInterior
            && StringComparer.Ordinal.Equals(parts[0], "302f2b")
            && StringComparer.Ordinal.Equals(parts[1], "vinyl");
        // Only the four imported tyre surfaces get this variant. The source
        // vehicle_rubber material stays cached for body, cabin and pedal parts.
        var cacheKey = isNivaTyreRubber
            ? authoredName + "|NivaWheelTyre"
            : isNivaInteriorVinyl ? authoredName + "|NivaInteriorVinyl" : authoredName;
        if (ModelMaterials.TryGetValue(cacheKey, out var cached)) return cached;
        var material = ForFinish(parts[0], parts[1]);
        if (isNivaTyreRubber) material = NivaTyreRubberMaterial(material);
        else if (isNivaInteriorVinyl) material = NivaInteriorVinylMaterial(material);
        ModelMaterials[cacheKey] = material;
        return material;
    }

    private static Material NivaInteriorVinylMaterial(Material vinyl)
    {
        // Optional M09 stays out of headless paths and falls back to the existing
        // procedural seat finish if either the map or its import is unavailable.
        if (PainterlyMaterialLibrary.SuppressTextureLoadsForHeadlessTests
            || vinyl is not ShaderMaterial source
            || !ResourceLoader.Exists(NivaInteriorVinylTexturePath)
            || ResourceLoader.Load<Texture2D>(NivaInteriorVinylTexturePath) is not { } texture)
            return vinyl;

        // Keep the half-metre projection mesh-local, independent of imported UVs.
        var material = (ShaderMaterial)source.Duplicate();
        material.SetShaderParameter("albedo_texture", texture);
        material.SetShaderParameter("use_albedo_texture", true);
        material.SetShaderParameter("albedo_reference_linear", NivaInteriorVinylReferenceLinear);
        material.SetShaderParameter("albedo_texture_scale", new Vector2(
            1f / NivaInteriorVinylRepeatMetres, 1f / NivaInteriorVinylRepeatMetres));
        return material;
    }

    private static Material NivaTyreRubberMaterial(Material vehicleRubber)
    {
        // Missing/failed optional texture loading leaves the authored finish in
        // place, so an absent M07 asset never prevents the vehicle from loading.
        if (PainterlyMaterialLibrary.SuppressTextureLoadsForHeadlessTests
            || vehicleRubber is not ShaderMaterial source
            || !ResourceLoader.Exists(NivaTyreRubberTexturePath)
            || ResourceLoader.Load<Texture2D>(NivaTyreRubberTexturePath) is not { } texture)
            return vehicleRubber;

        // The imported tyre primitive has no UVs. Keep the base vehicle finish
        // shared and give only this wheel-scoped duplicate a mesh-local triplanar
        // projection, one repeat per authored 0.35 m tile.
        var material = (ShaderMaterial)source.Duplicate();
        material.SetShaderParameter("albedo_texture", texture);
        material.SetShaderParameter("has_albedo_texture", true);
        material.SetShaderParameter("authored_uv_texture", false);
        material.SetShaderParameter("local_floor_texture", true);
        var repeatsPerMetre = 1f / NivaTyreRubberRepeatMetres;
        material.SetShaderParameter("texture_scale", new Vector2(repeatsPerMetre, repeatsPerMetre));
        return material;
    }

    /// <summary>
    /// Six hex digits, the exact form tools/blender/generate_niva.py writes into a
    /// material name. Spelled out instead of a framework helper because this target
    /// exposes no Uri.IsHexDigits, and a silently accepted name is the default-grey
    /// panel VIS-105 forbids on transport.
    /// </summary>
    private static bool IsHex6(string value)
        => value.Length == 6 && value.All(c => "0123456789abcdefABCDEF".IndexOf(c) >= 0);
}
