using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    // FinishMosqueStreets keeps just this frontage until the adjoining walks
    // have sampled the same graded ground as Tukay and the delivery lane.
    private Vector3[]? _marketParkingGround;

    private void LayMarketParking(System.Action<LaneBatch, LaneFootprint, float> lay,
        LaneBatch drive, LaneBatch path, LaneBatch wear, LaneBatch lines)
    {
        static LaneFootprint Rect(float x0, float z0, float x1, float z1) =>
            new(new(x0, z0), new(x1, z0), new(x1, z1), new(x0, z1));

        // All six face west. At 2.74 m pitch the driver's standing capsule
        // clears the neighbouring centred Niva, including the door offset.
        const float first = 33.55f, pitch = 2.74f, step = first + 3 * pitch;
        const float last = step + 2 * pitch, end = last + pitch;
        const float near = 17f, far = 20.10f, corner = 20.75f, depth = 5.50f;

        // Take the walk round the shop's south wall, past the bench to the
        // existing ramp toe. Keep the low downpipe at (14.55, 34.105) clear.
        lay(path, Rect(2.38f, 32.55f, 15.45f, 33.98f), 0f);
        lay(path, Rect(2.38f, 33.98f, 4.42f, 37.35f), 0f);
        lay(path, Rect(2.38f, 37.35f, 3.225f, 39.70f), 0f);

        // The 2.50 m lane already owns Z 43.90..46.40. Round its two
        // shoulders up to the edge of Tukay without paving either road twice.
        void Flare(float x0, float x1, float w0, float w1)
        {
            lay(drive, new(new(x0, 43.90f - w0), new(x1, 43.90f - w1),
                new(x1, 43.90f), new(x0, 43.90f)), 0f);
            lay(drive, new(new(x0, 46.40f), new(x1, 46.40f),
                new(x1, 46.40f + w1), new(x0, 46.40f + w0)), 0f);
        }
        Flare(2.25f, 2.85f, 1.20f, .56f);
        Flare(2.85f, 3.80f, .56f, .18f);
        Flare(3.80f, 5.25f, .18f, .02f);

        // Continue from the ramp toe, outside the tyre planter (X >= 4.59).
        // Turn before the corner trim and follow the solid wall to the tail
        // of a van backed in from Tukay. The cart returns to the front door.
        lay(path, Rect(2.38f, 39.70f, 4.35f, 43.90f), 0f);
        lay(path, new(new(4.35f, 42.05f), new(5.50f, 43f),
            new(5.50f, 43.90f), new(4.35f, 43.90f)), 0f);
        lay(path, Rect(5.50f, 43f, 11.40f, 43.90f), 0f);
        // A west-facing Niva opens onto the opposite shoulder. Taper the
        // swept strip along the oblique flower bed below the mosque window.
        lay(path, Rect(2.38f, 46.40f, 8.25f, 47.05f), 0f);
        lay(path, new(new(8.25f, 46.40f), new(9.90f, 46.40f),
            new(9.90f, 46.60f), new(8.25f, 47.05f)), 0f);

        lay(path, Rect(15.45f, 32.55f, near, step), 0f);
        lay(path, Rect(15.45f, step, far, 43.25f), 0f);
        // Follow the rotated mosque plinth, whose east corner starts at
        // (18.406, 45.334). The path stays on the nose side of both rows.
        lay(path, new(new(18.65f, 43.25f), new(far, 43.25f),
            new(far, last), new(19.05f, last)), 0f);
        lay(path, new(new(19.05f, last), new(far, last),
            new(corner, end), new(19.78f, end)), 0f);

        // The existing lane, canteen drive and its swept walk own the
        // intersections. Share the aisle all the way to the opposite bays.
        lay(drive, Rect(near, 32.80f, near + depth, step), 0f);
        lay(drive, Rect(near + depth, 33.45f, 29.5f, step), 0f);
        lay(drive, Rect(far, step, 29.5f, last), 0f);
        lay(drive, new(new(far, last), new(29.5f, last),
            new(29.5f, end), new(corner, end)), 0f);

        const float halfLine = .052f;
        for (var i = 0; i < 6; i++)
        {
            var z = first + i * pitch;
            var nose = i < 3 ? near : far;
            var nextNose = i == 5 ? corner : nose;
            var tail = nose + depth;
            if (VillageSeason.Winter)
                lay(wear, new(new(tail, z), new(tail, z + pitch),
                    new(nextNose, z + pitch), new(nose, z)), .004f);

            // One shared line at the offset between the two rows. In the
            // last space the front follows the walk and the lane cuts the
            // outer rear corner, leaving the full hull at (22.82, 48.62).
            lay(lines, Rect(i == 3 ? near : nose, z - halfLine, tail, z + halfLine), .008f);
            var inset = (nextNose - nose) * halfLine / pitch;
            var a = nose + inset;
            var b = nextNose - inset;
            lay(lines, new(new(a, z + halfLine), new(a + .11f, z + halfLine),
                new(b + .11f, z + pitch - halfLine), new(b, z + pitch - halfLine)), .008f);
        }
        lay(lines, Rect(corner, end - halfLine, 24.77f, end + halfLine), .008f);
        _marketParkingGround = null;
    }
}
