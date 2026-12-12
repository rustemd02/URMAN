using Godot;

namespace Urman.Godot;

// Two little 16-bit panoramas, drawn once at the size of the masthead.
public partial class OldPcPortalBanner : Control
{
    internal bool Wiki;
    internal bool HighContrast;
    internal float TextScale = 1;
    internal int Collected;
    public override void _Ready()
    {
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Ignore;
        Resized += QueueRedraw;
    }
    public override void _Draw()
    {
        if (Size.X < 1 || Size.Y < 1) return;
        float px = Size.Y / 32;
        int w = (int)Math.Ceiling(Size.X / px);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One * px);
        void R(int x,int y,int width,int h,string tint) =>
            DrawRect(new Rect2(x,y,width,h),new Color(tint));
        var dark = Wiki ? "093e43" : "18293c";
        R(0,0,w,32,HighContrast ? "09121a" : dark);
        if (!HighContrast)
        {
            // Reserve a quiet left edge for the logotype.
            if (Wiki)
            {
                R(0,0,w,25,"167893"); R(0,10,w,15,"3199a4"); R(0,15,w,10,"71c4ba");
                for (int i=0;i<5;i++)
                {
                    int x=w-50-i*67, y=i%2==0?4:8;
                    R(x,y,21,2,"e7ffee"); R(x+6,y-2,10,3,"e7ffee"); R(x-5,y+2,37,1,"abe7d6");
                }
                R(0,21,w,8,"7daa45");
                for(int x=w;x>0;x-=3)
                {
                    int n=2+(x*x%11+11)%11;
                    R(x,24-n,3,n,"307454"); R(x+1,23-n,1,n,"307454");
                }
                R(0,24,w,4,"97bf3a"); R(0,28,w,4,"53742f");
                for(int i=0;i<5;i++)
                {
                    int x=w-45-i*44;
                    var roof = i%2==0 ? "bb4936" : "397286";
                    R(x,16,24,10,"68482e"); R(x+1,17,22,8,"bd7d4a");
                    R(x+16,7,3,7,"5f493e");
                    for(int j=0;j<7;j++) R(x-2+j,15-j,28-2*j,1,j==0?"51362d":roof);
                    for(int j=0;j<3;j++)
                    {
                        R(x+3+7*j,18,4,6,"eeefb5"); R(x+4+7*j,19,2,4,"27647f");
                    }
                    R(x-10,15,2,12,"f4e9be");
                    for(int j=0;j<4;j++) R(x-11-j,5+2*j,4+2*j,7,"477b31");
                    R(x-12,9,4,5,"9ebd3c"); R(x-10,6,2,3,"9ebd3c");
                }
                for(int x=w;x>0;x-=5) R(x,29+x%2,2,1,x%3==0?"fff4bc":"d3de44");
            }
            else
            {
                R(0,7,w,16,"513069"); R(0,13,w,10,"9b4267"); R(0,17,w,7,"e4624b");
                for (int i=0;i<47;i++) R(w-i*43%w,i*7%12,1,1,"ffdc94");
                R(w-113,4,10,13,"ffc75e"); R(w-115,6,14,9,"ffc75e");
                R(w-117,9,16,3,"ffc75e");
                for(int i=0;i<90;i++) R(w-i*6,14+i*23%9,8,11,"553052");
                R(0,26,w,6,"161831");
                for(int x=w-4;x>0;x-=60)
                {
                    R(x,4,1,23,"191737"); R(x-3,6,7,1,"191737");
                    for(int j=0;j<60;j++) R(x-j,6+j*(60-j)/200,1,1,"191737");
                }
                // Eastbound electric train with a lit cab.
                for(int i=0;i<6;i++)
                {
                    int x=w-56-i*43;
                    R(x+3,14,35,2,"ffb56b"); R(x,16,42,8,"e84032");
                    R(x,22,42,2,"f9e1a3"); R(x,24,42,2,"6a273c");
                    for(int j=0;j<6;j++) R(x+2+j*6,17,4,4,j%3==2?"312a48":"ffe17e");
                    R(x+3,26,6,2,"523e62"); R(x+32,26,6,2,"523e62");
                    if(i==0)
                    {
                        R(x+37,16,5,5,"312a48"); R(x+41,22,2,2,"fff6b8");
                        R(x+43,23,11,1,"ffb973");
                    }
                }
                R(0,28,w,1,"90758d");
                for(int x=w;x>0;x-=7) R(x,29,4,1,"705572");
            }
            int panel = Math.Min(108,w);
            R(0,0,panel,32,dark);
            for (int i=0;i<8;i++) R(panel+i*2,i*4,2,32-i*4,dark);
        }
        var yellow = HighContrast ? "ffffff": Wiki ? "cbff67" : "ff9650";
        R(0,31,w,1,yellow);
        DrawSetTransform(Vector2.Zero);
        void Type(string text,float x,float y,int size,string tint) =>
            DrawString(ThemeDB.FallbackFont,new Vector2(x*px,y*px),text,HorizontalAlignment.Left,-1,
                (int)(size*TextScale),new Color(tint));
        if (Wiki) Type("ТАТ.ВИКИ",6,17,40,"ffffff");
        else
        {
            Type("ВАКЫТ",6,17,37,"ffffff");
            Type("ONLINE",53,17,37,yellow);
        }
        Type(Wiki ? "КАРА-УРМАН   /   КАРТОТЕКА" : "№ 1842    ВЕЧЕРНИЙ ВЫПУСК",6,26,15,yellow);
        if (w<175) return;
        DrawRect(new Rect2((w-55)*px, 2*px, 52*px, 11*px), new Color(dark));
        Type($"МАРКИ   {Collected:00}/16",w-50,10,15,yellow);
    }
}
