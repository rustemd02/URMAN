using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

/// <summary>
/// The ravine separates the clinic and the far-bank quarter. Its stream
/// joins the southern gorge. The shared rim guards meet the same bridge
/// approach in the intact prologue and after the middle span falls.
/// </summary>
public partial class Act1ConnectedWorld
{
    internal const float RavineBridgeZ = -25f;
    // Rim fence and trestles stand this far from the stream centre, on level
    // ground just past the lip.
    private const float RavineRimOffset = 5.0f;
    private const float RavineFenceGap = 1.9f;

    /// <summary>Trampled lane from the corner of the FAP service loop to the bridge.</summary>
    internal static Vector2[] RavineBridgeApproach =>
    [
        AgentBAct1Layout.BridgeApproachAxis[^3], new(RavineCentreX(RavineBridgeZ) - 8f, RavineBridgeZ)
    ];


    private static float RavineCentreX(float z) => (float)AgentBAct1HeightField.RavineCentre(z);

    private IEnumerable<Action> BuildVillageRavineJobs(Node3D core)
    {
        var ravine = new Node3D { Name = "VillageRavine" };
        ravine.SetMeta("presentationOnly", true);
        ravine.SetMeta("collisionOwner", "ravine-blocker");
        ravine.SetMeta("navigationOwner", "none");
        ravine.SetMeta("interactionOwner", "none");
        ravine.SetMeta("presentationRole",
            "seasonal stream between the village and the far-bank quarter");
        core.AddChild(ravine);
        var proxy = new StaticBody3D { Name = "RavineCollisionProxy", CollisionLayer = 2, CollisionMask = 0 };
        proxy.SetMeta("collisionOwner", "ravine-blocker");
        proxy.SetMeta("collisionStatus", "authored-blocker-layer-2");
        ravine.AddChild(proxy);

        // Keep the original creation order, with a frame-budget check between
        // the stream, its guards, the two states of the bridge and the far bank.
        yield return () => ProfileWorldBuildStep("ravine-channel", () => AddChannelReach(ravine, gorge: false));
        yield return () => ProfileWorldBuildStep("ravine-banks", () => AddRavineBanks(ravine));
        yield return () => ProfileWorldBuildStep("ravine-fence", () => AddRavineRimFence(ravine, proxy));
        yield return () => ProfileWorldBuildStep("ravine-bridge", () => AddRavineBridge(ravine, proxy));
        foreach (var job in ProfileAuthoredBuildJobs("ravine-far-bank", BuildRavineFarBankJobs(ravine)))
            yield return job;
    }

    private void AddRavineBridge(Node3D ravine, StaticBody3D proxy)
    {
        AddCollapsedRavineBridge(ravine, proxy);
        _collapsedOpeningBridge = ravine.GetNode<Node3D>("RavineBridgeCollapsed");
        _openingBridgeTrestle = proxy.GetNode<CollisionShape3D>("RavineBridgeTrestleBlocker");
        BuildIntactOpeningBridge(ravine);
        // A return from the far quarter can reach the broken end behind
        // the west trestle. Tie the last two surviving east rail posts.
        // The broken approach already follows the same state as the planks.
        const float lastPost = 8f - 3 * 1.45f;
        var eastDeck = OpeningBridgeRoadHeight(RavineCentreX(RavineBridgeZ) + 5.6f);
        foreach (var sign in new[] { -1, 1 })
            AddRavineLog(_collapsedOpeningBridge, $"EastEndBrace{sign}",
                new(lastPost + .071f, eastDeck + .22f, sign * 1.55f),
                new(lastPost - .11f, eastDeck + .94f, -sign * 1.55f), .052f, "806d53");
        _collapsedOpeningApproach!.AddChild(new CollisionShape3D
        {
            Name = "EastEndBraceContact",
            Position = new(RavineCentreX(RavineBridgeZ) + lastPost, eastDeck + .49f, RavineBridgeZ),
            Shape = new BoxShape3D { Size = new(.23f, 1.03f, 3.14f) }
        });
        // The intact ramp lands at grade, below the later damaged approach.
        // Keep its bearing with the visible state so the higher shoulder
        // cannot protrude through the road during the prologue.
        var cx = RavineCentreX(RavineBridgeZ);
        foreach (var side in new[] { -1, 1 })
        {
            var crib = cx + side * 5.6f;
            var landing = cx + side * 8f;
            AddDeckLandBearing(_intactOpeningBridge!, $"IntactLandBearing_{side}",
                new(crib, RavineBridgeZ), new(landing, RavineBridgeZ), Vector2.Down,
                OpeningBridgeRoadHeight(crib) - .06f, OpeningBridgeRoadHeight(landing) - .06f,
                1.6f, boardThickness: .12f);
        }
    }

