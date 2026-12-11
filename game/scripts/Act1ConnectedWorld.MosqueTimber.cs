using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // One continuous section of rebated siding. Each course has a drip,
    // a shaded lower lip and a bevel. Apertures use the same axes as the solids.
    private void BuildMosqueWeatherboards(Node3D hall)
    {
        using var paint = new RoofWork();
        using var light = new RoofWork();
        using var trim = new RoofWork();
        using var deep = new RoofWork();
        using var celadon = new RoofWork();
        using var zinc = new RoofWork();
        void Elevation(Vector3 origin, Vector3 along, Vector3 outwards, float half, int side)
        {
            Vector3 P(float x,float y,float z) => origin+along*x+Vector3.Up*y+outwards*z;
            void Bar(RoofWork work, float l, float r, float y, float h, float z, float d) =>
                work.Beam(P(l,y,z),P(r,y,z),Vector3.Up*(h/2),outwards*(d/2));
            void Upright(RoofWork work,float x,float y,float top,float w,float z,float d) =>
                work.Beam(P(x,y,z),P(x,top,z),along*(w/2),outwards*(d/2));
            bool front = outwards.X<0;
            void Boards(float l,float r,float low,float high,int count,bool window)
            {
                float pitch=(high-low)/count;
                for(int i=0;i<count;i++)
                {
                    float y=low+i*pitch;
                    var board=(i%5==1 || i%7==3) ? light : paint;
                    void Run(float a,float b)
                    {
                        if (b-a<.01f) return;
                        // The address plate bears on its own flush landing.
                        if (front && y>=1.43f && y<2.10f && a< -2.65f)
                        {
                            board.Beam(P(a,y+pitch*.5f,.003f), P(b,y+pitch*.5f,.003f),
                                Vector3.Up*(pitch*.5f),outwards*.003f);
                            return;
                        }
                        board.Run(P(a,y,0),P(b,y,0),Vector3.Up,outwards,
                            (0,.001f),(0,.049f),(.016f,.062f),(pitch-.018f,.053f),(pitch,.037f),(pitch,.001f));
                    }
                    if(window)
                    {
                        float start=l;
                        foreach(var x in MosqueBays(side))
                        {
                            Run(start,x); // bay coordinate relative to the -.7 m hall axis
                            start=x+1.4f;
                        }
                        Run(start,r);
                    }
                    else Run(l,r);
                }
            }
            if(side!=0)
            {
                Boards(-half,half,.08f,.98f,6,false);
                Boards(-half,half,.98f,3.19f,14,true);
                Boards(-half,half,3.19f,4.52f,8,false);
            }
            else if(front)
            {
                Boards(-half,-2.65f,.08f,2.22f,14,false);
                Boards(-.95f,.11f,.08f,2.22f,14,false);
                Boards(4.33f,half,.08f,2.22f,14,false);
                Boards(-half,.11f,2.22f,3.64f,9,false);
                Boards(4.33f,half,2.22f,3.64f,9,false);
                Boards(-half,half,3.64f,4.52f,6,false);
            }
            else Boards(-half,half,.08f,4.52f,28,false);

            void Base(float l,float r)
            {
                Bar(deep,l,r,.043f,.21f,.056f,.13f);
                Bar(celadon,l,r,.159f,.105f,.080f,.08f);
                zinc.Run(P(l,.22f,0),P(r,.22f,0),Vector3.Up,outwards,
                    (.018f,.046f),(-.012f,.167f),(-.042f,.167f),(-.02f,.046f));
            }
            if(front) { Base(-half,-2.65f); Base(-.95f,.11f); Base(4.33f,half); }
            else Base(-half,half);
            Bar(deep,-half,half,4.26f,.49f,.079f,.084f);
            Bar(trim,-half,half,4.05f,.078f,.108f,.13f);
            Bar(celadon,-half,half,4.175f,.122f,.118f,.028f);
            Bar(trim,-half,half,4.38f,.067f,.124f,.13f);
            Bar(trim,-half,half,4.465f,.083f,.154f,.145f);
            int dentils=Mathf.RoundToInt((2*half-.64f)/.22f);
            for(int i=0;i<dentils;i++)
            {
                float x=(half-.32f)*(2*(i+.5f)/dentils-1);
                Bar(trim,x-.048f,x+.048f,4.296f,.105f,.146f,.077f);
            }
            void Pilaster(float x,float w)
            {
                Upright(deep,x,.15f,4.39f,w+.055f,.079f,.095f);
                Upright(trim,x,.16f,4.29f,w,.126f,.076f);
                Upright(celadon,x,.62f,3.79f,w*.60f,.167f,.013f);
                foreach(var k in new[]{-.29f,.29f})
                    Upright(trim,x+w*k,.56f,3.85f,.029f,.177f,.047f);
                foreach(var (y,h,e) in new[]{(.36f,.25f,.022f),(.53f,.058f,.06f),(3.86f,.08f,.032f),
                    (3.98f,.15f,.058f),(4.1f,.068f,.093f)})
                    Bar(trim,x-w*.5f-e,x+w*.5f+e,y,h,.164f,.12f);
            }
            Pilaster(half-.11f,.44f);
            Pilaster(-half+.11f,.44f);
            if(side == -1) { Pilaster(-.99f,.20f); Pilaster(1.02f,.20f); }
            if(outwards.X>0) { Pilaster(-2.10f,.26f); Pilaster(2.10f,.26f); }
        }
        foreach(var side in new[]{-1,1})
        {
            Elevation(new(-.7f,0,side*5.125f),Vector3.Right,Vector3.Back*side,6.475f,side);
            Elevation(new(-.7f+side*6.475f,0,0),Vector3.Back,Vector3.Right*side,5.125f,0);
        }
        paint.Install(hall,"Siding",MosqueHallPaint);
        light.Install(hall,"SidingVariation","59928a");
        trim.Install(hall,"Capitals",MosqueCornicePaint);
        deep.Install(hall,"ShadowBoards",MosqueRecessPaint);
        celadon.Install(hall,"InsetPanels","86b4a1");
        zinc.Install(hall,"DripEdges",MosqueIronColour,"roof_metal");
        BuildMosqueNicheProjection(hall);
    }

    private void BuildMosqueNicheProjection(Node3D hall)
    {
        // Three faces wrap the niche on the outside of the prayer wall.
        using var skin = new RoofWork();
        using var edging = new RoofWork();
        using var cover = new RoofWork();
        var apex=new Vector3(-.70f,4.01f,-5.17f);
        Vector3[] plan = [new(-1.64f,0,-5.14f),new(-1.31f,0,-5.86f),new(-.09f,0,-5.86f),new(.24f,0,-5.14f)];
        for(int i=0;i<plan.Length;i++)
        {
            var a=plan[i];
            edging.Beam(a,a+Vector3.Up*3.59f,Vector3.Right*.060f,Vector3.Back*.066f);
            if(i==plan.Length-1) break;
            var b=plan[i+1];
            var n=Vector3.Up.Cross(b-a).Normalized();
            FacilitySolid(hall,"NicheFoundation"+i,new(a.DistanceTo(b),4.3f,.14f),
                (a+b)/2+Vector3.Up*1.41f-n*.07f,MosqueHallPaint,"wood_painted_trim",
                new(0,Mathf.Atan2(a.Z-b.Z,b.X-a.X),0));
            for(int j=0;j<22;j++)
                skin.Run(a+Vector3.Up*(.16f*j),b+Vector3.Up*(.16f*j),Vector3.Up,n,
                    (0,0),(.01f,.045f),(.15f,.038f),(.16f,0));
            foreach(var y in new[]{.20f,3.39f,3.53f})
                edging.Beam(a+Vector3.Up*y,b+Vector3.Up*y,n*.096f,Vector3.Up*.048f);
            Vector3 Edge(Vector3 v) => (v+Vector3.Up*3.58f-apex)*1.12f+apex;
            cover.Face(Edge(a), Edge(b), apex,apex,Vector3.Up);
            cover.Beam(Edge(a),apex,Vector3.Right*.018f,Vector3.Up*.023f);
            cover.Beam(Edge(a),Edge(b),n*.04f,Vector3.Up*.04f);
        }
        skin.Install(hall,"NicheWeatherboards","477f78");
        edging.Install(hall,"NicheBargeboards",MosqueCornicePaint);
        cover.Install(hall,"NicheRoof",VillageSeason.Winter?"dfebed":MosqueIronColour,VillageSeason.Winter?"snow_roof":"roof_metal");
    }
}
