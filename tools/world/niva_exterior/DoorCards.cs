using Godot;

namespace Urman.Godot;

public static partial class VehicleVisualFactory
{
    // Trim follows the inner pressing. The crank, lock and handle have their
    // own depth, so they read both from the seat and through the opposite door.
    private static void EarlyDoor(Batch cab, float side)
    {
        const string vinyl = "2c2d30", black = "14161a", chrome = "abaea4", grip = "25272a";
        Vector3 P(float x,float y,float z) => new(side*x,y,z);
        void Pad(float x,float y,float z,float w,float h,float l,float r,string color,float tilt=0)
            => cab.RoundedBox(new(w,h,l),P(x,y,z),r,color,color==chrome?"metal":"vinyl",new(tilt,0,0));
        void Disc(float x,float y,float z,float r,float d,string color)
            => cab.Cylinder(r,d,P(x,y,z),color,color==chrome?"metal":"vinyl",new(0,0,90));
        void Bolt(float x,float y,float z)
        {
            Disc(x,y,z,.0042f,.002f,chrome);
            foreach(float a in new[]{18f,108f})
                cab.Box(new(.0008f,.001f,.0057f),P(x-.001f,y,z),black,"vinyl",new(a,0,0));
        }
        Pad(.717f,.813f,-.027f,.032f,.563f,1.005f,.012f,black);
        Pad(.700f,.815f,-.027f,.022f,.545f,.988f,.010f,vinyl);
        // Rolled upper edge, pile window channel and the mushroom-shaped lock pin.
        Pad(.713f,1.087f,-.026f,.047f,.024f,.99f,.010f,grip);
        Pad(.736f,1.121f,-.016f,.020f,.010f,.953f,.004f,black);
        cab.Cylinder(.011f,.004f,P(.717f,1.10f,.387f),chrome,"metal");
        cab.Cylinder(.0055f,.046f,P(.717f,1.120f,.387f),black,"vinyl");
        cab.Cylinder(.0086f,.016f,P(.717f,1.145f,.387f),grip,"vinyl");
        for (int j=0;j<3;j++)
            cab.Cylinder(.009f,.0011f,P(.717f,1.14f+j*.004f,.387f),black,"vinyl");

        // Stamped vinyl: raised diagonals frame the release and the padded pull.
        Pad(.689f,1.048f,-.364f,.007f,.009f,.217f,.003f,grip);
        Pad(.689f,.985f,-.19f,.007f,.009f,.186f,.003f,grip,44);
        Pad(.689f,.922f,.137f,.007f,.009f,.527f,.003f,grip);
        Pad(.688f,1.008f,-.069f,.011f,.058f,.144f,.005f,grip);
        Pad(.681f,1.008f,-.069f,.005f,.043f,.126f,.002f,black);
        Disc(.674f,1.01f,-.117f,.013f,.016f,grip);
        Pad(.666f,1.011f,-.075f,.012f,.016f,.097f,.005f,chrome,-5);
        Pad(.661f,1.012f,-.075f,.003f,.006f,.080f,.001f,grip,-5);
        // Winder rosette, pressed arm, cap and fluted rotating handle.
        Disc(.689f,.906f,-.301f,.061f,.004f,vinyl);
        Disc(.685f,.906f,-.301f,.050f,.006f,black);
        Disc(.679f,.906f,-.301f,.026f,.010f,chrome);
        Disc(.667f,.906f,-.301f,.022f,.016f,grip);
        Pad(.658f,.863f,-.286f,.016f,.101f,.023f,.007f,grip,-19);
        Disc(.655f,.906f,-.301f,.016f,.013f,black);
        Disc(.648f,.906f,-.301f,.012f,.002f,chrome);
        Disc(.647f,.82f,-.271f,.010f,.023f,chrome);
        Disc(.631f,.82f,-.271f,.015f,.033f,grip);
        for (int j=0;j<5;j++) Disc(.619f+j*.005f,.82f,-.271f,.0156f,.0018f,black);
        Disc(.613f,.82f,-.271f,.009f,.002f,chrome);

        Pad(.678f,.851f,.103f,.032f,.063f,.245f,.014f,black);
        Pad(.648f,.872f,.087f,.076f,.048f,.300f,.019f,grip);
        Pad(.645f,.894f,.087f,.069f,.014f,.298f,.006f,vinyl);
        Pad(.610f,.858f,.087f,.004f,.005f,.266f,.001f,chrome);
        Pad(.645f,.921f,-.088f,.046f,.132f,.041f,.017f,grip,-29);
        Pad(.665f,.977f,-.120f,.052f,.036f,.043f,.016f,grip);
        Disc(.638f,.977f,-.12f,.012f,.004f,black);
        foreach (var z in new[]{.009f,.191f}) Bolt(.659f,.829f,z);

        // Ribbed kick strip, lower bright edge and a continuous rear quarter liner.
        Pad(.687f,.663f,-.025f,.009f,.160f,.925f,.004f,black);
        for (int k=0;k<6;k++)
            Pad(.682f,.600f+k*.025f,-.025f,.010f,.018f,.908f,.0047f,vinyl);
        Pad(.684f,.755f,-.025f,.005f,.004f,.922f,.0015f,chrome);
        Pad(.708f,.844f,.991f,.060f,.506f,.97f,.021f,vinyl);
        Pad(.669f,.898f,.957f,.044f,.058f,.534f,.018f,grip);
        for (int k=0;k<3;k++)
            Pad(.676f,.748f+k*.022f,.984f,.007f,.015f,.863f,.003f,grip);
        // Ribbed rubber over the two existing front mats and seat piping.
        for(int i=0;i<33;i++)
            cab.Box(new(.007f,.004f,.577f),P(.192f+i*.013f,.513f,-.349f),"252525","rubber");
        var seatBasis = Basis.FromEuler(new Vector3(Mathf.DegToRad(12),0,0));
        foreach(float dx in new[]{-.187f,.187f})
        {
            var c=P(.40f,1.02f,.43f)+seatBasis*new Vector3(dx,0,-.061f);
            cab.Beam(c+seatBasis*Vector3.Up*.224f,c-seatBasis*Vector3.Up*.224f,.0031f,"726954","cloth");
            cab.Beam(new(side*.40f+dx,.746f,-.104f),new(side*.40f+dx,.746f,.315f),.003f,"726954","cloth");
        }
    }
}