    // The west bank adjoins both the photo trail and the new footpaths.
    // On the east bank a surveyed parcel comes within .204 m of the lip.
    // Keep the post and contact on the stream side of that boundary.
    private static float RavineGuardX(float z, int side)
    {
        var setback = side < 0 ? RavineRimOffset : (float)AgentBAct1HeightField.RavineHalfWidth + .08f;
        return RavineCentreX(z) + side * setback;
    }

    private static void AddRavineRimFence(Node3D ravine, StaticBody3D proxy)
    {
        foreach (var side in new[] { -1, 1 })
        {
            var bank = side < 0 ? "West" : "East";
            var mouth = RavineMouth(side);
            Vector2 Point(float z) => new(RavineGuardX(z, side), z);
            AddBankGuard(ravine, proxy, $"RavineRimFence_{bank}_South", mouth.Y,
                RavineBridgeZ - RavineFenceGap, Point, firstPost: false, bordersPhotoTrail: side < 0);
            AddBankGuard(ravine, proxy, $"RavineRimFence_{bank}_North", RavineBridgeZ + RavineFenceGap,
                AgentBAct1HeightField.MaxZ - .16f, Point);
        }
    }

    // Only dress the slopes outside the travelled surfaces. Locate sightlines
    // using the exported footways, so a slight road edit moves the framing too.
    private static void AddRavineBanks(Node3D ravine)
    {
        var walks = OpenPartPlot().Roads.Concat(FarBankPlot().Roads)
            .Where(road => road.Id is "walk-lookout" or "walk-willow" or "walk-river-meadow");
        var views = new List<Vector2>();
        foreach (var walk in walks)
        {
            var stop = walk.Points.MinBy(p => Mathf.Abs(p.X - RavineCentreX(p.Y)));
            views.Add(stop);
            // Frame, rather than fill, each view. Short clumps sit below the
            // near rail, a taller crown grows across the water at the bend.
            var side = stop.X < RavineCentreX(stop.Y) ? -1 : 1;
            var z = stop.Y + (side < 0 ? 4.7f : -5.2f);
            var x = RavineCentreX(z) - side * 2.61f;
            AddVisualTree(ravine, $"RavineBend_{walk.Id}", new(x, 0, z), 4.15f, VegetationStyle.Broadleaf);
            AddRavineRushes(ravine, walk.Id, stop.Y, side);
        }

        // Recesses in the banks hold small stands. Leave both bridge shoulders,
        // the old photograph and the openings between the stands unobstructed.
        var index = 0;
        for (var z = -78f; z < 167f; z += 8.6f + 2.8f * Mathf.Cos(index * 2.83f), index++)
        {
            if (Mathf.Abs(z - RavineBridgeZ) < 6f || Mathf.Abs(z - PhotoBankApproachEntryZ) < 5f
                || views.Any(p => Mathf.Abs(z - p.Y) < 6.1f)) continue;
            var side = Mathf.Sin(z * .45f) < 0 ? -1 : 1;
            var x = RavineCentreX(z) + side * (2.43f + .41f * Mathf.Sin(z * 1.3f));
            AddVisualTree(ravine, $"RavineThicket_{index}", new(x, 0, z),
                2.9f + 1.1f * Mathf.Sin(z * .37f), VegetationStyle.Broadleaf);
            if (index % 3 == 2) AddVisualShrub(ravine, $"RavineBrush_{index}",
                new(x + side * .24f, AgentBAct1HeightField.CollisionGround(x + side * .24f, z + 1.23f), z + 1.23f),
                1.12f, "72704c");
        }
    }

