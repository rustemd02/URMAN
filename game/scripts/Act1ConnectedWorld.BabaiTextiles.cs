using System.Collections.Generic;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private readonly List<BabaiCloth> _babaiCloths = new();
    private Node3D? _babaiClothRoom;
    private Vector3? _lastClothFeet;
    private float _clothElapsed, _clothTime, _clothIdle;
    private bool _clothAwake;

    private void BuildBabaiTextiles(Node3D room, Node3D shell)
    {
        _babaiClothRoom = room;
        _babaiCloths.Clear();
        _babaiCurtainSources.Clear();
        _lastClothFeet = null;
        var houseFromWorld = room.GlobalTransform.AffineInverse();
        var climate = VillageSeason.Exterior(false);
        var wind = new Vector3(climate.WindDirection.X, 0, climate.WindDirection.Y)
            * Mathf.Clamp(climate.WindSpeed / AtmosphereProfiles.AuthoredWindSpeed, 0, 1.35f);
        var cuts = new Dictionary<(string Panel, Aabb Bounds), ArrayMesh>();
        var windows = new Dictionary<string, FacilityDoor>();
        foreach (var door in _facilityDoors)
            if (door.IsWindow && shell.IsAncestorOf(door.Hinge))
                windows[door.Key] = door;

        // Only feed hems that actually face a window in the same room.
        // Each draft is sampled once per piece, never once per vertex.
        FacilityDoor? Vent(string name) => windows.GetValueOrDefault("babai-window-" + name);
        const string rack = "NewBabaiHouseInterior/Seni/PegRail/";
        Add(room, rack + "WorkApron", .043f);
        Add(room, rack + "FoldedScarfBack", .026f);
        Add(room, rack + "FoldedScarfFront", .040f);
        Add(room, "ThresholdHook/HouseThresholdMutedCoat", .028f, Hem.Coat);
        Add(room, "Kitchen/KitchenCoat/Visible", .028f, Hem.Coat, sash: Vent("Rear2"), draft: .22f);
        Add(room, "Attic/AtticJacket/Visible", .028f, Hem.Coat);
        Add(room, "WashHook/HouseWashTowel", .043f);
        Add(room, "Kitchen/KitchenTowel", .033f, sash: Vent("WestRear0"), draft: .48f);
        Add(room, "Kitchen/KitchenShawl", -.042f, sash: Vent("Rear2"), draft: .34f);
        Add(room, "Toilet/ToiletTowel", .038f);
        Add(room, "WashBench/Drying/DryingTowel", .046f, sash: Vent("EastRear0"), draft: .36f);
        Add(room, "TeaTablecloth", .032f, Hem.Table, .24f);
        Add(room, "NewBabaiHouseInterior/UpperWorkroom/MendingCloth", .026f, Hem.Table, .16f,
            Vent("UpperRear3"), draft: .40f, draftEdge: 3);
        Add(room, "Kitchen/KitchenCottonTablecloth", .026f, Hem.Table, .18f,
            Vent("Rear1"), draft: .31f, draftEdge: 1);
        Add(room, "Bedroom/BedQuilt/Visible", .025f, Hem.DoubleBed,
            sash: Vent("WestRear1"), draft: .16f);
        Add(room, "Attic/AtticQuilt/Visible", .020f, Hem.SingleBed);

        foreach (var door in windows.Values)
        {
            if (door.Hinge.GetParent() is not Node3D frame || !frame.HasNode("CurtainPole")) continue;
            // Both the inward and the outward opening leaves admit air into local -Z.
            Add(frame, "LeftPanel", -.096f, sash: door);
            Add(frame, "RightPanel", -.096f, sash: door);
            Add(frame, "GatheredLinen", -.011f, sash: door);
        }

        void Add(Node3D parent, string path, float reach, Hem hem = Hem.Hanging,
            float drop = 0, FacilityDoor? sash = null, float draft = 1f, int draftEdge = 0)
        {
            if (parent.GetNodeOrNull<MeshInstance3D>(path) is not { Mesh: ArrayMesh source } part
                || source.GetSurfaceCount() != 1 || source.GetBlendShapeCount() != 0) return;
            var local = houseFromWorld * part.GlobalTransform;
            var bounds = source.GetAabb();
            // DrapedFabric bakes the pole's position into the vertices. Neither
            // the node origin nor the centre of its parent is a useful wind sample.
            var centre = local * bounds.GetCenter();
            var edges = hem switch { Hem.Table => 4, Hem.DoubleBed => 3, Hem.SingleBed => 2, _ => 1 };
            // Coats and identically cut window panels share targets. Their
            // weights, dimensions and colours remain local to each instance.
            var cut = hem == Hem.Coat ? "Coat" : parent != room ? path : null;
            if (cut is not null && cuts.TryGetValue((cut, bounds), out var shared))
                part.Mesh = shared;
            else
            {
                var baked = BakeBabaiCloth(source, bounds, hem, reach, drop, edges);
                if (baked is null) return;
                if (cut is not null) cuts.Add((cut, bounds), baked);
                part.Mesh = baked;
            }
            if (part.MaterialOverride is ShaderMaterial fabric)
                part.MaterialOverride = PainterlyMaterialLibrary.ForMovingCloth(fabric);
            // The emitter itself stops under a roof. Sample the season's
            // prevailing wind against the fixed reveal, never the rotating sash.
            if (sash is not null)
            {
                var inward = -sash.Hinge.GetParent<Node3D>().GlobalBasis.Z.Normalized();
                draft *= .55f + .45f * Mathf.Max(0, wind.Dot(inward));
            }
            _babaiCloths.Add(new BabaiCloth(part, local.AffineInverse(), centre, bounds,
                edges, Mathf.Sign(reach), sash, draft, draftEdge, _babaiCloths.Count * 2.4f,
                hem switch { Hem.Coat => 8.5f, Hem.DoubleBed or Hem.SingleBed => 10f, Hem.Table => 14f,
                    _ => parent == room ? 11f : 8f }));
        }
    }

    private enum Hem { Hanging, Coat, Table, DoubleBed, SingleBed }

    // Bake the two directions of a hanging fold, or one independently moving
    // skirt per free edge. Each pose has a matching shading frame while
    // the original UVs, index buffer and shared materials stay intact.
    private static ArrayMesh? BakeBabaiCloth(ArrayMesh source, Aabb bounds, Hem hem, float reach, float drop, int edges)
    {
        using var arrays = source.SurfaceGetArrays(0);
        var surface = new ClothBlendSurface(arrays);
        var points = surface.Points;
        var uv = edges > 1 ? arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array() : System.Array.Empty<Vector2>();
        var extent = Vector2.Zero;
        if (edges > 1)
            foreach (var p in uv) extent = extent.Max(p.Abs());
        var mesh = new ArrayMesh { BlendShapeMode = Mesh.BlendShapeMode.Normalized,
            CustomAabb = bounds.Grow(Mathf.Abs(reach) * 1.25f) };
        var targets = new global::Godot.Collections.Array<global::Godot.Collections.Array>();
        using var targetsOwner = (global::Godot.Collections.Array)targets;
        for (var edge = 0; edge < System.Math.Max(2, edges); edge++)
        {
            var target = new Vector3[points.Length];
            for (var i = 0; i < points.Length; i++)
            {
                var p = points[i];
                if (edges == 1)
                {
                    float fall = Mathf.Clamp((bounds.End.Y - p.Y) / bounds.Size.Y, 0, 1);
                    float across = (p.X - bounds.GetCenter().X) / bounds.Size.X;
                    float bend = fall * fall * (.84f + .15f * Mathf.Sin(6f * across + 2.2f * fall));
                    float swing = edge == 0 ? -.38f : .38f;
                    target[i] = p + bend * new Vector3(Mathf.Abs(reach) * swing, Mathf.Abs(reach) * .067f, reach);
                    continue;
                }

                // DrapedCloth UVs measure the unbent fabric from its corner.
                // Bedspread uses signed u from -5/8 to 5/8 of the mattress
                // width. On the double bed V follows the hanging foot down
                // past the end of the mattress (the opposite end is tucked).
                float tail = hem == Hem.Table
                    ? drop - (edge switch { 0 => uv[i].X, 1 => extent.X - uv[i].X,
                        2 => extent.Y - uv[i].Y, _ => uv[i].Y })
                    : edge == 2 ? uv[i].Y + bounds.Position.Z
                    : (edge == 0 ? -uv[i].X : uv[i].X) - .8f * extent.X;
                float length = hem == Hem.Table ? drop : edge == 2 ? extent.Y + bounds.Position.Z : .2f * extent.X;
                float t = hem == Hem.Table && p.Y >= -.001f ? 0 : Mathf.Clamp(tail / length, 0, 1);
                var axis = edge switch { 0 => Vector3.Left, 1 => Vector3.Right, 2 => Vector3.Back, _ => Vector3.Forward };
                float ripple = .8f + .19f * Mathf.Sin(16f * (edge < 2 ? p.Z : p.X) + 2f * t);
                target[i] = p + (axis + Vector3.Up * .09f) * (reach * t * t * ripple);
            }
            mesh.AddBlendShape("FreeHem" + edge);
            using var shape = surface.Fold(target);
            targets.Add(shape);
        }
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, targets);
        if (mesh.GetSurfaceCount() != 1)
        {
            mesh.Dispose();
            return null;
        }
        mesh.SurfaceSetMaterial(0, source.SurfaceGetMaterial(0));
        return mesh;
    }

    private void TickBabaiTextiles(FirstPersonController? player, double delta)
    {
        if (_babaiClothRoom is not { } room) return;
        if (player is not { ReducedMotion: false, InIntro: false, VehicleControlled: false,
                SessionTransitionActive: false } || !BabaiWindowsActive || !IsBuilt
            || (player.ModalOpen && _restView is null) || !IsInstanceValid(room))
        {
            Sleep();
            return;
        }
        _clothElapsed += (float)delta;
        if (_clothElapsed < 1f / 30f) return;
        float elapsed = _clothElapsed;
        _clothElapsed = 0;
        var resting = IsRestingAtHome(player) ? _restView : null;
        var feet = room.ToLocal(player.GlobalPosition);
        // The seated camera moves to the cushion or the porch bench. It can
        // see an open window but must not kick up a wake during a camera cut.
        if (resting is not null) feet = room.ToLocal(resting.GlobalPosition) with { Y = feet.Y };
        // An open curtain is still visible from the path or the porch.
        // Keep the 3.5 m breeze fade outside too, without carrying the
        // player's wake through the wall to a towel hanging on the other side.
        const float reach = 3.5f;
        if ((player.ModalOpen && resting is null) || feet.X < BabaiHousePlan.West - reach || feet.X > BabaiHousePlan.East + reach
            || feet.Z < BabaiHousePlan.Back - reach || feet.Z > BabaiHousePlan.Front + reach)
        {
            Sleep();
            return;
        }

        bool indoors = feet.X >= BabaiHousePlan.West && feet.X <= BabaiHousePlan.East
            && feet.Z >= BabaiHousePlan.Back && feet.Z <= BabaiHousePlan.Front;
        bool walking = indoors && resting is null;
        var travel = walking ? feet - (_lastClothFeet ?? feet) : Vector3.Zero;
        _lastClothFeet = walking ? feet : null;
        travel.Y = 0;
        // A projected save, teleport or long frame must not create a gust.
        if (elapsed > .15f || travel.LengthSquared() > .36f) travel = Vector3.Zero;
        float speed = Mathf.Clamp((travel.Length() / elapsed - .08f) / 2.6f, 0, 1);
        if (!_clothAwake && speed == 0 && (_clothIdle += elapsed) < .14f) return;
        _clothIdle = 0;
        float step = Mathf.Min(.05f, elapsed);
        _clothTime += step;
        _clothAwake = false;
        foreach (var cloth in _babaiCloths)
            _clothAwake |= cloth.Step(feet, travel, speed, step, _clothTime);

        void Sleep()
        {
            if (_clothAwake)
                foreach (var cloth in _babaiCloths) cloth.Rest();
            _clothAwake = false;
            _lastClothFeet = null;
        }
    }

    private sealed class BabaiCloth(MeshInstance3D part, Transform3D toLocal, Vector3 centre,
        Aabb bounds, int edges, float facing, FacilityDoor? sash, float draft, int draftEdge,
        float phase, float frequency)
    {
        private readonly float _floor = Mathf.Floor(centre.Y / BabaiHousePlan.Storey) * BabaiHousePlan.Storey;
        private readonly ClothSpring[] _springs = new ClothSpring[edges];
        private bool _active;

        internal void Rest()
        {
            if (!_active) return;
            _active = false;
            System.Array.Clear(_springs);
            if (!IsInstanceValid(part)) return;
            for (int i = 0; i < System.Math.Max(2, edges); i++) part.SetBlendShapeValue(i, 0);
        }

        internal bool Step(Vector3 feet, Vector3 travel, float speed, float dt, float time)
        {
            if (!_active && speed == 0 && sash is null) return false;
            float range = sash is not null ? 4.2f : edges == 1 ? 1.5f : 3f;
            if (!_active && (Mathf.Abs(feet.X-centre.X) > range || Mathf.Abs(feet.Z-centre.Z) > range))
                return false;
            if (Mathf.Abs(feet.Y - _floor) > .72f || !IsInstanceValid(part) || !part.IsVisibleInTree())
            {
                Rest();
                return false;
            }
            var p = toLocal * (feet with { Y = centre.Y });
            float x = Mathf.Clamp(p.X, bounds.Position.X, bounds.End.X);
            float z = Mathf.Clamp(p.Z, bounds.Position.Z, bounds.End.Z);
            _active = false;
            for (int i = 0; i < edges; i++)
            {
                float dx = p.X - (edges > 1 && i < 2 ? i == 0 ? bounds.Position.X : bounds.End.X : x);
                float dz = p.Z - (i >= 2 ? i == 2 ? bounds.End.Z : bounds.Position.Z : z);
                float d2 = dx*dx + dz*dz;
                float pull = speed * Mathf.SmoothStep(0, 1, 1f - d2 / 1.10f);
                if (edges == 1)
                {
                    // A wall behind a hook blocks the player's wake.
                    if (dz * facing < -.035f) pull = 0;
                    if ((toLocal.Basis * travel).X < 0) pull = -pull;
                }
                if (i == draftEdge && sash is not null && d2 < 12.25f && IsInstanceValid(sash.Hinge))
                {
                    float open = Mathf.Clamp((sash.Hinge.Rotation.Y - sash.RestYaw) /
                        (sash.OpenYaw - sash.RestYaw), 0, 1);
                    if (open > .001f)
                    {
                        // Both sides of the window catch the same gust,
                        // with a smaller flutter of their own.
                        float breeze = .58f + .21f * Mathf.Sin(time*2.3f + centre.X*.28f + centre.Z*.33f)
                            + .13f * Mathf.Sin(time*3.7f + phase*.6f);
                        pull += open * draft * breeze * Mathf.SmoothStep(0, 1, 1f - d2 / 12.25f);
                    }
                }
                ref var spring = ref _springs[i];
                if (pull == 0 && spring.Sleeping) continue;
                float last = spring.Offset;
                spring.Step(Mathf.Clamp(pull, -1, 1), dt, frequency);
                _active |= !spring.Sleeping;
                if (edges == 1)
                {
                    if (last < 0 || spring.Offset < 0) part.SetBlendShapeValue(0, Mathf.Max(0, -spring.Offset));
                    if (last > 0 || spring.Offset > 0) part.SetBlendShapeValue(1, Mathf.Max(0, spring.Offset));
                }
                else part.SetBlendShapeValue(i, Mathf.Max(0, spring.Offset));
            }
            return _active;
        }
    }

    private struct ClothSpring
    {
        internal float Offset;
        private float _velocity;
        internal readonly bool Sleeping => Offset == 0 && _velocity == 0;

        internal void Step(float pull, float dt, float frequency)
        {
            _velocity += ((pull - Offset) * frequency * frequency - .92f * frequency * _velocity) * dt;
            Offset = Mathf.Clamp(Offset + _velocity * dt, -1, 1);
            if (pull == 0 && Mathf.Abs(Offset) < .002f && Mathf.Abs(_velocity) < .012f)
                Offset = _velocity = 0;
        }
    }
}
