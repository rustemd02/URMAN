using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private ColorRect? _coachExposure;
    private Label? _openingTitle, _kazanCaption;

    // The print bridges two different 3D sets. At the cut it covers the entire frame.
    private const string CoachExposureShader = """
        shader_type canvas_item;
        uniform sampler2D print_front : source_color, filter_linear_mipmap, repeat_disable;
        uniform sampler2D ice : filter_linear_mipmap, repeat_disable;
        uniform sampler2D paper : filter_linear_mipmap, repeat_enable;
        uniform float age;
        uniform bool calm;
        void fragment() {
            vec2 p = UV - 0.5;
            float aspect = SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x;
            vec2 fit = min(vec2(1.0), vec2(aspect / 1.5, 1.5 / aspect));
            // Hold the feet of all three figures in the crop, including on ultrawide.
            vec2 q = p * fit + vec2(0.5, 0.5 + 0.38 * (1.0 - fit.y));
            float grain = texture(paper, UV * vec2(aspect, 1.0)).r;
            float crystal = texture(ice, UV.yx).g;
            vec3 photo = texture(print_front, q).rgb;
            float density = dot(photo, vec3(0.27, 0.65, 0.08));
            float edge = smoothstep(0.12, 0.55, dot(p,p));
            float spread = length(p * vec2(1.1, 0.8)) + 0.32 * (crystal - 0.4) + 0.1 * (grain - 0.5);
            float wash = smoothstep(-0.2, 0.72, age);
            float retreat = smoothstep(1.69, 3.08, age);
            float wet = smoothstep(-0.28, 0.07, 1.55 * wash - 0.41 - spread);
            float fade = smoothstep(-0.19, 0.23, spread + 0.37 - 1.7 * retreat);
            float cover = calm ? wash * (1.0 - retreat) : wet * fade;
            float tone = smoothstep(0.24, 0.77, age);
            vec3 silver = mix(vec3(0.025,0.041,0.072), vec3(0.93,0.85,0.70), density);
            vec3 developed = mix(silver, photo, 0.34) * (0.9 + 0.14 * grain);
            vec3 negative = vec3(0.18, 0.29, 0.40) * (1.0 - density) + vec3(0.04,0.065,0.09);
            vec3 film = mix(negative, developed, calm ? 1.0 : tone);
            if (!calm) {
                film += vec3(0.38,0.19,0.07) * wet * (1.0 - wet) * 3.0;
                film += vec3(0.16,0.28,0.36) * crystal * (1.0 - fade);
            }
            COLOR = vec4(film * (1.0 - edge * 0.58), cover);
        }
        """;

    private void BuildCoachExposure(CanvasLayer overlay)
    {
        var photo = LoadTexture(ProloguePhotoTexturePath);
        var emulsion = new ShaderMaterial { Shader = new Shader { Code = CoachExposureShader } };
        emulsion.SetShaderParameter("print_front", photo);
        emulsion.SetShaderParameter("ice", LoadTexture("res://assets/textures/painterly/frost_window_v1_albedo.png"));
        emulsion.SetShaderParameter("paper", LoadTexture("res://assets/textures/painterly/book_paper_fibers_v1_albedo.png"));
        _coachExposure = new ColorRect
        {
            Name = "FirstExposure", Material = emulsion, Visible = false,
            AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        overlay.AddChild(_coachExposure);

        Label Caption(string text, int size, int spacing)
        {
            var label = new Label
            {
                Text = text, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                AnchorRight = 1, AnchorBottom = 1
            };
            label.AddThemeFontOverride("font", new FontVariation { BaseFont = UrmanUiTheme.TitleFont, SpacingGlyph = spacing });
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeColorOverride("font_color", new Color("f6ead0"));
            label.AddThemeColorOverride("font_shadow_color", new Color(0,0,0,.78f));
            label.AddThemeConstantOverride("shadow_offset_y", 3);
            label.AddThemeConstantOverride("shadow_outline_size", 7);
            overlay.AddChild(label);
            return label;
        }
        _kazanCaption = Caption("КАЗАНЬ", 52, 16);
        _kazanCaption.AnchorTop = .46f;
        _openingTitle = Caption("УРМАН", 204, 48);
        var silver = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type canvas_item;
            uniform sampler2D forest : source_color, filter_linear, repeat_disable;
            void fragment() {
                vec2 uv = (SCREEN_UV - 0.5) * vec2(1.35, 3.05) + vec2(0.5, 0.35);
                vec3 ink = texture(forest, uv).rgb;
                COLOR.rgb *= mix(vec3(1.0), vec3(0.35) + ink, 0.58);
            }
            """ } };
        silver.SetShaderParameter("forest", photo);
        _openingTitle.Material = silver;
    }

    private void TickCoachExposure()
    {
        var t = _coachTime;
        var calm = _accessibility.ReducedMotion;
        var age = t - CoachExposureAt;
        _coachExposure!.Visible = age is > -.2f and < 3.08f;
        if (_coachExposure.Visible && _coachExposure.Material is ShaderMaterial emulsion)
        {
            emulsion.SetShaderParameter("age", age);
            emulsion.SetShaderParameter("calm", calm);
        }
        _kazanCaption!.Visible = t is > .85f and < 4.38f;
        _kazanCaption.Modulate = new Color(1,1,1,Mathf.SmoothStep(.85f,1.8f,t) * (1 - Mathf.SmoothStep(3.43f,4.38f,t)));
        const float titleEnd = 20.15f; // The shelter enters the window next.
        _openingTitle!.Visible = t is > 16.8f and < titleEnd;
        if (!_openingTitle.Visible) return;
        var size = GetViewport().GetVisibleRect().Size;
        _openingTitle.PivotOffset = size * .5f;
        _openingTitle.Scale = Vector2.One * Mathf.Min(1, size.X / 1460f)
            * (calm ? 1 : Mathf.Lerp(.965f,1.04f,Mathf.SmoothStep(16.8f,titleEnd,t)));
        _openingTitle.Modulate = new Color(1,1,1,Mathf.SmoothStep(16.8f,17.92f,t) * (1 - Mathf.SmoothStep(19.24f,titleEnd,t)));
    }
}