    private static void AddRavineRushes(Node3D ravine, string id, float focus, int side)
    {
        // Two low banks of bent reeds, all rooted in the real sloping bed.
        // Tapered ribbons share a material and a local culling box per bend.
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        var origin = new Vector3(RavineCentreX(focus), 0, focus);
        // The shared grass material bends positive local heights only.
        origin.Y = AgentBAct1HeightField.CollisionGround(origin.X + side * 1.8f, focus) + .1f;
        for (var clump = 0; clump < 8; clump++)
        {
            var z = focus + (clump - 3.5f) * 1.7f + Mathf.Cos(clump * 2.2f);
            var x = RavineCentreX(z) + (clump % 3 == 0 ? -side : side) * (1.72f + .33f * Mathf.Sin(z));
            for (var blade = 0; blade < 13; blade++)
            {
                var a = blade * 2.4f + z;
                var radial = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var p = new Vector3(x, 0, z) + radial * (.055f + blade * .015f);
                p.Y = AgentBAct1HeightField.CollisionGround(p.X, p.Z) - .085f;
                var foot = p - origin;
                var h = (VillageSeason.Winter ? .42f : .65f) * (1f + .35f * Mathf.Cos(a * 2.7f));
                var joint = foot + Vector3.Up * (h * .72f) + radial * .065f;
                var tip = foot + Vector3.Up * h + radial * (.17f + .11f * Mathf.Cos(blade * 1.5f));
                var across = radial.Cross(Vector3.Up) * .019f;
                void Face(Vector3 u, Vector3 v, Vector3 w)
                {
                    var normal = (w - u).Cross(v - u).Normalized();
                    void Emit(Vector3 q)
                    {
                        tool.SetUV(new Vector2(q.Dot(across.Normalized()), q.Y));
                        tool.AddVertex(q);
                    }
                    tool.SetNormal(normal);
                    Emit(u); Emit(v); Emit(w);
                    tool.SetNormal(-normal);
                    Emit(w); Emit(v); Emit(u);
                }
                Face(foot - across, foot + across, joint + across * .76f);
                Face(foot - across, joint + across * .76f, joint - across * .76f);
                Face(joint - across * .76f, joint + across * .76f, tip);
            }
        }
        tool.Index();
        var tint = VillageSeason.Winter ? "98815c" : VillageSeason.Autumn ? "a27a40" : "647641";
        var part = RuralPropGeometry.Part(ravine, "RavineReeds_" + id, tool.Commit(), origin,
            PainterlyMaterialLibrary.ForColor(tint, "grass_tuft"));
        part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        part.VisibilityRangeEnd = 38f;
        part.VisibilityRangeEndMargin = 5f;
        part.SetMeta("visualOnly", true);
    }

