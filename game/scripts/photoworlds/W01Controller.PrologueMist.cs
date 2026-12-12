using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    // One bank of cold air, off the porch line. Integrate only the part of the ray
    // in front of opaque geometry, including when the walker is inside the bank.
    private ShaderMaterial? _branchMist, _branchGround;
    private MeshInstance3D? _mistBounds;
    private float _mistOpening;

    private void BuildBranchMist(Node3D owner)
    {
        // The imported ground uses one shared shader for all of its tiles.
        if (_groundVisual is { } ground)
            foreach (var tile in Descendants<MeshInstance3D>(ground))
                if (tile.MaterialOverride is ShaderMaterial snow)
                {
                    _branchGround = snow;
                    break;
                }
        var center = BranchF01 + new Vector3(.35f, .55f, -2.6f);
        _branchMist = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded, cull_front, depth_draw_never, depth_test_disabled, fog_disabled, shadows_disabled;
            uniform sampler2D scene_depth : hint_depth_texture, repeat_disable, filter_nearest;
            uniform float opening = 0.0;
            varying vec3 center;
            void vertex() { center = MODEL_MATRIX[3].xyz; }
            void fragment() {
                float depth = textureLod(scene_depth, SCREEN_UV, 0.0).r;
                vec4 ndc = vec4(SCREEN_UV*2.0-1.0, depth, 1.0);
                #if CURRENT_RENDERER == RENDERER_COMPATIBILITY
                    ndc.z = depth*2.0-1.0;
                #endif
                vec4 view = INV_PROJECTION_MATRIX * ndc;
                float limit = length(view.xyz) / max(view.w,0.00001);
                vec3 ray = normalize((INV_VIEW_MATRIX * vec4(view.xyz,0.0)).xyz);
                vec3 origin = CAMERA_POSITION_WORLD - center;
                // Clip to the back-facing box, then integrate irregular pockets of
                // damp air. All edges fall to zero before the bounds of the mesh.
                vec3 radius = vec3(7.5, 5.0, 15.0);
                vec3 inv = 1.0 / (ray + vec3(0.000001));
                vec3 near_side = (-radius-origin)*inv;
                vec3 far_side = (radius-origin)*inv;
                vec3 lo = min(near_side,far_side);
                vec3 hi = max(near_side,far_side);
                float a = max(0.0,max(lo.x,max(lo.y,lo.z)));
                float b = min(limit,min(hi.x,min(hi.y,hi.z)));
                float step_size = max(0.0,b-a)/6.0;
                float veil = 0.0;
                float wind = TIME*.14;
                for (int i=0;i<6;i++) {
                    vec3 p = origin + ray*(a+(float(i)+.5)*step_size);
                    float waves = sin(p.z*.88+wind)+.55*sin(p.x*1.14-p.z*.47+wind);
                    float flank = abs(p.x-p.z*.12+.49*waves);
                    float height = p.y+.42*waves+.28*sin(p.z*1.9-p.x*.75);
                    float sides = (1.0-smoothstep(3.4,7.2,flank))*(1.0-smoothstep(4.5,7.4,abs(p.x)));
                    float bank = 1.0-smoothstep(7.0,14.8,abs(p.z));
                    float layer = (1.0-smoothstep(.35,3.8,height+opening*3.4))
                        * (1.0-smoothstep(3.0,4.9,abs(p.y)));
                    veil += sides*bank*layer*(.75+.13*waves);
                }
                // Linear moonlit shadow, below the surrounding snow and canopy.
                ALBEDO = vec3(.0032,.010,.029);
                ALPHA = (1.0-exp(-veil*step_size*.38))*.97*(1.0-opening);
            }
            """ } };
        _mistBounds = new MeshInstance3D { Name = "HollowMist", Position = center,
            Mesh = new BoxMesh { Size = new Vector3(15.2f,10.2f,30.2f) }, MaterialOverride = _branchMist,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        owner.AddChild(_mistBounds);
        _mistOpening = -1;
    }

    private void TickBranchMist(bool moved, double age)
    {
        var opening = moved ? 1f : _loop == Loop.Escape ? Mathf.SmoothStep(0f,5.6f,(float)age) : 0f;
        SetBranchOpening(opening);
    }

    private void SetBranchOpening(float opening)
    {
        if (_mistOpening == opening) return;
        _mistOpening = opening;
        _branchGround?.SetShaderParameter("prologue_lane", opening);
        if (_branchMist is null || _mistBounds is null || !GodotObject.IsInstanceValid(_mistBounds)) return;
        _mistBounds.Visible = opening < 1;
        _branchMist.SetShaderParameter("opening",opening);
    }
}
