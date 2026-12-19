using Godot;

namespace Urman.Godot;

/// <summary>Technical opacity masks for airborne ice and powder. These are
/// rendering resources, not generated artwork or a replacement for material maps.</summary>
public static class WinterParticleSurfaces
{
    private static Texture2D? _mask;
    // W4/P3: the airborne-snow shader program is a compile-time constant, so one
    // Shader resource serves every emitter. The open-snow QuadMesh and its
    // StandardMaterial3D are immutable after creation (no caller writes Size,
    // Material or a shader parameter on them), so they are reused per
    // (size, opacity). The room-exclusion ShaderMaterial is deliberately NOT
    // cached: AgentBAct1ExteriorLayer writes per-emitter uniforms into it. It is
    // however remembered in _airborneMaterials, so an applied atmosphere state can
    // re-assert the powder tint (VIS-043) without the light layer owning the
    // material itself.
    private static Shader? _roomExclusionShader;
    private static readonly Dictionary<(float Size, float Opacity), QuadMesh> _openSnowMeshes = new();
    private static Gradient? _fade;

    /// <summary>
    /// VIS-043: the authored colour of falling powder for the applied atmosphere
    /// state. The neutral value is today's constant, so nothing changes until a
    /// profile pushes a tint. Only the room-exclusion (world-space streaked)
    /// airborne material is tracked: the ground puffs and wheel spray keep their
    /// own neutral value, so the prologue and the vehicle are untouched.
    /// </summary>
    public static Color AirborneSnowTint { get; private set; } = new(.93f, .95f, .98f);

    /// <summary>Live room-exclusion materials this factory handed out. The village
    /// weather owner creates exactly one, so the cap is headroom, not a policy; a
    /// dead wrapper is pruned before anything is refused.</summary>
    private static readonly List<ShaderMaterial> _airborneMaterials = new();
    private const int AirborneMaterialLimit = 8;

    /// <summary>
    /// Re-tints every live airborne snow material, preserving each material's own
    /// alpha (the opacity the emitter was built with). Called by the single
    /// atmosphere writer next to PainterlyMaterialLibrary.SetSnowMood, so the
    /// powder in front of the camera and the snow on the ground cannot state two
    /// different weathers. No emitter, material or uniform is created here.
    /// </summary>
    public static void SetAirborneSnowTint(Color tint)
    {
        if (tint == AirborneSnowTint) return;
        AirborneSnowTint = tint;
        for (var index = _airborneMaterials.Count - 1; index >= 0; index--)
        {
            var material = _airborneMaterials[index];
            if (!GodotObject.IsInstanceValid(material))
            {
                _airborneMaterials.RemoveAt(index);
                continue;
            }
            var current = (Color)material.GetShaderParameter("snow_tint");
            material.SetShaderParameter("snow_tint", new Color(tint.R, tint.G, tint.B, current.A));
        }
    }