    private static void AddCollapsedRavineBridge(Node3D ravine, StaticBody3D proxy)
    {
        var z = RavineBridgeZ;
        var cx = RavineCentreX(z);
        var bridge = new Node3D { Name = "RavineBridgeCollapsed", Position = new Vector3(cx, 0f, z) };
        bridge.SetMeta("presentationOnly", true);
        bridge.SetMeta("visualOnly", true);
        bridge.SetMeta("presentationRole",
            "emergency bridge over the ravine: the middle span has fallen in, both ends still stand; not crossable");
        ravine.AddChild(bridge);

        float Ground(float localX, float localZ = 0f) => AgentBAct1HeightField.CollisionGround(cx + localX, z + localZ);
        var bed = (float)AgentBAct1HeightField.Ground(cx, z);
        var nearDeck = Ground(-5.6f) + .34f;
        var farDeck = Ground(5.6f) + .34f;

        foreach (var (side, deck) in new[] { (-1f, nearDeck), (1f, farDeck) })
        {
            var label = side < 0 ? "Near" : "Far";
            // Log crib abutment, laid crosswise the way village bridges are.
            var cribX = side * 5.6f;
            var cribBase = Ground(cribX) - .45f;
            for (var level = 0; cribBase + level * .28f < deck - .2f; level++)
            {
                var y = cribBase + .14f + level * .28f;
                foreach (var offset in new[] { -1f, 1f })
                {
                    var along = level % 2 == 0;
                    var from = along ? new Vector3(cribX - 1.1f, y, offset * 1.25f) : new Vector3(cribX + offset * .8f, y, -1.6f);
                    var to = along ? new Vector3(cribX + 1.1f, y, offset * 1.25f) : new Vector3(cribX + offset * .8f, y, 1.6f);
                    AddRavineLog(bridge, $"Bridge{label}Crib_{level}_{(offset < 0 ? "a" : "b")}", from, to, .14f, "5b4a3a");
                }
            }
            // Stringers: land end on the bank, open end past the lip.
            var landX = side * 8.0f;
            var openX = side < 0 ? -2.3f : 3.1f;
            // VIS-015: the deck used to stay level all the way to the land end, so
            // it stood proud of (or sank into) the bank with a hard step. The land
            // end now rests on a sill log on its own ground and the deck runs down
            // to it from the crib; past the crib it is level as before.
            var landDeck = Ground(landX) + .26f;
            float DeckAt(float x) => Mathf.Lerp(landDeck, deck,
                Mathf.Clamp((x - landX) / (cribX - landX), 0f, 1f));
            AddRavineLog(bridge, $"Bridge{label}Sill", new Vector3(landX, Ground(landX) + .05f, -1.5f),
                new Vector3(landX, Ground(landX) + .05f, 1.5f), .12f, "4b3d30");
            foreach (var stringerZ in new[] { -1.1f, 0f, 1.1f })
            {
                AddRavineLog(bridge, $"Bridge{label}Stringer_{stringerZ:0.0}",
                    new Vector3(landX, landDeck - .2f, stringerZ), new Vector3(cribX, deck - .2f, stringerZ), .13f, "4f4032");
                AddRavineLog(bridge, $"Bridge{label}StringerSpan_{stringerZ:0.0}",
                    new Vector3(cribX, deck - .2f, stringerZ), new Vector3(openX, deck - .2f, stringerZ), .13f, "4f4032");
            }
            // Deck boards, thinning toward the broken edge.
            var board = 0;
            for (var x = landX; side < 0 ? x < openX - .1f : x > openX + .1f; x -= side * .3f, board++)
            {
                var nearEdge = Math.Abs(x - openX) < 1.2f;
                if (nearEdge && board % 3 == 1) continue;
                var length = nearEdge ? 1.6f + .6f * Mathf.Sin(board * 2.3f) : 3.0f;
                AddVisualBox(bridge, $"Bridge{label}Board_{board}", new Vector3(.26f, .06f, length),
                    new Vector3(x, DeckAt(x) - .04f, nearEdge ? .5f * Mathf.Sin(board * 1.7f) : 0f),
                    board % 4 == 0 ? "6b5a45" : "5f4f3d", "wood", yawDegrees: nearEdge ? 4f * Mathf.Sin(board) : 0f);
            }
            // Railing on both sides; the last post by the break leans out.
            foreach (var railZ in new[] { -1.55f, 1.55f })
            {
                var railLandX = side < 0f && railZ < 0f ? PhotoBankSouthRailStart : landX;
                var postIndex = 0;
                for (var x = railLandX; side < 0 ? x <= openX + .05f : x >= openX - .05f; x -= side * 1.45f, postIndex++)
                {
                    var last = Math.Abs(x - openX) < 1.45f;
                    AddVisualBox(bridge, $"Bridge{label}RailPost_{railZ:0.0}_{postIndex}", new Vector3(.12f, 1.05f, .12f),
                        new Vector3(x, DeckAt(x) + .5f, railZ), "5b4a3a", "wood", rollDegrees: last ? side * 14f : 0f);
                }
                var railEnd = openX + side * .9f;
                AddRavineLog(bridge, $"Bridge{label}Handrail_{railZ:0.0}",
                    new Vector3(railLandX, DeckAt(railLandX) + .98f, railZ), new Vector3(cribX, deck + .96f, railZ), .05f, "6b5a45");
                AddRavineLog(bridge, $"Bridge{label}HandrailSpan_{railZ:0.0}",
                    new Vector3(cribX, deck + .96f, railZ), new Vector3(railEnd, deck + .9f, railZ * 1.04f), .05f, "6b5a45");
            }
            // Both bearing heights follow the board centres above, including the
            // fall from the crib to its sill. The Z axis runs across this deck.
            AddDeckLandBearing(bridge, $"Bridge{label}LandBearing",
                new Vector2(cx + cribX, z), new Vector2(cx + landX, z), new Vector2(0f, 1f),
                deck - .04f, landDeck - .04f, 1.6f);
        }

        // The fallen middle: stringers hang from the near end to the bed, one
        // lies across the stream, boards are scattered on the ice.
        foreach (var (name, from, to) in new[]
                 {
                     ("BridgeFallenStringer_a", new Vector3(-2.2f, nearDeck - .3f, -1.1f), new Vector3(.9f, bed + .35f, -1.6f)),
                     ("BridgeFallenStringer_b", new Vector3(-2.2f, nearDeck - .3f, 1.1f), new Vector3(1.2f, bed + .3f, 2.1f)),
                     ("BridgeFallenStringer_c", new Vector3(3.0f, farDeck - .3f, 0f), new Vector3(.4f, bed + .25f, .6f)),
                     ("BridgeFallenStringer_d", new Vector3(-1.8f, bed + .2f, -2.4f), new Vector3(2.0f, bed + .22f, -.4f))
                 })
            AddRavineLog(bridge, name, from, to, .13f, "4a3b2e");
        for (var i = 0; i < 7; i++)
        {
            AddVisualBox(bridge, $"BridgeFallenBoard_{i}", new Vector3(.26f, .06f, 1.4f + .5f * Mathf.Sin(i * 1.9f)),
                new Vector3(-1.4f + i * .45f, bed + .14f + .05f * (i % 2), 1.6f * Mathf.Sin(i * 2.1f)),
                "5f4f3d", "wood", yawDegrees: 35f * Mathf.Sin(i * 1.3f) + 20f, rollDegrees: 8f * Mathf.Cos(i));
        }

        // Trestles (kozly) across the near end, on the bank before the lip.
        var trestleX = -RavineRimOffset;
        var trestleGround = Ground(trestleX);
        foreach (var poleY in new[] { .95f, .5f })
            AddRavineLog(bridge, $"BridgeTrestlePole_{poleY:0.00}",
                new Vector3(trestleX, trestleGround + poleY, -RavineFenceGap - .2f),
                new Vector3(trestleX, trestleGround + poleY + .04f, RavineFenceGap + .2f), .06f, "7a6a55");
        foreach (var legZ in new[] { -1.4f, 1.4f })
        foreach (var lean in new[] { -1f, 1f })
            AddRavineLog(bridge, $"BridgeTrestleLeg_{legZ:0.0}_{lean:0}",
                new Vector3(trestleX + lean * .45f, trestleGround - .05f, legZ),
                new Vector3(trestleX - lean * .1f, trestleGround + 1.05f, legZ), .05f, "6b5a45");
        foreach (var lean in new[] { -1f, 1f })
            AddRavineLog(bridge, $"BridgeTrestleCross_{lean:0}",
                new Vector3(trestleX + .08f, trestleGround + .2f, lean * -1.3f),
                new Vector3(trestleX + .08f, trestleGround + 1.2f, lean * 1.3f), .07f, "8a7858");
        proxy.AddChild(new CollisionShape3D
        {
            Name = "RavineBridgeTrestleBlocker",
            Position = new Vector3(cx + trestleX, trestleGround + .75f, z),
            Shape = new BoxShape3D { Size = new Vector3(.5f, 1.5f, RavineFenceGap * 2f + .6f) }
        });
    }

