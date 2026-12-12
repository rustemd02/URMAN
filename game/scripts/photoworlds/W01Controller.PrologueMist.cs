using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    // One bank of cold air, off the porch line. Integrate only the part of the ray
    // in front of opaque geometry, including when the walker is inside the bank.
    private ShaderMaterial? _branchMist;
    private MeshInstance3D? _mistBounds;
    private float _mistOpening;

    private void BuildBranchMist(Node3D owner)
    {
        var center = PrologueRoutePoint(49f, .4f, 1.15f);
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
                vec3 radius = vec3(7.5,4.0,13.8);
                vec3 o = origin / radius;
                vec3 d = ray / radius;
                float k = dot(d,d);
                float mid = -dot(o,d)/k;
                vec3 q = o+d*mid;
                float half_span = sqrt(max(0.0,1.0-dot(q,q))/k);
                float a = max(0.0,mid-half_span);
                float b = min(limit,mid+half_span);
                float span = max(b-a,0.0);
                vec3 at = origin + ray*((a+b)*0.5);
                float wind = TIME*.26;
                float drift = sin(at.x*.8+wind+sin(at.z*.55))*.27 + sin(at.z*1.1-wind*.6)*.18;
                float height = 1.0-smoothstep(.35,3.8,at.y+drift+opening*3.1);
                float veil = span*.34*height*max(0.0,1.0-dot(q,q));
                float retreat = smoothstep(-1.0,1.0,opening*4.0-1.95-at.z*.07);
                ALBEDO = mix(vec3(.012,.030,.055),vec3(.034,.064,.096),clamp(.6+drift*.28+at.y*.08,0.0,1.0));
                ALPHA = (1.0-exp(-veil))*(1.0-retreat);
            }
            """ } };
        _mistBounds = new MeshInstance3D { Name = "HollowMist", Position = center,
            Mesh = new BoxMesh { Size = new Vector3(15.2f,8.2f,28f) }, MaterialOverride = _branchMist,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        owner.AddChild(_mistBounds);
        _mistOpening = -1;
    }

    private void TickBranchMist(bool moved, double age)
    {
        if (_branchMist is null || _mistBounds is null) return;
        var opening = moved ? 1f : _loop == Loop.Escape ? Mathf.SmoothStep(0f,5.6f,(float)age) : 0f;
        if (_mistOpening == opening) return;
        _mistOpening = opening;
        _mistBounds.Visible = opening < 1;
        _branchMist.SetShaderParameter("opening",opening);
    }
}