    private static void TrackAirborneMaterial(ShaderMaterial material)
    {
        _airborneMaterials.RemoveAll(candidate => !GodotObject.IsInstanceValid(candidate));
        // Already tracked through another cache entry: never grow the list for one
        // material, the tint write would simply repeat.
        if (_airborneMaterials.Contains(material)) return;
        if (_airborneMaterials.Count >= AirborneMaterialLimit)
        {
            global::Godot.GD.PushWarning(
                $"WinterParticleSurfaces: airborne snow material cap {AirborneMaterialLimit} reached; "
                + "a new emitter will keep the neutral tint until an old one is freed.");
            return;
        }
        _airborneMaterials.Add(material);
    }
    public static QuadMesh Snow(float size, float opacity, bool roomExclusion = false)
    {
        if (_mask is null)
        {
            var image = Image.CreateEmpty(64, 64, false, Image.Format.Rgba8);
            for (var y = 0; y < 64; y++)
            for (var x = 0; x < 64; x++)
            {
                var px = (x + .5f - 32f) / 32f;
                var py = (y + .5f - 32f) / 32f;
                var radius = Mathf.Sqrt(px * px + py * py);
                var edge = 1f - Mathf.SmoothStep(.18f, 1f, radius);
                var grain = .86f + .14f * Mathf.Sin(x * 1.7f + Mathf.Cos(y * 1.1f));
                image.SetPixel(x, y, new Color(1, 1, 1, edge * edge * grain));
            }
            _mask = ImageTexture.CreateFromImage(image);
        }
        if (roomExclusion)
        {
            // Same code as before, interned once: Snow(.026f, .50f, true) is
            // built by AgentBAct1ExteriorLayer.CreateSnowflakeMesh, and the
            // material below stays per-call because that owner writes
            // snow_velocity and the shelter_* uniforms into it afterwards.
            _roomExclusionShader ??= new Shader { Code = """
                shader_type spatial;
                render_mode unshaded, cull_disabled;
                uniform sampler2D snow_mask : source_color;
                uniform vec4 snow_tint : source_color;
                uniform vec3 snow_velocity = vec3(0.0);
                uniform vec3 snow_viewer_velocity = vec3(0.0);
                uniform bool cabin_enabled = false;
                uniform bool separate_hatch = false;
                uniform mat4 cabin_from_world;
                uniform bool beams_on = false;
                uniform vec4 lamp_left;
                uniform vec4 lamp_right;
                uniform vec4 beam_axis;
                uniform vec3 beam_color;
                varying float reflected_light;
                float beam_at(vec3 point, vec4 lamp) {
                    vec3 ray = point - lamp.xyz;
                    float along = dot(ray, beam_axis.xyz);
                    float radius = max(0.01, along * beam_axis.w);
                    vec3 radial = ray - along * beam_axis.xyz;
                    float edge = 1.0 - smoothstep(0.28, 1.0, dot(radial, radial) / (radius * radius));
                    return edge * smoothstep(0.1, 1.0, along)
                        * (1.0 - smoothstep(lamp.w * 0.18, lamp.w, along));
                }
                uniform float flake_size = 0.044;
                uniform bool shelter_enabled = false;
                uniform mat4 shelter_from_world;
                uniform vec3 shelter_centre;
                uniform vec3 shelter_half;
                uniform bool adjacent_enabled = false;
                uniform mat4 adjacent_from_world;
                uniform vec3 adjacent_centre;
                uniform vec3 adjacent_half;
                float outside_room(vec3 local, vec3 half_size) {
                    vec3 d = abs(local) - half_size;
                    return smoothstep(0.0, 0.24, max(d.x, max(d.y, d.z)));
                }
                varying float near_fade;
                void vertex() {
                    float visibility = smoothstep(0.6, 1.8, distance(MODEL_MATRIX[3].xyz, INV_VIEW_MATRIX[3].xyz));
                    if (cabin_enabled) {
                        vec3 p = (cabin_from_world * MODEL_MATRIX[3]).xyz;
                        // Outer glass planes in body metres. The newer rear pane
                        // includes the closed NivaHatch pivot (0, 1.59, 1.46).
                        float front;
                        float side;
                        float rear;
                        if (separate_hatch) {
                            front = mix(-0.595, -0.258, clamp((p.y - 1.194) / 0.412, 0.0, 1.0));
                            side = mix(0.766, 0.683, clamp((p.y - 1.145) / 0.436, 0.0, 1.0));
                            rear = mix(1.724, 1.534, clamp((p.y - 1.255) / 0.252, 0.0, 1.0));
                        } else {
                            front = mix(-0.692, -0.312, clamp((p.y - 1.122) / 0.510, 0.0, 1.0));
                            side = mix(0.791, 0.746, clamp((p.y - 1.125) / 0.500, 0.0, 1.0));
                            rear = mix(1.809, 1.555, clamp((p.y - 1.141) / 0.475, 0.0, 1.0));
                        }
                        float outside_glass = max(abs(p.x) - side, max(front - p.z, p.z - rear));
                        float outside_body = max(outside_glass, max(0.32 - p.y, p.y - 1.66));
                        visibility *= smoothstep(0.0, 0.08, outside_body);
                    }
                    if (shelter_enabled) {
                        vec3 local = (shelter_from_world * MODEL_MATRIX[3]).xyz - shelter_centre;
                        // Feather outwards only. The padded room stays completely dry.
                        float open_air = outside_room(local, shelter_half);
                        if (adjacent_enabled) {
                            vec3 other = (adjacent_from_world * MODEL_MATRIX[3]).xyz - adjacent_centre;
                            open_air = min(open_air, outside_room(other, adjacent_half));
                        }
                        visibility *= open_air;
                    }
                    reflected_light = 0.0;
                    near_fade = visibility;
                    if (visibility <= 0.0) {
                        // All four vertices share a particle centre. Collapse the quad
                        // before rasterization, including the streak and headlight pass.
                        VERTEX = vec3(0.0);
                    } else {
                        if (beams_on) {
                            reflected_light = max(beam_at(MODEL_MATRIX[3].xyz, lamp_left),
                                                  beam_at(MODEL_MATRIX[3].xyz, lamp_right));
                        }
                        // Project the existing world wind into the camera plane. A short
                        // exposure stretches powder along its motion, never along screen Y.
                        vec3 view_position = (VIEW_MATRIX * MODEL_MATRIX[3]).xyz;
                        vec3 velocity = (VIEW_MATRIX * vec4(snow_velocity - snow_viewer_velocity, 0.0)).xyz;
                        vec2 wind = velocity.xy - view_position.xy * velocity.z / min(view_position.z, -0.6);
                        float speed = length(wind);
                        vec2 along = speed > 0.001 ? wind / speed : vec2(0.0, 1.0);
                        vec2 across = vec2(along.y, -along.x);
                        mat4 facing = mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
                        facing[0].xyz = (INV_VIEW_MATRIX[0].xyz * across.x + INV_VIEW_MATRIX[1].xyz * across.y)
                            * length(MODEL_MATRIX[0].xyz);
                        facing[1].xyz = (INV_VIEW_MATRIX[0].xyz * along.x + INV_VIEW_MATRIX[1].xyz * along.y)
                            // Half the added streak stays within the 0.12 m roof margin.
                            * (length(MODEL_MATRIX[1].xyz) + min(speed * 0.012, 0.16) / flake_size);
                        facing[2].xyz *= length(MODEL_MATRIX[2].xyz);
                        MODELVIEW_MATRIX = VIEW_MATRIX * facing;
                    }
                }
                void fragment() {
                    vec4 flake = texture(snow_mask, UV) * snow_tint * COLOR;
                    ALBEDO = flake.rgb + reflected_light * beam_color;
                    ALPHA = min(1.0, flake.a * (1.0 + 0.24 * reflected_light)) * near_fade;
                }
                """ };
            var snow = new ShaderMaterial { Shader = _roomExclusionShader };
            snow.SetShaderParameter("snow_mask", _mask);
            // The tint starts at the neutral constant and is re-asserted whenever an
            // atmosphere state changes (SetAirborneSnowTint), so an emitter built
            // before the first zone switch still matches the applied profile.
            snow.SetShaderParameter("snow_tint", new Color(
                AirborneSnowTint.R, AirborneSnowTint.G, AirborneSnowTint.B, opacity));
            snow.SetShaderParameter("flake_size", size);
            TrackAirborneMaterial(snow);
            return new QuadMesh { Size = new(size, size), Material = snow };
        }
        // Identical property values for identical parameters, returned once and
        // reused. Callers only read the mesh (as CpuParticles3D.Mesh); the
        // shared albedo mask is the same single _mask texture as before.
        if (!_openSnowMeshes.TryGetValue((size, opacity), out var cached))
        {
            cached = new QuadMesh
            {
                Size = new(size, size),
                Material = new StandardMaterial3D
                {
                    AlbedoColor = new(.93f, .95f, .98f, opacity), AlbedoTexture = _mask,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                    VertexColorUseAsAlbedo = true
                }
            };
            _openSnowMeshes[(size, opacity)] = cached;
        }
        return cached;
    }
    public static Gradient Fade()
    {
        // W4/P3: the ramp is a constant and every caller only assigns it to
        // CpuParticles3D.ColorRamp (no offsets/colors are ever mutated), so the
        // same value is returned instead of a fresh allocation.
        if (_fade is null)
        {
            _fade = new Gradient
            {
                Colors = [new(1, 1, 1, 0), Colors.White, Colors.White, new(1, 1, 1, 0)],
                Offsets = [0, .12f, .65f, 1]
            };
        }
        return _fade;
    }