    private static IEnumerable<Action> BuildRavineFarBankJobs(Node3D ravine)
    {
        var farBank = new Node3D { Name = "RavineFarBank" };
        farBank.SetMeta("presentationOnly", true);
        farBank.SetMeta("presentationRole", "Заречье: second half of the village beyond the ravine (relayout v3)");
        ravine.AddChild(farBank);
        var (roads, buildings, _) = FarBankPlot();
        yield return () => ProfileWorldBuildStep("ravine-far-bank/roads", () => DrawFarBankRoads(farBank, roads));
        foreach (var building in buildings)
            yield return () => ProfileWorldBuildStep($"ravine-far-bank/{building.Id}",
                () => AddFarBankPublicBuilding(farBank, building));
    }

    /// <summary>A round log between two points (local to <paramref name="parent"/>).</summary>
    private static MeshInstance3D AddRavineLog(Node3D parent, string name, Vector3 from, Vector3 to, float radius, string colour)
    {
        var axis = to - from;
        var up = axis.Normalized();
        var side = Math.Abs(up.Dot(Vector3.Forward)) > .9f ? Vector3.Right : Vector3.Forward;
        var x = side.Cross(up).Normalized();
        var z = x.Cross(up).Normalized();
        var log = new MeshInstance3D
        {
            Name = name,
            Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius * 1.06f, Height = axis.Length(), RadialSegments = 8, Rings = 1 },
            Transform = new Transform3D(new Basis(x, up, z), (from + to) * .5f),
            MaterialOverride = PainterlyMaterialLibrary.ForColor(colour, "wood")
        };
        log.SetMeta("visualOnly", true);
        parent.AddChild(log);
        return log;
    }
}
