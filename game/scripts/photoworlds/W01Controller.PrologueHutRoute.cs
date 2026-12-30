using Godot;

namespace Urman.Godot;

public partial class W01Controller
{
    private static Vector3 HutPathStart => StopPoint(StopRoadFar + 1.1f, 1.2f);

    // Sample the actual walk from the shoulder to a stance just outside the moving door.
    private static Vector3 HutTrailPoint(float fraction)
    {
        var hut = PrologueHutPosition;
        var start = HutPathStart;
        var front = new Vector3(start.X - hut.X, 0f, start.Z - hut.Z).Normalized();
        var right = Vector3.Up.Cross(front);
        var step = hut + front * 2.7f - right * .95f;
        var at = start.Lerp(step, Mathf.Clamp(fraction, 0f, 1f));
        at.Y = ForestGroundHeight(at.X, at.Z);
        return at;
    }

    // At the sill the tracks run square to the door. A straight line from
    // the handset would send the returning walker into the left jamb.
    private static Vector3 HandsetTrailPoint(float d)
    {
        var from = HutTrailPoint(1f);
        var front = (HutPathStart - PrologueHutPosition).Slide(Vector3.Up).Normalized();
        var towardPhone = (LostPhonePoint - from).Slide(Vector3.Up).Normalized();
        return from + front.Lerp(towardPhone, Mathf.SmoothStep(2f, 7f, d)) * d;
    }
}
