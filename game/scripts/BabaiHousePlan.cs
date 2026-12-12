using Godot;

namespace Urman.Godot;

// Survey in house_old_pc metres. Placed objects, the visible rooms and the
// adapter for pre-relocation saves use the very same local frames.
internal static class BabaiHousePlan
{
    public const float West = -5.3f;
    public const float East = 6.5f;
    public const float Back = -7.5f;
    public const float Front = 3.5f;
    public const float Width = East - West;
    public const float Depth = Front - Back;
    public const float CentreX = (West + East) * .5f;
    public const float CentreZ = (Back + Front) * .5f;
    public const float WallWest = West - .1f;
    public const float WallEast = East + .1f;
    public const float WallBack = Back - .1f;
    public const float WallFront = Front + .1f;
    public const float PorchEnd = 5.08f;
    public const float Eave = 7.4f;
    public const float Ridge = 9.9f;
    public const float Storey = 2.8f;
    public const float Slab = .16f;
    public const float Headroom = Storey - Slab;
    public const float Loft = Storey * 2;
    public const float LobbyBack = 1.28f;
    public const float LobbyEast = -1.84f;
    public const float LobbyPassage = 1.66f;
    public const float LobbyAxis = -2.76f;
    public const float FlueX = West + .33f;
    public const float ZalWest = -4.10f;
    public const float ZalBack = -3.60f;
    // The jamb meets the return of the washroom, leaving the full aisle
    // alongside the 3.20 m family table free all the way to the kitchen.
    public const float WashroomWest = 2.70f;
    public const float KitchenDoor = 2.05f;
    public const float KitchenDoorWidth = 1.18f;
    public const float WashroomDoorZ = -5.40f;
    public static readonly Vector3 WashroomArrival = new(3.19f, .05f, WashroomDoorZ);
    // The full entrance bay stays level up to the face of the first riser.
    // The two flights share a straight run and the same northern landing.
    public const float StairWidth = 1.30f;
    public const float StairX = East - StairWidth * .5f;
    public const float StairStart = Front - 1.40f;
    public const float StairTread = .25f;
    public const int StairCount = 16;
    public const float StairRise = Storey / StairCount;
    public const float StairRun = StairTread * StairCount;
    public const float StairEnd = StairStart - StairRun;
    public const float ShaftWest = East - StairWidth;
    // The slab carries the full foot of the next stringer. The underside
    // above the second tread still leaves 2.29 m before the ceiling finish.
    public const float ShaftSouth = StairStart - 2 * StairTread;
    public const float PantryCupboardYaw = -90f;
    public static readonly Vector3 PantryCupboard = new(-4.73f, 1.86f, -3.19f);
    public const float KitchenYaw = 90f;
    public static readonly Vector3 Kitchen = new(-2.6f, 0, -8.8f);
    public const float KitchenTableZ = -5.22f;
    public static readonly Vector3 Bedroom = new(-5, Storey, -3.8f);
    public static readonly Vector3 Hall = new(0, Storey, -.5f);
    public static readonly Vector3 Washroom = new(-1, 0, -7.4f);
    public static readonly Vector3 Attic = new(0, Storey, -2);
    public static readonly Vector3 KitchenArrival = new(.25f, .05f, -5.55f);
    public static readonly Vector3 LoftArrival = new(StairX, Loft + .05f, StairEnd - .70f);
    // The change of pitch sits just outside the attic wall. Its steep
    // returns bring the visible eaves to the second-storey ceiling without
    // taking headroom from the landing or the bed under the roof.
    public const float RoofHalfRun = Width * .5f + .28f;
    public const float RoofEdge = Width * .5f + 1f;
    public const float RoofKnee = Ridge - RoofHalfRun * (Ridge - Eave) / (Width * .5f);
    public const float RoofDrip = Loft - .14f;
    public const string JoineryScene = "res://assets/generated/babai_joinery.glb";
}
