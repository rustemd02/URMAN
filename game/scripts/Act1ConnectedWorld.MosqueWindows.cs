using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private ShaderMaterial? _mosqueGlass;
    // A single transparent pass. Local box-projected captures provide the
    // image, the viewing angle controls how much survives over the contents.
    private Material MosqueGlazing() => _mosqueGlass ??= new ShaderMaterial {
        Shader = new Shader { Code = """
            shader_type spatial;
            render_mode blend_mix, depth_draw_never, cull_back, specular_schlick_ggx;
            uniform vec3 outer_normal = vec3(0.0);
            uniform float warmth = 0.0;
            void fragment() {
                float grazing = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
                float edge = smoothstep(0.466, 0.5, max(abs(UV.x-.5),abs(UV.y-.5)));
                float fresnel = pow(grazing, 3.0);
                ALBEDO = vec3(.105,.175,.164);
                METALLIC = .14;
                ROUGHNESS = .15 + .09 * edge;
                SPECULAR = .63;
                float outer = step(.8, dot(outer_normal, mat3(INV_VIEW_MATRIX) * NORMAL));
                EMISSION = vec3(1.,.51,.19) * warmth * outer * (.88 + .25 * UV.y);
                ALPHA = .14 + .62 * fresnel + .09 * edge + .10 * warmth * outer;
            }
            """ }
    };

    private readonly List<ShaderMaterial> _mosqueExteriorGlass = new();
    private Material ExteriorMosquePane(Vector3 outward)
    {
        var glass = (ShaderMaterial)MosqueGlazing().Duplicate();
        glass.SetShaderParameter("outer_normal", outward);
        _mosqueExteriorGlass.Add(glass);
        return glass;
    }

    private void DressMosqueWindowDepth(Node3D window, MeshInstance3D glass, Vector2 size)
    {
        glass.MaterialOverride = ExteriorMosquePane(window.GlobalBasis.Z*Mathf.Sign(window.Position.Z));
        glass.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        window.SetMeta("windowDepth","twin timber sashes and deep jambs");
    }

    private void BuildMosqueCasings(Node3D room)
    {
        using var eggshell = new RoofWork();
        using var backing = new RoofWork();
        using var mint = new RoofWork();
        using var brass = new RoofWork();
        using var sill = new RoofWork();
        foreach (var side in new[]{-1,1})
        foreach (var x in MosqueBays(side))
        {
            var n = Vector3.Back*side;
            Vector3 P(float dx,float y,float depth) => new(x+dx,y,side*(4.85f+depth));
            void H(RoofWork work, float half,float y,float h,float z,float d) =>
                work.Beam(P(-half,y,z),P(half,y,z),Vector3.Up*(h/2),n*(d/2));
            void V(RoofWork work,float dx,float a,float b,float w,float z,float d) =>
                work.Beam(P(dx,a,z),P(dx,b,z),Vector3.Right*(w/2),n*(d/2));
            foreach(int k in new[]{-1,1})
            {
                V(eggshell,k*.688f,.98f,3.19f,.032f,0,.60f);
                V(backing,k*.806f,.88f,3.22f,.231f,.352f,.075f);
                V(eggshell,k*.777f,.97f,3.23f,.16f,.396f,.078f);
                V(mint,k*.786f,1.12f,3.056f,.062f,.438f,.017f);
                V(eggshell,k*.883f,.78f,3.28f,.041f,.392f,.055f);
                foreach(var h in new[]{1.087f,3.10f})
                    V(eggshell,k*.783f,h-.047f,h+.047f,.195f,.429f,.082f);
                V(eggshell,k*.736f,.92f,3.25f,.10f,-.292f,.064f);
                V(eggshell,k*.636f,.66f,.96f,.093f,.389f,.109f);
                V(eggshell,k*.832f,.65f,.91f,.088f,.388f,.086f);
                V(brass,k*.039f,1.89f,2.035f,.021f,-.261f,.037f);
                foreach(float h in new[]{1.22f,2.415f})
                    V(brass,k*.633f,h-.065f,h+.065f,.025f,-.24f,.043f);
            }
            foreach (var z in new[]{-.212f,.215f})
            {
                foreach(var dx in new[]{-.662f,0,.662f})
                    V(eggshell,dx,.993f,3.175f,.052f,z,.063f);
                foreach(var y in new[]{1.006f,1.545f,2.117f,2.67f,3.154f})
                    H(eggshell,.669f,y,y==2.67f?.079f:.038f,z,.055f);
                foreach(var dx in new[]{-.334f,.334f})
                    V(eggshell,dx,2.7f,3.143f,.026f,z,.04f);
            }
            H(eggshell,.707f,3.18f,.034f,0,.61f);
            H(eggshell,.785f,3.233f,.09f,-.29f,.062f);
            H(eggshell,.829f,.965f,.059f,-.011f,.77f);
            H(mint,.756f,.795f,.17f,.36f,.063f);
            H(eggshell,.78f,.696f,.048f,.396f,.051f);
            H(eggshell,.97f,.914f,.081f,.408f,.19f);
            H(sill,.985f,.968f,.024f,.419f,.232f);
            H(eggshell,1.0f,3.213f,.104f,.416f,.13f);
            H(backing,.977f,3.299f,.055f,.393f,.146f);
            // A continuous arched drip mould and a fan of five carved rays.
            Vector3 Arc(float a,float rx,float ry,float depth) =>
                P(Mathf.Cos(a)*rx,3.325f+ry*Mathf.Sin(a),depth);
            for (var j=0;j<20;j++)
            {
                float a=j*Mathf.Pi/20,b=(j+1)*Mathf.Pi/20;
                backing.Face(P(0,3.325f,.364f),Arc(a,.958f,.361f,.364f),
                    Arc(b,.958f,.361f,.364f),P(0,3.325f,.364f),n);
                void Band(RoofWork w,float radius,float height,float width,float depth)
                {
                    w.Face(Arc(a,radius,height,depth),Arc(b,radius,height,depth),
                        Arc(b,radius-width,height-width,depth),Arc(a,radius-width,height-width,depth),n);
                    w.Face(Arc(a,radius,height,depth),Arc(b,radius,height,depth),
                        Arc(b,radius,height,.33f),Arc(a,radius,height,.33f),Vector3.Up);
                }
                Band(eggshell,1.011f,.42f,.098f,.453f);
                Band(mint,.845f,.258f,.026f,.385f);
                Band(eggshell,.28f,.15f,.063f,.405f);
            }
            for (int j=1;j<=5;j++)
            {
                float a=j*Mathf.Pi/6;
                var start=Arc(a,.30f,.139f,.387f);
                var end=Arc(a,.78f,.236f,.387f);
                eggshell.Beam(start,end,n.Cross(end-start).Normalized()*.017f,n*.019f);
            }
        }
        eggshell.Install(room,"SashesAndFanlights",MosqueCornicePaint);
        backing.Install(room,"WindowRebates","214c47");
        mint.Install(room,"BeadedInsets","78a797");
        brass.Install(room,"WindowFasteners","c19356","metal");
        sill.Install(room,"FoldedSill",VillageSeason.Winter?"e4e9e9":MosqueIronColour,
            VillageSeason.Winter?"snow_roof":"roof_metal");
    }
}
