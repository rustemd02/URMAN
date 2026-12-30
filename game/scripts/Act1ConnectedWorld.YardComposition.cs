using Godot;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void ComposeBabaiYard()
    {
        var core = GetNode<Node3D>("Act1CoreWorldGreybox");
        var hidden = 0;
        void Hide(Node node, string reason)
        {
            var gameplay = new[] { node }.Concat(FindDescendants<Node>(node)).Where(IsProtectedGameplayNode).ToArray();
            if (gameplay.Length > 0)
                throw new InvalidOperationException($"Yard composition target carries gameplay: {node.GetPath()}");
            node.SetMeta("connectedWorldSuppressionReason", "yard composition 2026-09-25: " + reason);
            HidePresentationNode(node);
            hidden++;
        }
        // RetireAgentBBabaiSideFenceSpan already owns the old kit gate,
        // its north rails and the corresponding physical contacts.
        // Generated Plant indices change when a street gains a real verge.
        // Match source-confirmed variant/root instead of suppressing whichever
        // unrelated sapling happens to inherit the old numerical name.
        var plants = core.GetNodeOrNull<Node3D>("AgentBExteriorWorld/AgentB_PlantedFoliage")
            ?.GetChildren().OfType<Node3D>() ?? Enumerable.Empty<Node3D>();
        foreach (var duplicate in new[]
        {
            (Variant: "WinterBirch_1", Root: new Vector2(-29f, 6.4f), Reason: "bare sapling standing in the yard's working area"),
            (Variant: "WinterWillow_1", Root: new Vector2(-25.704922f, 5.9302864f), Reason: "bare willow standing in the yard's working area")
        })
        {
            var targets = plants.Where(n =>
            {
                var at = n.GlobalPosition;
                return new Vector2(at.X, at.Z).DistanceSquaredTo(duplicate.Root) < .0001f
                    && n.HasMeta("plantVariant") && n.GetMeta("plantVariant").AsString() == duplicate.Variant;
            }).ToArray();
            // The planting follows the street axes; after relayout v3 a sapling may no longer grow here.
            if (targets.Length > 1) throw new InvalidOperationException(
                $"Yard composition root match count {targets.Length}: {duplicate.Variant}@{duplicate.Root}");
            foreach (var target in targets) Hide(target, duplicate.Reason);
        }

        // The kit gate planted on the entry path, two metres inside the real gate.
        var entryGate = new Vector2(-22.5f, 2.6f);
        var placements = new List<Node3D>();
        foreach (var gate in core.FindChildren("Gate_CrookedTimber*", "", true, false))
        {
            if (gate.GetParent() is not Node3D placement || placement == core || !placement.IsVisibleInTree()) continue;
            var at = placement.GlobalPosition;
            if (new Vector2(at.X, at.Z).DistanceTo(entryGate) >= 1.4f || placements.Contains(placement)) continue;
            // A nested gate can match before its parent's own gate child.
            // Preserve the original parent-first order before hiding anything.
            var childIndex = placements.FindIndex(other => placement.IsAncestorOf(other));
            if (childIndex < 0) placements.Add(placement);
            else placements.Insert(childIndex, placement);
        }
        foreach (var placement in placements)
            Hide(placement, "kit gate standing on the entry path inside the real gate");
        SetMeta("babaiYardDeclutterHidden", hidden);
        GD.Print($"act1-yard-composition: hidden={hidden}");
    }

    // ── VIS-014: one prop contact on the deck ────────────────────────────────
    // The repair corner is stored inside the tool barn: the barn's own plank Floor
    // (a 10 cm deck) is what actually carries its legs, while every support member
    // was originally let down onto CollisionGround, the terrain *under* that deck.
    // After the store was built the four legs of the sawhorse, the four shelf legs
    // and the two gangway legs therefore ended either below the planks (piercing
    // the deck, duplicate support volume) or above them (floating).
    // The pass seats each member's own foot on the deck top with the same authored
    // 4 mm clearance the terrain feet use, keeps the top exactly where its load
    // sits, and trims away only what the deck already carries.

    /// <summary>VIS-014: a visible contact gap or penetration larger than this is a
    /// defect; the card allows at most 1 cm on visible contacts.</summary>
    internal const float DeckContactTolerance = .010f;

    /// <summary>VIS-014: the authored air the foot keeps above its support — the
    /// same 4 mm the terrain-seated yard feet use, so a deck foot and a ground foot
    /// read the same way.</summary>
    internal const float DeckContactClearance = .004f;

    /// <summary>VIS-014: member names that carry something.</summary>
    internal static readonly string[] DeckSupportMemberTokens = ["Leg", "RoofPost", "Support"];

    /// <summary>Seats every yard piece stored on a real deck onto that deck. Runs
    /// after the storage pass and before the kit blockers are baked.</summary>
    private void SeatYardPropsOnSupportDecks(Node3D core)
    {
        var barn = core.GetNodeOrNull<Node3D>("BabaiStorageBarn");
        if (barn?.GetNodeOrNull<MeshInstance3D>("Floor") is not { } deck || deck.Mesh is null) return;
        var planks = deck.GlobalTransform * deck.GetAabb();
        var deckTop = planks.End.Y;
        var seats = 0; var trimmed = 0; var letDown = 0; var worst = 0f;
        var edited = new HashSet<ulong>();
        var editedShapes = new HashSet<ulong>();
        foreach (var stored in FindDescendants<Node3D>(core).Where(n => n.HasMeta("storedIn")))
        {
            if (stored.GetMeta("storedIn").AsString() != barn.Name.ToString()) continue;
            if (FindDescendants<InteractionTarget>(stored).Any())
                throw new InvalidOperationException("Deck seating target carries gameplay: " + stored.GetPath());
            foreach (var member in RuralPropGeometry.SupportMembers(stored, DeckSupportMemberTokens))
            {
                var box = member.GlobalTransform * member.GetAabb();
                var centre = new Vector2(box.GetCenter().X, box.GetCenter().Z);
                if (centre.X < planks.Position.X - .06f || centre.X > planks.End.X + .06f
                    || centre.Y < planks.Position.Z - .06f || centre.Y > planks.End.Z + .06f) continue;
                var deviation = RuralPropGeometry.SeatSupportFoot(member, deckTop, DeckContactClearance,
                    DeckContactTolerance, editedShapes);
                if (Mathf.Abs(deviation) <= .00001f || !edited.Add((ulong)member.GetInstanceId())) continue;
                seats++;
                worst = Mathf.Max(worst, Mathf.Abs(deviation));
                if (deviation < 0f) trimmed++; else letDown++;
            }
        }
        // The four-legged sawhorse is the card's own criterion: four feet, not
        // three, not a single block under the whole stand.
        var trestleFeet = FindDescendants<MeshInstance3D>(core)
            .Count(m => m.Name.ToString().StartsWith("TrestleLeg", StringComparison.Ordinal) && m.IsVisibleInTree());
        var after = core.GetNodeOrNull<Node3D>("YardRepairCorner");
        var underDeck = after is null ? 0 : RuralPropGeometry.SupportMembers(after, DeckSupportMemberTokens)
            .Count(m => (m.GlobalTransform * m.GetAabb()).Position.Y < planks.Position.Y + .002f);
        if (trestleFeet != 4) GD.PushWarning($"VIS-014: the yard sawhorse carries {trestleFeet} visible legs, expected 4");
        SetMeta("deckSeatsCorrected", seats);
        SetMeta("deckTrimmedBuried", trimmed);
        SetMeta("deckLetDownFloating", letDown);
        SetMeta("deckWorstDeviationM", worst);
        SetMeta("deckUndersidePiercing", underDeck);
        SetMeta("deckContactToleranceM", DeckContactTolerance);
        SetMeta("sawhorseFootCount", trestleFeet);
        GD.Print($"act1-deck-seat: deck={deck.GetPath()} topY={deckTop:F3} seats={seats} trimmed={trimmed} "
            + $"letDown={letDown} worst={worst * 1000f:F1}mm sawhorseFeet={trestleFeet} undersidePiercing={underDeck}");
    }

    // The catalog's yard and its dwelling have independent scales. In narrow
    // parcels the original bench or stack ends up across the line to the seni.
    // Work in metres at the finished wall, before the same meshes are baked
    // into the parcel's static contact surface. Never move an individual leg.
    internal static void ArrangeHouseholdYard(Node3D visual, string stableId)
    {
        var wall = visual.FindChildren("*_Dwelling_Street_Wall_LOD0", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().FirstOrDefault();
        var yard = visual.FindChildren("*_Yard", nameof(Node3D), true, false).OfType<Node3D>().FirstOrDefault();
        if (wall?.Mesh is null || yard is null) return;
        var pieces = FindDescendants<MeshInstance3D>(yard).Where(m => m.Mesh is not null &&
            (m.Name.ToString().Contains("_Yard_Bench", StringComparison.Ordinal)
                || m.Name.ToString().Contains("_Yard_WoodStack", StringComparison.Ordinal))).ToArray();
        if (pieces.Length == 0) return;

        var face = wall.GetAabb();
        var origin = wall.ToGlobal(new(face.GetCenter().X, 0, face.End.Z));
        origin.Y = visual.GlobalPosition.Y + DeckContactClearance;
        var frame = new Transform3D(wall.GlobalBasis.Orthonormalized(), origin);
        visual.SetMeta("gardenWallFrame", visual.GlobalTransform.AffineInverse() * frame);
        var toFrame = frame.AffineInverse();
        Aabb Extent(MeshInstance3D member) => toFrame * member.GlobalTransform * member.GetAabb();
        var stack = pieces.FirstOrDefault(m => m.Name.ToString().Contains("WoodStackBase", StringComparison.Ordinal));
        var seat = pieces.FirstOrDefault(m => m.Name.ToString().Contains("BenchSeat", StringComparison.Ordinal));
        if (stack is not null)
        {
            // Lay the loose lengths flat next to each other on their actual
            // bearer. The old diagonal pile left the upper length in the air.
            var baseBox = Extent(stack);
            var logs = pieces.Where(m => m != stack).OrderBy(m => m.Name.ToString(), StringComparer.Ordinal).ToArray();
            for (var i = 0; i < logs.Length; i++)
            {
                var log = logs[i];
                log.Basis = Basis.Identity;
                var box = Extent(log);
                var z = baseBox.Position.Z + baseBox.Size.Z * ((i + .5f) / logs.Length);
                log.GlobalPosition += frame.Basis * new Vector3(baseBox.GetCenter().X - box.GetCenter().X,
                    baseBox.End.Y - box.Position.Y, z - box.GetCenter().Z);
            }
        }
        var bounds = pieces.Select(Extent).Aggregate((a, b) => a.Merge(b));
        // Leave the left window free for the seasonal table and the right
        // corner for the return towards the side entrance.
        var seed = TimberHomeStyle.StableHash(stableId);
        var x = face.Size.X * wall.GlobalBasis.X.Length() * (.044f + seed % 5 * .024f);
        var shift = new Vector3(x - bounds.GetCenter().X, -bounds.Position.Y, .16f - bounds.Position.Z);
        var heightScale = seat is null ? 1f : .47f / Mathf.Max(.1f, Extent(seat).End.Y - bounds.Position.Y);
        var fit = new Transform3D(Basis.Identity.Scaled(new(1, heightScale, 1)), Vector3.Zero);
        foreach (var piece in pieces)
        {
            var local = toFrame * piece.GlobalTransform;
            local.Origin += shift;
            piece.GlobalTransform = frame * fit * local;
        }
        yard.SetMeta("yardGroup", stack is null ? "work-seat" : "storage-wood");
    }

    // A kitchen garden has a sunny strip between the window and the fence.
    // The cart lane, the doorstep turn, the work table, the side passage to
    // the shed and the night brazier have priority over a second row.
    private void PlantHouseholdGardens(Node3D owner, IReadOnlyList<YardLot> lots)
    {
        if (AddressRegistry is not { } registry || AuthoredWorld is not { } world) return;
        var cells = new Dictionary<Vector2I, FrontageMesh>();
        var planted = 0;
        foreach (var lot in lots)
        {
            if (lot.Kind != "parcel" || FrontEntrance(lot) is not { } entry
                || !registry.Addresses.TryGetValue(lot.Id, out var address)
                || !registry.Buildings.TryGetValue(address.BuildingId, out var house)
                || world.ObjectRoot(house.SourceKey)?.GetNodeOrNull<Node3D>("Visual") is not { } visual
                || !visual.HasMeta("gardenWallFrame")) continue;

            var seed = TimberHomeStyle.StableHash(lot.Id);
            if (seed % 5 == 0) continue; // open work yard
            var frame = visual.GlobalTransform * visual.GetMeta("gardenWallFrame").AsTransform3D();
            var front = frame.Basis.Z;
            var right = frame.Basis.X;
            var gateDepth = (entry.Ground - frame.Origin).Dot(front);
            var start = seed % 9 == 2 || lot.Id == "ADR-H049" ? 4.42f : 2.45f;
            var length = Mathf.Min(gateDepth - start - .88f, 2.18f + (seed >> 5) % 4 * .42f);
            if (length < 1.48f) continue;
            var across = new Vector2(right.X, right.Z);
            var down = new Vector2(front.X, front.Z);
            var bedStart = new Vector2(frame.Origin.X, frame.Origin.Z) + down * start;
            var count = (seed >> 3) % 3 == 0 ? 2 : 1;
            for (var i = 0; i < count; i++)
            {
                var at = bedStart + across * (-1.18f + i * 1.03f);
                bool Clear(Vector2 point)
                {
                    if ((point - entry.Centre).Dot(entry.Along) > -1.84f) return false;
                    for (var j = 0; j < lot.Corners.Length; j++)
                    {
                        var a = lot.Corners[j];
                        var b = lot.Corners[(j + 1) % lot.Corners.Length];
                        if (a.DirectionTo(b).Cross(point - a) > -.58f) return false;
                    }
                    return true;
                }
                var edge = across * .36f;
                var end = at + down * length;
                if (!Clear(at - edge) || !Clear(at + edge) || !Clear(end - edge) || !Clear(end + edge)) break;
                var cell = new Vector2I(Mathf.FloorToInt(at.X / 40), Mathf.FloorToInt(at.Y / 40));
                if (!cells.TryGetValue(cell, out var mesh)) cells[cell] = mesh = new FrontageMesh();
                ShapeGardenRow(mesh, at, across, down, length, seed + (uint)i);
                planted++;
            }
        }
        if (cells.Count == 0) return;
        var soil = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, Roughness = .96f, CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        foreach (var (cell, mesh) in cells)
        {
            var bed = new MeshInstance3D
            {
                Name = $"KitchenGardens_{cell.X}_{cell.Y}", Mesh = mesh.Commit(soil),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 48f
            };
            bed.SetMeta("visualOnly", true);
            owner.AddChild(bed);
        }
        owner.SetMeta("kitchenGardenRows", planted);
    }

    private static void ShapeGardenRow(FrontageMesh mesh, Vector2 start, Vector2 right, Vector2 forward, float length, uint seed)
    {
        var snow = VillageSeason.Winter;
        var autumn = VillageSeason.Autumn;
        var earth = new Color(snow ? "cbd8e2" : autumn ? "543e2d" : "69513a").SrgbToLinear();
        var crown = new Color(snow ? "e2e8eb" : autumn ? "705436" : "7a6449").SrgbToLinear();
        var strokes = Mathf.CeilToInt(length / .38f);
        Vector3 Ground(float x, float z, float rise)
        {
            var p = start + right * x + forward * z;
            return new(p.X, AgentBAct1HeightField.CollisionGround(p.X, p.Y) + rise, p.Y);
        }
        // Low furrows follow the same sampled ground as feet and wheels.
        // Taper both ends back into it, rather than leaving cut vertical caps.
        var previous = new Vector3[5];
        var current = new Vector3[5];
        var height = snow ? .17f : .103f;
        for (var i = 0; i <= strokes; i++)
        {
            var z = length * i / strokes;
            var h = i == 0 || i == strokes ? -.015f : height + .012f * Mathf.Sin(i * 3.8f + seed % 17);
            var w = .331f + .013f * Mathf.Sin(i * 4.4f + seed % 11);
            current[0] = Ground(-w, z, -.018f);
            current[1] = Ground(-w * .68f, z, h * .84f);
            current[2] = Ground(0, z, h);
            current[3] = Ground(w * .68f, z, h * .84f);
            current[4] = Ground(w, z, -.018f);
            if (i > 0)
                for (var j = 0; j < 4; j++)
                {
                    var normal = (current[j] - previous[j]).Cross(previous[j + 1] - previous[j]).Normalized();
                    mesh.Quad(previous[j], current[j], current[j + 1], previous[j + 1],
                        normal.Y < 0 ? -normal : normal, j is 0 or 3 ? earth : crown);
                }
            (previous, current) = (current, previous);
        }
        if (snow) return;

        var broad = seed % 2 == 0;
        var leaves = new Color(autumn ? "a9874d" : broad ? "748f46" : "849c4b").SrgbToLinear();
        var dark = new Color(autumn ? "73532f" : broad ? "395b37" : "526d31").SrgbToLinear();
        var spacing = broad ? .32f : .21f;
        for (var row = 0; row < 2; row++)
        for (var z = .37f + row * spacing * .47f; z < length - .32f; z += spacing)
        {
            var foot = Ground(row == 0 ? -.14f : .14f, z, .068f);
            var turn = z * 2.4f + seed % 11;
            for (var k = 0; k < (autumn ? 3 : 6); k++)
            {
                var angle = turn + k * 2.4f;
                var axis = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                var side = axis.Cross(Vector3.Up) * (autumn || !broad ? .011f : .048f);
                var reach = autumn ? .052f : broad ? .14f : .068f;
                var rise = autumn ? .092f : broad ? .122f : .24f;
                var heart = foot + axis * (reach * .54f) + Vector3.Up * (rise * .83f);
                var tip = foot + axis * reach + Vector3.Up * (rise * (1f + .18f * Mathf.Sin(angle)));
                mesh.Quad(foot, heart + side, tip, heart - side, (Vector3.Up * reach - axis * rise).Normalized(),
                    k % 2 == 0 ? leaves : dark);
            }
        }
    }

    // ── VIS-024: one yard's biography through two groups ──────────────────────
    // The east holding is the passport's working household (H04). Two groups must
    // read from the gate: where you enter, and where wood is stored and work
    // happens. Nothing is added here and nothing is deleted — only existing pieces
    // of these two groups move, and only when they sit on the yard's own walking
    // line. A piece that already leaves the line clear keeps its authored pose.

    /// <summary>VIS-024: the free corridor the pass must preserve — a person plus
    /// an arm's width of clearance on either side.</summary>
    internal const float YardCorridorHalfWidth = .45f;

    /// <summary>VIS-024: the least clear width the corridor may keep after a move.</summary>
    internal const float YardCorridorMinWidth = .90f;

    private void ComposeEastHoldingWorkYard(Node3D core)
    {
        var parcel = FindDescendants<Node3D>(core)
            .FirstOrDefault(n => n.Name == "EastStreetMidParcel" && n.IsVisibleInTree());
        if (parcel?.GetNodeOrNull<Node3D>("EastStreetMidFacade") is not { } facade) return;
        var woodpile = parcel.GetNodeOrNull<Node3D>("EastStreetMidWoodpile");
        var yard = parcel.GetNodeOrNull<Node3D>("EastStreetMidYard");
        if (woodpile is null && yard is null) return;
        var registry = AddressRegistry;
        var lot = YardLots().Where(l => l.Kind != "keep")
            .OrderBy(l => l.Centre.DistanceSquaredTo(new Vector2(facade.GlobalPosition.X, facade.GlobalPosition.Z)))
            .FirstOrDefault();
        if (registry is null || lot is null
            || lot.Centre.DistanceSquaredTo(new Vector2(facade.GlobalPosition.X, facade.GlobalPosition.Z)) > 64f) return;
        if (!registry.Addresses.TryGetValue(lot.Id, out var address)
            || !registry.Buildings.TryGetValue(address.BuildingId, out var building)
            || !registry.AccessPoints.TryGetValue(address.AccessId, out var access)) return;

        var door = new Vector2((float)building.Position.X, (float)building.Position.Z);
        var gate = new Vector2((float)access.Position.X, (float)access.Position.Z);
        // The walking line: from the street through the yard gate to the door, and
        // two metres back out to the street approach, which is the same line.
        var towardStreet = gate - door;
        if (towardStreet.LengthSquared() < .01f) return;
        towardStreet = towardStreet.Normalized();
        var lane = (Start: gate + towardStreet * 2f, End: door);

        var before = CountYardInstances(core, parcel);
        var wallAxis = new Vector2(facade.GlobalBasis.Z.X, facade.GlobalBasis.Z.Z);
        var moved = 0;
        if (woodpile is not null && !FindDescendants<InteractionTarget>(woodpile).Any())
        {
            // Group 1 — storage: the stack is laid along the house's own wall axis
            // (the delivery line ends there), never at a stray angle, and it steps
            // off the walking line to the side it already stands on.
            woodpile.RotationDegrees = new Vector3(0f, YawOf(wallAxis), 0f);
            woodpile.SetMeta("yardGroup", "storage-wood");
            woodpile.SetMeta("yardGroupReason",
                "firewood stacked along the dwelling wall where the delivery line ends, off the pedestrian line");
            moved += StepOffLane(woodpile, lane, facade) ? 1 : 0;
        }
        if (yard is not null)
        {
            // Group 2 — work: the yard bench is the one seat in this yard. It
            // belongs to the working side; if it stands on the entering line it
            // steps off it, otherwise it stays exactly as authored.
            foreach (var bench in FindDescendants<Node3D>(yard)
                         .Where(n => n.Name.ToString().StartsWith("VariantA_Yard_Bench", StringComparison.Ordinal))
                         .Where(n => n.GetParent() is null
                             || !n.GetParent().Name.ToString().StartsWith("VariantA_Yard_Bench", StringComparison.Ordinal))
                         .ToArray())
            {
                if (FindDescendants<InteractionTarget>(bench).Any()) continue;
                bench.SetMeta("yardGroup", "work-seat");
                if (StepOffLane(bench, lane, facade)) moved++;
                else bench.SetMeta("yardGroupReason", "already off the entering line; kept its authored pose");
            }
        }
        var after = CountYardInstances(core, parcel);
        var corridor = CorridorClearWidth(core, parcel, lane);
        SetMeta("eastHoldingYardGroups", 2);
        SetMeta("eastHoldingYardMoves", moved);
        SetMeta("eastHoldingVisibleInstancesBefore", before);
        SetMeta("eastHoldingVisibleInstancesAfter", after);
        SetMeta("eastHoldingCorridorWidthM", corridor);
        GD.Print($"act1-yard-biography: lot={lot.Id} groups=2 moves={moved} instances={before}->{after} "
            + $"corridor={(corridor < 0f ? 0f : corridor):F2}m (min {YardCorridorMinWidth:F2}m)");
    }

    private static int CountYardInstances(Node3D core, Node3D parcel)
    {
        var inParcel = FindDescendants<MeshInstance3D>(parcel).Count(m => m.IsVisibleInTree() && m.Mesh is not null);
        var fences = core.GetNodeOrNull<Node3D>("YardFences");
        return inParcel + (fences is null ? 0 : FindDescendants<MeshInstance3D>(fences)
            .Count(m => m.IsVisibleInTree() && m.Mesh is not null));
    }

    /// <summary>Yaw that turns a model's local +X into the given world direction.</summary>
    private static float YawOf(Vector2 direction)
        => Mathf.RadToDeg(Mathf.Atan2(-direction.Y, direction.X));

    /// <summary>VIS-024: steps one existing piece off the yard's walking line, on
    /// the side it already stands on, far enough that a person plus an arm's width
    /// still passes. Returns false — and changes nothing — when the piece is
    /// already clear, when it is not needed, or when the only free direction would
    /// push it into the dwelling.</summary>
    private static bool StepOffLane(Node3D piece, (Vector2 Start, Vector2 End) lane, Node3D house)
    {
        var box = BoundsOf(piece);
        if (box.Size == Vector3.Zero) return false;
        var length = lane.Start.DistanceTo(lane.End);
        if (length < .01f) return false;
        var step = (lane.End - lane.Start) / length;
        var across = new Vector2(step.Y, -step.X);
        var centre = new Vector2(box.GetCenter().X, box.GetCenter().Z);
        var x0 = Mathf.Min(box.Position.X, box.End.X); var x1 = Mathf.Max(box.Position.X, box.End.X);
        var z0 = Mathf.Min(box.Position.Z, box.End.Z); var z1 = Mathf.Max(box.Position.Z, box.End.Z);
        var radius = Mathf.Max(x1 - x0, z1 - z0) * .5f + YardCorridorHalfWidth;
        for (var t = 0f; t <= length + .001f; t += .2f)
        {
            var p = lane.Start + step * Mathf.Min(t, length);
            var dx = Mathf.Max(0f, Mathf.Max(x0 - p.X, p.X - x1));
            var dz = Mathf.Max(0f, Mathf.Max(z0 - p.Y, p.Y - z1));
            if (Mathf.Sqrt(dx * dx + dz * dz) >= radius) continue;
            var signed = (centre - p).Dot(across);
            var side = signed >= 0f ? 1f : -1f;
            var offset = (radius - Mathf.Abs(signed)) * side;
            if (Mathf.Abs(offset) < .001f) continue;
            var moved = new Vector3(across.X * offset, 0f, across.Y * offset);
            if (IntersectsHouse(box, moved, house)) continue;
            piece.GlobalPosition += moved;
            piece.SetMeta("yardCorridorStepM", offset);
            return true;
        }
        return false;
    }

    private static bool IntersectsHouse(Aabb piece, Vector3 shift, Node3D house)
    {
        var shell = BoundsOf(house);
        if (shell.Size == Vector3.Zero) return false;
        var moved = new Aabb(piece.Position + shift - Vector3.One * .02f, piece.Size + Vector3.One * .04f);
        var grown = new Aabb(shell.Position - Vector3.One * .1f, shell.Size + Vector3.One * .2f);
        return moved.Position.X < grown.End.X && moved.End.X > grown.Position.X
            && moved.Position.Y < grown.End.Y && moved.End.Y > grown.Position.Y
            && moved.Position.Z < grown.End.Z && moved.End.Z > grown.Position.Z;
    }

    private static float CorridorClearWidth(Node3D core, Node3D parcel, (Vector2 Start, Vector2 End) lane)
    {
        var length = lane.Start.DistanceTo(lane.End);
        var step = (lane.End - lane.Start) / Mathf.Max(.01f, length);
        var narrowest = -1f;
        for (var t = 0f; t <= length; t += .2f)
        {
            var p = lane.Start + step * Mathf.Min(t, length);
            var nearest = float.MaxValue;
            foreach (var mesh in FindDescendants<MeshInstance3D>(parcel))
            {
                if (!mesh.IsVisibleInTree() || mesh.Mesh is null) continue;
                var box = mesh.GlobalTransform * mesh.GetAabb();
                if (box.Size.Y < .06f || box.Size.Length() > 60f) continue;
                var centre = new Vector2(box.GetCenter().X, box.GetCenter().Z);
                var half = new Vector2(box.Size.X * .5f, box.Size.Z * .5f);
                var d = new Vector2(Mathf.Max(0f, Mathf.Abs(centre.X - p.X) - half.X),
                    Mathf.Max(0f, Mathf.Abs(centre.Y - p.Y) - half.Y));
                nearest = Mathf.Min(nearest, d.Length());
            }
            if (nearest != float.MaxValue) narrowest = narrowest < 0f ? nearest : Mathf.Min(narrowest, nearest);
        }
        return narrowest < 0f ? 0f : narrowest * 2f;
    }

    private static Aabb BoundsOf(Node3D node)
    {
        var result = new Aabb();
        var any = false;
        foreach (var mesh in FindDescendants<MeshInstance3D>(node))
        {
            if (!mesh.IsVisibleInTree() || mesh.Mesh is null) continue;
            var box = mesh.GlobalTransform * mesh.GetAabb();
            if (!any) { result = box; any = true; continue; }
            result = result.Merge(box);
        }
        return any ? result : new Aabb(node.GlobalPosition, Vector3.Zero);
    }
}