    /// <summary>Clear retained resources after a smoke scene has been freed.</summary>
    public static void ClearCacheForHeadlessTests() => ReleaseRetainedResources();

    /// <summary>
    /// Release the same retained resources during final Studio shutdown. Call
    /// only after the world has been freed, so no live node still holds them.
    /// </summary>
    internal static void ReleaseForFinalShutdown() => ReleaseRetainedResources();

    private static void ReleaseRetainedResources()
    {
        // Release the holders of the shared resources before the shared
        // resources themselves: each cached mesh owns its material, and those
        // materials reference _mask.
        foreach (var mesh in _openSnowMeshes.Values)
        {
            mesh.Material?.Dispose();
            mesh.Dispose();
        }
        _openSnowMeshes.Clear();
        // These wrappers belong to the emitters that were just freed. Dispose
        // them before their shared shader and mask, then return the tint to its
        // neutral value so a later scene starts from the same state as the first.
        foreach (var material in _airborneMaterials)
        {
            if (GodotObject.IsInstanceValid(material)) material.Dispose();
        }
        _airborneMaterials.Clear();
        AirborneSnowTint = new Color(.93f, .95f, .98f);
        _roomExclusionShader?.Dispose();
        _roomExclusionShader = null;
        _fade?.Dispose();
        _fade = null;
        _mask?.Dispose();
        _mask = null;
    }
}
