using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using Urman.Core.Persistence;
using Urman.Experiments.AgentBAct1;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    internal static bool NeedsLegacyBabaiHouseWorld(SaveGameV3 save)
    {
        Transform3D roomTransform = default;
        Transform3D roomInverse = default;
        var hasRoomTransform = false;
        if (save.CurrentZone.Value == "house_old_pc")
        {
            if (!TryGetPreflightBabaiHouseRoomTransform(out roomTransform)) return true;
            roomInverse = roomTransform.AffineInverse();
            hasRoomTransform = true;
            var position = save.PlayerTransform.Position;
            var worldFeet = new Vector3((float)position.X, (float)position.Y, (float)position.Z);
            if (IsLegacyBabaiHouseLocal(roomInverse * worldFeet)) return true;
        }

        if (!save.Runtime.State.TryGetProperty("world.props", out var props)
            || props.ValueKind != JsonValueKind.Object) return false;
        foreach (var property in props.EnumerateObject())
        {
            var record = property.Value;
            // Match the adapter's candidate filter exactly. world.props also
            // contains non-carryable checkpoints (for example Alsu's pose); they
            // have no zone/state and are never consumed by AdaptLegacyBabaiHouseSave.
            if (record.ValueKind != JsonValueKind.Object
                || !record.TryGetProperty("zone", out var zone) || zone.ValueKind != JsonValueKind.String
                || zone.GetString() != "house_old_pc"
                || !record.TryGetProperty("state", out var state) || state.ValueKind != JsonValueKind.String)
                continue;
            var itemState = state.GetString();
            if (itemState is not ("placed" or "combined")) continue;
            if (!record.TryGetProperty("x", out var x) || x.ValueKind != JsonValueKind.Number || !x.TryGetSingle(out var px)
                || !record.TryGetProperty("y", out var y) || y.ValueKind != JsonValueKind.Number || !y.TryGetSingle(out var py)
                || !record.TryGetProperty("z", out var z) || z.ValueKind != JsonValueKind.Number || !z.TryGetSingle(out var pz))
                continue;

            if (!hasRoomTransform)
            {
                if (!TryGetPreflightBabaiHouseRoomTransform(out roomTransform)) return true;
                roomInverse = roomTransform.AffineInverse();
                hasRoomTransform = true;
            }
            var local = roomInverse * new Vector3(px, py, pz);
            if (IsLegacyBabaiHouseLocal(local)) return true;
            if (itemState == "placed" && TryMoveCompactBabaiSupport(local, out _, out _)) return true;
        }
        return false;
    }

    private static bool TryGetPreflightBabaiHouseRoomTransform(out Transform3D roomTransform)
    {
        roomTransform = default;
        if (!Act1WorldLayout.TryGetPlacement("house_old_pc", out var placement)) return false;
        var connectorFound = false;
        var connector = default(Act1WorldLayout.ConnectorPlacement);
        foreach (var candidate in Act1WorldLayout.Connectors)
        {
            if (!string.Equals(candidate.ConnectorId, "arrival-to-house-yard", StringComparison.Ordinal)) continue;
            connector = candidate;
            connectorFound = true;
            break;
        }
        if (!connectorFound) return false;

        var approach = HorizontalDirection(connector.End - placement.Origin);
        var yaw = DirectionYaw(approach);
        var facade = new Transform3D(
            new Basis(Vector3.Up, Mathf.DegToRad(yaw)),
            placement.Origin + new Vector3(0f, 0f, -3.4f));
        // Mirrors BuildAct1AuthoredExteriorKit's facade placement, the room's
        // TransformFromFacade offset, and the later rigid Babai relocation.
        roomTransform = BabaiRelocation.Transform
            * facade
            * new Transform3D(Basis.Identity, StyleBenchmarkInteriorFactory.RoomOffset);
        return roomTransform.Origin.IsFinite() && roomTransform.Basis.X.IsFinite()
            && roomTransform.Basis.Y.IsFinite() && roomTransform.Basis.Z.IsFinite();
    }

    private static bool IsLegacyBabaiHouseLocal(Vector3 position) => position.IsFinite()
        && Math.Abs(position.X) < 5.6f && Math.Abs(position.Z) < 4.2f
        && position.Y > -31.5f && position.Y < -22.5f;

    // Content placement compatibility only: adapt the in-memory load candidate,
    // never the stored slot, history, custody, or story facts.
    internal SaveGameV3 AdaptLegacyBabaiHouseSave(SaveGameV3 save)
    {
        if (!_zoneInstances.TryGetValue("house_old_pc", out var room)
            || !room.HasNode("NewBabaiHouseInterior")) return save;

        static (Vector3 Safe, Vector3 Origin, float Yaw) Destination(Vector3 p)
        {
            if (p.Y >= -27.3f) return (BabaiHousePlan.LoftArrival, BabaiHousePlan.Attic, 0);
            if (p.X < -1.5f) return (BabaiHousePlan.KitchenArrival, BabaiHousePlan.Kitchen, BabaiHousePlan.KitchenYaw);
            if (p.Z < .5f) return (new(-2.7f, 2.85f, -3.9f), BabaiHousePlan.Bedroom, 0);
            if (p.X > 3.4f) return (BabaiHousePlan.WashroomArrival, BabaiHousePlan.Washroom, 0);
            return (new(1, 2.85f, 1), BabaiHousePlan.Hall, 0);
        }

        var original = save.PlayerTransform;
        var feet = room.ToLocal(new((float)original.Position.X, (float)original.Position.Y, (float)original.Position.Z));
        var movedPlayer = save.CurrentZone.Value == "house_old_pc" && IsLegacyBabaiHouseLocal(feet);
        if (movedPlayer)
        {
            var target = room.ToGlobal(Destination(feet).Safe);
            save = save with { PlayerTransform = new(new(target.X, target.Y, target.Z), original.RotationDegrees) };
        }

        JsonObject? state = null;
        var movedItems = 0;
        if (save.Runtime.State.TryGetProperty("world.props", out var props) && props.ValueKind == JsonValueKind.Object)
        foreach (var property in props.EnumerateObject())
        {
            var record = property.Value;
            if (record.ValueKind != JsonValueKind.Object
                || !record.TryGetProperty("zone", out var zone) || zone.ValueKind != JsonValueKind.String || zone.GetString() != "house_old_pc"
                || !record.TryGetProperty("state", out var status) || status.ValueKind != JsonValueKind.String || status.GetString() is not ("placed" or "combined")
                || !record.TryGetProperty("x", out var x) || x.ValueKind != JsonValueKind.Number || !x.TryGetSingle(out var px)
                || !record.TryGetProperty("y", out var y) || y.ValueKind != JsonValueKind.Number || !y.TryGetSingle(out var py)
                || !record.TryGetProperty("z", out var z) || z.ValueKind != JsonValueKind.Number || !z.TryGetSingle(out var pz)) continue;
            var oldLocal = room.ToLocal(new(px, py, pz));
            if (!IsLegacyBabaiHouseLocal(oldLocal))
            {
                if (status.GetString() != "placed" || !TryMoveCompactBabaiSupport(oldLocal, out var compact, out var rotation)) continue;
                var compactWorld = room.ToGlobal(compact);
                state ??= JsonNode.Parse(save.Runtime.State.GetRawText())!.AsObject();
                var compactRecord = state["world.props"]![property.Name]!.AsObject();
                compactRecord["x"] = compactWorld.X; compactRecord["y"] = compactWorld.Y; compactRecord["z"] = compactWorld.Z;
                if (rotation != 0 && record.TryGetProperty("yaw", out var previousYaw)
                    && previousYaw.ValueKind == JsonValueKind.Number && previousYaw.TryGetSingle(out var previousDegrees))
                    compactRecord["yaw"] = previousDegrees + rotation;
                movedItems++;
                continue;
            }
            var destination = Destination(oldLocal);
            // Keep a dropped object's offset from its original furniture/support
            // when that room is rigidly moved, including the kitchen's yaw.
            var local = oldLocal - StyleBenchmarkInteriorFactory.WingOrigin;
            var mapped = new Basis(Vector3.Up, Mathf.DegToRad(destination.Yaw)) * local + destination.Origin;
            var yawChange = destination.Yaw;
            // These two supports moved within their new rooms as well. A placed
            // item's origin is its bottom, saved .006 m above the support by
            // CarryCoordinator. Match only the old top interior (not its edge,
            // nearby floor, stacked items, held items, or combined assemblies).
            if (status.GetString() == "placed")
            {
                if (local.X > -2.00f && local.X < -1.58f
                    && local.Z > -2.83f && local.Z < -1.57f
                    && Math.Abs(local.Y-1.906f) < .004f)
                    mapped += Vector3.Right * 1.20f;
                else if (local.X > -1.37f && local.X < -.91f
                    && local.Z > -3.03f && local.Z < -1.97f
                    && Math.Abs(local.Y-.906f) < .004f)
                    mapped += Vector3.Forward * .30f;
            }
            // The retired stair's contact is a smooth ramp, NOT its fourteen
            // decorative treads. Its top plane is exactly progress * 2.8:
            // the .1 m box centre is lowered .05 m along its upper normal.
            // Map that support to the corresponding second-flight tread and
            // preserve the item's clearance above it (and its physical size).
            var stairProgress = Mathf.Clamp((3.3f-local.X)/4.7f, 0, 1);
            if (local.X >= -1.4f && local.X <= 3.3f && local.Z >= 2.45f && local.Z <= 3.45f
                && local.Y >= stairProgress*2.8f-.03f && local.Y <= 2.8f)
            {
                var progress = stairProgress;
                var top = Math.Max(1, Math.Ceiling(progress*BabaiHousePlan.StairCount))
                    * (BabaiHousePlan.Storey/BabaiHousePlan.StairCount);
                mapped = new(BabaiHousePlan.StairX-(local.Z-2.95f),
                    BabaiHousePlan.Storey+(float)top+(local.Y-progress*2.8f),
                    BabaiHousePlan.StairStart-progress*BabaiHousePlan.StairRun);
                yawChange = -90;
            }
            // Underground saves first reach the wide house layout, then follow
            // the same measured support changes as an already upstairs save.
            if (status.GetString() == "placed" && TryMoveCompactBabaiSupport(mapped, out var compactMapped, out var supportYaw))
            {
                mapped = compactMapped;
                yawChange += supportYaw;
            }
            var target = room.ToGlobal(mapped);
            state ??= JsonNode.Parse(save.Runtime.State.GetRawText())!.AsObject();
            var changed = state["world.props"]![property.Name]!.AsObject();
            changed["x"] = target.X; changed["y"] = target.Y; changed["z"] = target.Z;
            if (record.TryGetProperty("yaw", out var yaw) && yaw.ValueKind == JsonValueKind.Number && yaw.TryGetSingle(out var degrees))
                changed["yaw"] = degrees + yawChange;
            movedItems++;
        }
        // Held records deliberately retain their custody and flags. The existing
        // carry projection computes their actual pose from the restored player.
        if (state is not null)
            save = save with { Runtime = save.Runtime with { State = JsonSerializer.SerializeToElement(state) } };
        if (movedPlayer || movedItems > 0)
            GD.Print($"act1-house-load-adapter: legacy-wing player={(movedPlayer ? 1 : 0)} placed-items={movedItems}");
        return save;
    }

    // The former 18-tread flights started against the front window, with
    // one raised lateral step across the doorway. A capsule can rest on a
    // riser edge even when its centre is still over the preceding tread.
    private static bool WasOnFormerBabaiStair(Vector3 p, float radius, out float floor)
    {
        const float rise = BabaiHousePlan.Storey / 18;
        floor = p.Y > BabaiHousePlan.Storey + rise*.5f ? BabaiHousePlan.Storey : 0;
        if (p.X < 4.10f-radius || p.X > 6.425f+radius || p.Z < -1.90f-radius || p.Z > 3.5f+radius)
            return false;
        var support = float.NegativeInfinity;
        void Consider(float west, float east, float back, float front, float top)
        {
            if (radius == 0)
            {
                if (p.X > west+.02f && p.X < east-.02f && p.Z > back+.02f && p.Z < front-.02f)
                    support = top;
                return;
            }
            var dx = p.X-Mathf.Clamp(p.X,west,east);
            var dz = p.Z-Mathf.Clamp(p.Z,back,front);
            var square = radius*radius-dx*dx-dz*dz;
            if (square >= 0) support = Mathf.Max(support,top-radius+Mathf.Sqrt(square));
        }
        Consider(4.10f,5.275f,2.70f,3.50f,rise);
        for (var i=0; i<18; i++)
        {
            var front = 3.14f-i*.28f;
            Consider(5.275f,6.425f,front-.28f,front,(i+1)*rise);
        }
        return Math.Abs(p.Y-floor-support) < (radius == 0 ? .004f : .020f);
    }

    private static bool TryMoveCompactBabaiSupport(Vector3 old, out Vector3 destination, out float yaw)
    {
        destination = old;
        yaw = 0;
        if (!old.IsFinite()) return false;
        // A placed origin is the object's bottom, .006 m above its support.
        // Only the vanished part of each old top qualifies: the intersection
        // of old/new tops stays untouched, making repeated loads idempotent.
        // Loose floor objects, held/combined records, stacks and edges do not
        // establish which furnishing supported an item and are not guessed.
        static bool OnTop(Vector3 p, float x0, float x1, float z0, float z1, float top)
            => p.X > x0+.02f && p.X < x1-.02f && p.Z > z0+.02f && p.Z < z1-.02f
                && Math.Abs(p.Y-top-.006f) < .004f;
        if (WasOnFormerBabaiStair(old-Vector3.Up*.006f,0,out var floor))
        {
            var step = Mathf.Clamp(Mathf.CeilToInt((BabaiHousePlan.StairStart-old.Z)/BabaiHousePlan.StairTread),
                0,BabaiHousePlan.StairCount);
            var top = floor+step*BabaiHousePlan.StairRise;
            if (Math.Abs(old.Y-top-.006f) < .004f) return false;
            var z = step == 0 ? Mathf.Max(old.Z,BabaiHousePlan.StairStart+.15f)
                : BabaiHousePlan.StairStart-(step-.5f)*BabaiHousePlan.StairTread;
            destination = new(old.X,top+.006f,z);
            return true;
        }
        // Only the case moved upwards. Leave the narrow bezel and anything
        // sitting on the floor in front of it alone.
        if (OnTop(old,-2.15f,-1.65f,.58f,.90f,BabaiHousePlan.Loft+.44f))
        {
            destination.Y += .54f;
            return true;
        }
        // A loose object supported by the old bookcase follows its shelf.
        if (old.X is > 3.04f and < 3.32f && old.Z is > 1.80f and < 3f)
        {
            foreach (float shelf in new[] { .15f,.72f,1.29f,1.86f })
            {
                if (!OnTop(old,3.04f,3.32f,1.80f,3f,BabaiHousePlan.Storey+shelf+.0175f)) continue;
                destination = old + StyleBenchmarkInteriorFactory.ReadingBookcase - new Vector3(3.18f,0,2.4f);
                return true;
            }
        }
        if (OnTop(old,-.65f,-.03f,-5.35f,-4.05f,BabaiHousePlan.Storey+2.10f))
        {
            // The wardrobe moved to the north corner and became shallower.
            // Keep the relative offset along its top. The family table stayed.
            destination = old with { Z = BabaiHousePlan.Bedroom.Z-3.06f+(old.Z+4.70f)*(1.06f/1.30f) };
            return true;
        }
        // The small cupboard moved from the entrance wall to the larder.
        // Match the top of its tapered collision body, not the overhanging
        // decorative cap. Rotate the offset and orientation together.
        if (OnTop(old, -3.90f, -3.36f, 1.68f, 2.62f, 2.32f))
        {
            yaw = BabaiHousePlan.PantryCupboardYaw;
            destination = BabaiHousePlan.PantryCupboard + new Basis(Vector3.Up, Mathf.DegToRad(yaw))
                * (old - new Vector3(-3.63f, 1.86f, 2.15f));
            return true;
        }
        var shift = 0f;
        if (OnTop(old,-6.09f,-5.51f,-6.60f,-3.90f,.84f)) shift=.82f; // Physical cabinet top; worktop has no contact.
        else if (OnTop(old,-3.63f,-2.17f,-5.60f,-4.30f,.765f))
        {
            // Both the earlier westward layout and the table before the
            // aisle adjustment can appear in saves. Map each lost strip once.
            if (old.X < -3.03f) destination.X += .60f;
            if (old.Z > BabaiHousePlan.KitchenTableZ + .65f)
                destination.Z += BabaiHousePlan.KitchenTableZ - (-4.95f);
            return destination != old;
        }
        else if (OnTop(old,-6.39f,-5.89f,-7.15f,-6.05f,3.70f)) shift=1.20f; // Bedroom dresser.
        else if (OnTop(old,-2.75f,-2.33f,-7.11f,-6.69f,3.38f)) shift=.60f; // Bedside table.
        else if (OnTop(old,-4.15f,-3.55f,-5.03f,-4.53f,3.30f)) shift=.60f; // Chest's retired strip.
        else if (OnTop(old,-4.55f,-3.95f,-7.25f,-5.15f,3.14f)) shift=.60f; // Bed frame's retired strip.
        else if (OnTop(old,-5.20f,-4.60f,-1.10f,-.30f,3.56f)) shift=.60f; // Reading table's retired strip.
        if (shift == 0) return false;
        destination += Vector3.Right * shift;
        return true;
    }

    private static bool IsUnsupportedWestWallExteriorPose(Vector3 houseLocal, FirstPersonController player)
    {
        // West-wall windows are clustered near z=-5.5..-5.75 and z=.5; the
        // front door and landing are on the opposite wall at z=3.6. This
        // floor-level strip stays outside the west footing, windows, and front
        // corner, and ends before the west firewood shelter. The east kitchen
        // wing is elsewhere in the room plan.
        const float westWindowFrontCenterZ = .5f;
        const float westWindowWidth = 1.06f;
        const float wallClearance = .50f;
        const float wallStripDepth = 3.0f;
        const float cornerClearance = .15f;
        const float groundBandMin = -1.0f;
        const float groundBandMax = 1.25f;
        var westWall = BabaiHousePlan.WallWest;
        var outsideWindows = houseLocal.Z > westWindowFrontCenterZ + westWindowWidth * .5f
                + player.BodyRadius + cornerClearance
            && houseLocal.Z < BabaiHousePlan.WallFront - player.BodyRadius - cornerClearance;
        var outsideWallAndFooting = houseLocal.X < westWall - player.BodyRadius - wallClearance
            && houseLocal.X > westWall - wallStripDepth;
        return outsideWallAndFooting && outsideWindows
            && houseLocal.Y >= groundBandMin && houseLocal.Y <= groundBandMax;
    }

    internal bool TryResolveCompactBabaiHouseFeet(FirstPersonController player, out Vector3 destination)
    {
        destination = player.GlobalPosition;
        if (ActiveZoneId != "house_old_pc" || player.VehicleControlled
            || !_zoneInstances.TryGetValue("house_old_pc", out var room)
            || room.GetNodeOrNull<Node3D>("NewBabaiHouseInterior") is not { } interior) return false;
        var p = room.ToLocal(destination);
        if (!p.IsFinite()) return false;
        var inCompactHouseBounds = p.X >= -6.55f && p.X <= 6.5f
            && p.Z >= -7.5f && p.Z <= 3.5f && p.Y >= -.10f && p.Y <= 7.1f;
        var unsupportedWestWallExterior = IsUnsupportedWestWallExteriorPose(p, player);
        if (!inCompactHouseBounds && !unsupportedWestWallExterior) return false;
        var space = player.GetWorld3D().DirectSpaceState;
        var exclude = new global::Godot.Collections.Array<Rid> { player.GetRid() };
        using var excludeOwner = (global::Godot.Collections.Array)exclude;
        bool HouseFloorSupports(Vector3 feet)
        {
            using var ray = PhysicsRayQueryParameters3D.Create(feet+Vector3.Up*.10f,
                feet-Vector3.Up*.20f,player.CollisionMask,exclude);
            using var hit = space.IntersectRay(ray);
            return hit.Count != 0 && hit["normal"].AsVector3().Dot(Vector3.Up) > .95f
                && hit["collider"].AsGodotObject() is StaticBody3D floor && interior.IsAncestorOf(floor)
                && (floor.Name.ToString().StartsWith("Floor", StringComparison.Ordinal) || floor.Name == "GroundFloor")
                && Math.Abs(hit["position"].AsVector3().Y-feet.Y) < .12f;
        }
        var removedFloor = p.X < BabaiHousePlan.West && !HouseFloorSupports(destination);
        if (unsupportedWestWallExterior && !removedFloor) return false;
        var fits = player.CanCrouchAt(destination);
        if (fits && WasOnFormerBabaiStair(p,player.BodyRadius,out _))
        {
            // Only settle a lost support. Sweep the actual capsule so a new
            // tread under its rounded foot wins over a centre-line floor ray.
            using var contact = new KinematicCollision3D();
            if (player.TestMove(player.GlobalTransform,Vector3.Down*.85f,contact,.001f,false,4)
                && contact.GetCollisionCount() > 0 && contact.GetTravel().Y < -.025f
                && contact.GetNormal().Y >= .7f && contact.GetCollider() is StaticBody3D support
                && interior.IsAncestorOf(support))
            {
                var name = support.Name.ToString();
                var settled = destination+contact.GetTravel()+Vector3.Up*.003f;
                if ((name == "GroundFloor" || name.StartsWith("Floor",StringComparison.Ordinal)
                    || name.StartsWith("StairsFrom",StringComparison.Ordinal)) && player.CanCrouchAt(settled))
                {
                    destination = settled;
                    return true;
                }
            }
        }
        var changedObstacle = false;
        Vector3? preferred = null;
        var familySeatCandidates = new List<Vector3>(10);
        if (!fits
            && player.GetNodeOrNull<CollisionShape3D>("CollisionShape3D") is { Shape: { } shape } capsule)
        {
            using var query = new PhysicsShapeQueryParameters3D { Shape=shape,Transform=capsule.GlobalTransform,
                CollisionMask=player.CollisionMask,Exclude=exclude,Margin=.002f };
            var hits = space.IntersectShape(query,32);
            using var hitsOwner = (global::Godot.Collections.Array)hits;
            foreach (var hit in hits)
            {
                if (hit["collider"].AsGodotObject() is not Node body) continue;
                var name=body.Name.ToString();
                var owner=body.GetParent()?.Name.ToString();
                // Only recover a player who actually overlaps a changed solid.
                // A clear pose or an unrelated blocker must keep its normal
                // validation, including a crouched save by the low eaves.
                if (interior.IsAncestorOf(body) && (name.StartsWith("StairsFrom",StringComparison.Ordinal)
                    || name.StartsWith("ShaftGuard",StringComparison.Ordinal)
                    || body is StaticBody3D slab && slab.Position.Y+BabaiHousePlan.Slab*.5f > p.Y+.02f
                        && p.Z >= BabaiHousePlan.StairEnd-player.BodyRadius && p.Z <= 3.20f+player.BodyRadius
                        && (name.StartsWith("FloorSouth",StringComparison.Ordinal) && p.Z >= BabaiHousePlan.ShaftSouth-player.BodyRadius
                            || name.StartsWith("FloorWest",StringComparison.Ordinal) && p.X >= 5.15f-player.BodyRadius)))
                {
                    changedObstacle = true;
                    var level = Mathf.Clamp(Mathf.Round(p.Y/BabaiHousePlan.Storey),0,2)*BabaiHousePlan.Storey;
                    preferred = new Vector3(BabaiHousePlan.StairX,level+.05f,
                        p.Z > 0 ? BabaiHousePlan.StairStart+.65f : BabaiHousePlan.StairEnd-.70f);
                }
                if (room.IsAncestorOf(body) && name == "GulsinaPhysicalContact")
                {
                    changedObstacle = true;
                    preferred = StyleBenchmarkInteriorFactory.GulsinaAnchor + new Vector3(.74f, .05f, .24f);
                }
                if (body is StaticBody3D contact && room.IsAncestorOf(body) && name == "LivingRoomChairContact"
                    && body.HasMeta("familyPhotoSeat") && body.GetMeta("familyPhotoSeat").AsBool())
                {
                    // The epilogue moves two real chair contacts into the family
                    // photo. Only a saved capsule that actually overlaps one of
                    // those explicitly marked solids may be moved around it.
                    changedObstacle = true;
                    var seat = room.ToLocal(contact.GlobalPosition);
                    var away = new Vector3(p.X - seat.X, 0f, p.Z - seat.Z);
                    if (away.LengthSquared() < .04f)
                        away = new Vector3(seat.X < 0f ? -1f : 1f, 0f, 0f);
                    away = away.Normalized();
                    var clearance = player.BodyRadius + .80f;
                    familySeatCandidates.Add(new Vector3(seat.X + away.X * clearance, p.Y,
                        seat.Z + away.Z * clearance));
                    familySeatCandidates.Add(new Vector3(seat.X - clearance, p.Y, seat.Z));
                    familySeatCandidates.Add(new Vector3(seat.X + clearance, p.Y, seat.Z));
                    familySeatCandidates.Add(new Vector3(seat.X, p.Y, seat.Z - clearance));
                    familySeatCandidates.Add(new Vector3(seat.X, p.Y, seat.Z + clearance));
                }
                if (room.IsAncestorOf(body) && (name is "BedroomWardrobe" or "BedroomArchive" or "WritingDeskContact"))
                {
                    changedObstacle = true;
                    preferred = StyleBenchmarkInteriorFactory.PcApproach;
                }
                if (room.IsAncestorOf(body) && (name == "UpperWorkroom" || owner == "ReadingBookcase"))
                {
                    changedObstacle = true;
                    preferred = name == "UpperWorkroom"
                        ? new Vector3(1f, BabaiHousePlan.Storey + .05f, -2.45f)
                        : new Vector3(-2.50f, BabaiHousePlan.Storey + .05f, 1.10f);
                }
                if (room.IsAncestorOf(body) && (name is "AtticEavesRack" or "AtticLinenChest"
                    or "AtticTvStand" or "AtticOldTv"))
                    changedObstacle = true;
                if (room.IsAncestorOf(body) && (owner == "ToiletWest" || name == "ToiletPedestal"
                    || owner == "ZalBack" && p.X is > .55f and < 1.85f || name == "InternalRegisterToRinat"))
                {
                    changedObstacle = true;
                    preferred = name switch
                    {
                        "InternalRegisterToRinat" => new Vector3(BabaiHousePlan.KitchenDoor, .05f, -1.40f),
                        "ToiletPedestal" => BabaiHousePlan.WashroomArrival,
                        _ => new Vector3(BabaiHousePlan.KitchenDoor, .05f, BabaiHousePlan.WashroomDoorZ)
                    };
                }
                if (room.IsAncestorOf(body) && (owner is "SeniHeader" or "SeniReturn"
                    || owner == "ZalBack" && p.X < BabaiHousePlan.ZalWest
                    || (owner is "ToiletEast" or "BedroomEast") && p.Z < -7.0f
                    || name is "SeniContacts" or "PantryContact" or "PlasteredChimney" or "LinenCupboard" or "LinenCounter"
                    || name == "HouseInteriorFurnitureCollision" && p.X < -4f && p.Z < -2.35f
                    || p.Y > 5.3f && p.Z > 2f && name.StartsWith("Shaft", StringComparison.Ordinal)))
                    changedObstacle=true;
                if (name == "BabaiContinuousShellContacts" && p.X < BabaiHousePlan.West+player.BodyRadius+.05f
                    || room.IsAncestorOf(body) && (name is "KitchenCabinets" or "KitchenTableTop"
                        or "BedroomDresser" or "BedFrame" or "BedroomChest" or "BedsideTable"
                        or "TelevisionStandContact" or "TelevisionCaseContact"
                        || name.StartsWith("KitchenStoolContact",StringComparison.Ordinal)
                        || name == "FurnitureContacts" && body.GetParent()?.Name.ToString() == "UpperFamilyRoomFurniture"
                            && p.X < -2.7f && p.Z > -2.1f && p.Z < .8f)) changedObstacle=true;
            }
        }
        if (!removedFloor && !changedObstacle) return false;
        familySeatCandidates.Sort((left, right) => left.DistanceSquaredTo(p).CompareTo(right.DistanceSquaredTo(p)));
        foreach (var local in familySeatCandidates)
        {
            var candidate = room.ToGlobal(local);
            if (!player.CanStandAt(candidate) || !HouseFloorSupports(candidate)) continue;
            destination = candidate;
            return true;
        }
        if (preferred is { } nearby)
        {
            var candidate = room.ToGlobal(nearby);
            if (player.CanStandAt(candidate) && HouseFloorSupports(candidate))
            {
                destination = candidate;
                return true;
            }
        }
        var candidates = p.Y < 2.5f
            ? new[] { StyleBenchmarkInteriorFactory.Entry, StyleBenchmarkInteriorFactory.WingKitchenSpawn, new Vector3(2.4f,.05f,1.5f) }
            : p.Y < 5.3f
                ? new[] { new Vector3(-2.7f,2.85f,-3.9f), new Vector3(1,2.85f,1), new Vector3(-2.3f,2.85f,1.4f) }
                : new[] { StyleBenchmarkInteriorFactory.WingAtticSpawn, new Vector3(0,5.65f,0), new Vector3(-2,5.65f,-3) };
        foreach (var local in candidates)
        {
            var candidate=room.ToGlobal(local);
            if (!player.CanStandAt(candidate) || !HouseFloorSupports(candidate)) continue;
            destination=candidate;
            return true;
        }
        if (removedFloor)
            throw new System.IO.InvalidDataException("The loaded house pose lost its old floor and no supported replacement is clear.");
        return false;
    }
}
