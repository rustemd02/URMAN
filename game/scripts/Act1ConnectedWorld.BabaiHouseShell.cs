using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private readonly record struct BabaiShellOpening(string Name, float Across, float Bottom, float Width, float Height, bool Door=false)
    {
        public float Left => Across - Width * .5f;
        public float Right => Across + Width * .5f;
        public float Top => Bottom + Height;
    }

    // One indexed surface per finish. A sloping board, a log facet and a
    // folded sheet all have four corners, sometimes just three at a rake.
    private sealed class BabaiShellSurface(int reservedQuads = 0)
    {
        private readonly List<Vector3> _points = new(4 * reservedQuads);
        private readonly List<Vector3> _normals = new(4 * reservedQuads);
        private readonly List<Vector2> _uvs = new(4 * reservedQuads);
        private readonly List<int> _indices = new(6 * reservedQuads);

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector3? grainCentre = null)
        {
            var cross = (c - a).Cross(d - b);
            if (cross.LengthSquared() < 1e-14f) return;
            // Godot front faces wind clockwise from outdoors.
            var reverse = cross.Dot(outward) > 0;
            var normal = (reverse ? cross : -cross).Normalized();
            var first = _points.Count;
            Vertex(a); Vertex(b); Vertex(c); Vertex(d);
            if (b != c) Triangle(first, first + 1, first + 2);
            if (a != d) Triangle(first, first + 2, first + 3);

            void Vertex(Vector3 point)
            {
                _points.Add(point);
                _normals.Add(normal);
                var local = point - grainCentre.GetValueOrDefault();
                var uv = Math.Abs(outward.X) > .5f ? new Vector2(local.Z, local.Y)
                    : Math.Abs(outward.Y) > .5f ? new Vector2(local.X, local.Z) : new Vector2(local.X, local.Y);
                _uvs.Add(grainCentre.HasValue ? Vector2.One * .5f + uv / .28f : uv);
            }
            void Triangle(int i, int j, int k)
            {
                _indices.Add(i); _indices.Add(reverse ? k : j); _indices.Add(reverse ? j : k);
            }
        }

        public ArrayMesh Build()
        {
            using var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _points.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = _uvs.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            // The mesh now owns its packed data. Reuse the working buffers
            // for the next wall without coupling their culling bounds.
            _points.Clear(); _normals.Clear(); _uvs.Clear(); _indices.Clear();
            return mesh;
        }
    }

    // Coordinates are measured across the wall, up from the house floor,
    // and out from its survey axis. Every finish uses the same jamb cuts.
    private readonly record struct BabaiTimberWall(bool AlongX, float Plane, float From, float To, float Outward)
    {
        private Vector3 Outside => (AlongX ? Vector3.Back : Vector3.Right) * Outward;
        private Vector3 Axis => AlongX ? Vector3.Right : Vector3.Back;
        public Vector3 Point(float x, float y, float depth = 0) => AlongX
            ? new(x, y, Plane + Outward * depth) : new(Plane + Outward * depth, y, x);

        // A saddle is the negative of the crossing log's profile. Both axes
        // sample the same heights, half a course apart. The two exposed ends
        // meet the long faces along that curve, without crossed cylinders.
        public void Logs(BabaiShellSurface timber, BabaiShellSurface ends, float a, float b, float bottom, float top)
        {
            const float pitch = BabaiHousePlan.Storey / 11;
            static float Centre(float y, bool alongX) => pitch * (alongX ? MathF.Floor(y / pitch) + .5f : MathF.Round(y / pitch));
            static float Radius(float y, bool alongX)
            {
                var dy = y - Centre(y, alongX);
                return Mathf.Sqrt(.14f * .14f - dy * dy);
            }
            var lower = Radius(bottom, AlongX); var upper = Radius(top, AlongX);
            var saddleLow = Radius(bottom, !AlongX); var saddleHigh = Radius(top, !AlongX);
            timber.Quad(Point(a == From ? a + saddleLow : a, bottom, lower),
                Point(b == To ? b - saddleLow : b, bottom, lower),
                Point(b == To ? b - saddleHigh : b, top, upper),
                Point(a == From ? a + saddleHigh : a, top, upper), Outside);
            var centre = Centre((bottom + top) * .5f, AlongX);
            // Flatten only the bearing edges, leaving round ends and a
            // small bevel on the saw cut. UV rings are local to each log.
            if (a == From) End(From, -1, this);
            if (b == To) End(To, 1, this);
            void End(float corner, float sign, BabaiTimberWall wall)
            {
                var foot = corner + sign * (.27f - .32f * Mathf.Max(.096f - lower, 0));
                var head = corner + sign * (.27f - .32f * Mathf.Max(.096f - upper, 0));
                var shoulder0 = corner + sign * saddleLow;
                var shoulder1 = corner + sign * saddleHigh;
                var p0 = wall.Point(foot, bottom, lower); var p1 = wall.Point(head, top, upper);
                var p2 = wall.Point(head, top, -upper); var p3 = wall.Point(foot, bottom, -lower);
                timber.Quad(wall.Point(shoulder0, bottom, lower), p0, p1, wall.Point(shoulder1, top, upper), wall.Outside);
                timber.Quad(wall.Point(shoulder0, bottom, -lower), p3, p2, wall.Point(shoulder1, top, -upper), -wall.Outside);
                ends.Quad(p0, p3, p2, p1, wall.Axis * sign, wall.Point(corner, centre));
                if (bottom == 0)
                    timber.Quad(wall.Point(shoulder0, bottom, lower), p0, p3, wall.Point(shoulder0, bottom, -lower), Vector3.Down);
                if (top == BabaiHousePlan.Storey)
                    timber.Quad(wall.Point(shoulder1, top, upper), p1, p2, wall.Point(shoulder1, top, -upper), Vector3.Up);
            }
        }

        public void LapSiding(BabaiShellSurface boards, float a, float b, float bottom, float top)
        {
            const float step = (BabaiHousePlan.Loft - BabaiHousePlan.Storey) / 18;
            var row = MathF.Floor(((bottom + top) * .5f - BabaiHousePlan.Storey) / step);
            var foot = BabaiHousePlan.Storey + step * row;
            float Face(float y) => .14f - .026f * ((y - foot) / step);
            var low = Face(bottom); var high = Face(top);
            // Mitred corners meet under the corner boards. The lower lip
            // returns to the preceding course, casting a real shadow.
            var l0 = a == From ? a - low : a; var r0 = b == To ? b + low : b;
            var l1 = a == From ? a - high : a; var r1 = b == To ? b + high : b;
            boards.Quad(Point(l0, bottom, low), Point(r0, bottom, low), Point(r1, top, high), Point(l1, top, high), Outside);
            if (Mathf.IsEqualApprox(bottom, foot))
            {
                var bed = row == 0 ? .05f : .114f;
                boards.Quad(Point(l0, bottom, low), Point(r0, bottom, low),
                    Point(b == To ? b + bed : b, bottom, bed), Point(a == From ? a - bed : a, bottom, bed), Vector3.Down);
            }
        }

        public void DoorReveals(BabaiShellSurface timber, BabaiShellOpening door)
        {
            foreach (var edge in new[] { door.Left, door.Right })
                timber.Quad(Point(edge, door.Bottom, -.10f), Point(edge, door.Bottom, .14f),
                    Point(edge, door.Top, .14f), Point(edge, door.Top, -.10f), edge == door.Left ? Axis : -Axis);
            timber.Quad(Point(door.Left, door.Top, -.10f), Point(door.Right, door.Top, -.10f),
                Point(door.Right, door.Top, .14f), Point(door.Left, door.Top, .14f), Vector3.Down);
        }

        // Vertical boarding runs uninterrupted through eave height. Split
        // only at board bevels, the ridge and actual attic window jambs.
        public void Mansard(BabaiShellSurface boards, BabaiShellSurface gable, List<BabaiShellOpening> openings)
        {
            const float slope = (BabaiHousePlan.Ridge - BabaiHousePlan.Eave) / (BabaiHousePlan.Width * .5f);
            var windows = openings.Where(o => o.Top > BabaiHousePlan.Loft).ToArray();
            var left = From - .14f; var right = To + .14f;
            var count = Mathf.RoundToInt((right - left) / .16f);
            var pitch = (right - left) / count;
            // Close the projecting board feet over the last lap.
            boards.Quad(Point(left, BabaiHousePlan.Loft, .14f), Point(right, BabaiHousePlan.Loft, .14f),
                Point(To + .114f, BabaiHousePlan.Loft, .114f), Point(From - .114f, BabaiHousePlan.Loft, .114f), Vector3.Down);
            var cuts = new SortedSet<float> { left, right };
            if (AlongX) cuts.UnionWith([BabaiHousePlan.West, BabaiHousePlan.CentreX, BabaiHousePlan.East]);
            foreach (var window in windows) { cuts.Add(window.Left); cuts.Add(window.Right); }
            var wall = this;
            var sideTop = BabaiHousePlan.Ridge - slope * Math.Abs(Plane + Outward * .14f - BabaiHousePlan.CentreX);
            float Roof(float x) => wall.AlongX ? BabaiHousePlan.Ridge - slope * Math.Abs(x - BabaiHousePlan.CentreX) : sideTop;
            var a = left;
            foreach (var b in cuts)
            {
                if (b <= a) continue;
                var bottom = BabaiHousePlan.Loft;
                foreach (var window in windows)
                {
                    if (window.Left >= b || window.Right <= a) continue;
                    Span(a, b, bottom, window.Bottom);
                    bottom = window.Top;
                }
                Span(a, b, bottom, BabaiHousePlan.Ridge);
                a = b;
            }
            void Span(float start, float end, float bottom, float limit)
            {
                if (wall.AlongX && start >= BabaiHousePlan.West && end <= BabaiHousePlan.East && limit > BabaiHousePlan.Eave)
                {
                    // The same pierced gable gives the attic its room face,
                    // two-sided contacts and the opaque occluder source.
                    var baseY = Math.Max(bottom, BabaiHousePlan.Eave);
                    var y0 = Math.Max(baseY, Math.Min(limit, Roof(start)));
                    var y1 = Math.Max(baseY, Math.Min(limit, Roof(end)));
                    foreach (var d in new[] { -.10f, .10f })
                        gable.Quad(wall.Point(start, baseY, d), wall.Point(end, baseY, d),
                            wall.Point(end, y1, d), wall.Point(start, y0, d), wall.Outside * Math.Sign(d));
                }
                var first = Math.Max(0, Mathf.FloorToInt((start - left) / pitch));
                for (var i = first; i < count && left + i * pitch < end; i++)
                {
                    var x0 = left + i * pitch; var x1 = left + (i + 1) * pitch;
                    if (i > 0) Edge(x0, x0 + .006f, .129f, .14f);
                    Edge(i == 0 ? left : x0 + .006f, i == count - 1 ? right : x1 - .006f, .14f, .14f);
                    if (i < count - 1) Edge(x1 - .006f, x1, .14f, .129f);
                }
                void Edge(float x0, float x1, float d0, float d1)
                {
                    var u = Math.Max(start, x0); var v = Math.Min(end, x1);
                    if (v - u < .00001f) return;
                    var du = Mathf.Lerp(d0, d1, (u - x0) / (x1 - x0));
                    var dv = Mathf.Lerp(d0, d1, (v - x0) / (x1 - x0));
                    boards.Quad(wall.Point(u, bottom, du), wall.Point(v, bottom, dv),
                        wall.Point(v, Math.Min(limit, Roof(v)), dv), wall.Point(u, Math.Min(limit, Roof(u)), du), wall.Outside);
                }
            }
        }
    }

    private void BuildBabaiNewExteriorGeometry(Node3D shell, Material logMaterial, Material roofMaterial, Material snowMaterial)
    {
        var contacts = new StaticBody3D { Name="BabaiContinuousShellContacts", CollisionLayer=1, CollisionMask=0 };
        contacts.SetMeta("collisionOwner","babai-continuous-house");
        shell.AddChild(contacts);
        var lining=PainterlyMaterialLibrary.ForColor("d5c9ae","plaster_domestic",sheltered:true);
        var trim=PainterlyMaterialLibrary.ForColor("e1d8bd","wood_painted_trim");
        void Contact(string name,Vector3 size,Vector3 at)
            => contacts.AddChild(new CollisionShape3D {Name=name,Position=at,Shape=new BoxShape3D {Size=size}});
        MeshInstance3D MeshPart(string name,Mesh mesh,Vector3 at,Material material,Vector3 rotation=default)
        {
            var part=new MeshInstance3D {Name=name,Mesh=mesh,Position=at,Rotation=rotation,MaterialOverride=material};
            shell.AddChild(part);return part;
        }
        var front=new List<BabaiShellOpening>
        {
            new("FrontWest",-4.67f,.74f,.82f,1.4f),
            // Let the radio and the open sewing-tin lid fit below the sash.
            new("Front0",-.85f,1.49f,1.06f,.80f),
            new("Front1",1f,.74f,1.06f,1.4f),new("Front2",2.85f,.74f,1.06f,1.4f),
            new("FrontEast",5.05f,.74f,1.06f,1.4f),new("Entry",StyleBenchmarkInteriorFactory.DoorX,0,StyleBenchmarkInteriorFactory.DoorWidth,StyleBenchmarkInteriorFactory.DoorHeight,true),
            new("AtticFrontWest",-2.4f,6.4f,.9f,1.2f),new("AtticFrontEast",2.4f,6.4f,.9f,1.2f)
        };
        var rear=new List<BabaiShellOpening> {new("AtticRear",0,6.4f,.9f,1.2f)};
        var upper=new[]{-4.8f,-2.4f,0f,2.4f,4.8f};
        for(var i=0;i<upper.Length;i++)
        {
            front.Add(new("UpperFront"+i,i==0?-4.1f:upper[i],3.54f,1.06f,1.4f));
            rear.Add(new("UpperRear"+i,i==0?-4.75f:i==2?1f:upper[i],i<2?4f:3.54f,i==0?.84f:1.06f,i<2?1.2f:1.4f));
        }
        var rearLower=new[]{-4.75f,-2.4f,1.10f,4.7f};
        for(var i=0;i<rearLower.Length;i++)rear.Add(new("Rear"+i,rearLower[i],.74f,i==0?.84f:1.06f,1.4f));
        var west=new List<BabaiShellOpening>();var east=new List<BabaiShellOpening>();
        for(var floor=0;floor<2;floor++)
        {
            west.Add(new("WestRear"+floor,floor==0?-5.75f:-5.5f,floor==0?1.15f:3.54f,1.06f,floor==0?1.05f:1.4f));
            west.Add(new("WestFront"+floor,.5f,.74f+floor*2.8f,1.06f,1.4f));
            east.Add(new("EastRear"+floor,-5.5f,.74f+floor*2.8f,1.06f,1.4f));
        }

        // Keep the notch samples identical even where one wall has a sill
        // or lintel at a different height from its neighbour.
        var lowerCuts = new SortedSet<float>();
        for (var i = 0; i < 11 * 8; i++) lowerCuts.Add(BabaiHousePlan.Storey * i / (11 * 8));
        lowerCuts.Add(BabaiHousePlan.Storey);
        foreach (var o in front.Concat(rear).Concat(west).Concat(east).Where(o => o.Bottom < BabaiHousePlan.Storey))
        {
            lowerCuts.Add(o.Bottom);
            lowerCuts.Add(o.Top);
        }

        // Eight cut ends per band. The long wall also has a face per
        // solid span and four shoulders. These are capacity hints only.
        var lowerBands = lowerCuts.Count - 1;
        var ends = new BabaiShellSurface(8 * lowerBands);
        var timber = new BabaiShellSurface((5 + front.Count(o => o.Bottom < BabaiHousePlan.Storey)) * lowerBands);
        var gable = new BabaiShellSurface();
        // Roughly 200 lap segments with returns, and 300 upright boards
        // with two bevels each, plus the cuts around the attic windows.
        var siding = new BabaiShellSurface(512);
        var mansard = new BabaiShellSurface(1024);

        // Room light masks follow the storey. The four walls on one level
        // share a material, shell-local coordinates and the same mask.
        using var main = new SurfaceTool(); using var upperWall = new SurfaceTool(); using var loftWall = new SurfaceTool();
        var linings = new[] { main, upperWall, loftWall };
        foreach (var tool in linings) tool.Begin(Mesh.PrimitiveType.Triangles);
        var unit = RuralPropGeometry.Box(Vector3.One);
        void Wall(string name,bool alongX,float plane,float from,float to,float outward,float yaw,List<BabaiShellOpening> openings)
        {
            var wall = new BabaiTimberWall(alongX, plane, from, to, outward);
            var heights = new SortedSet<float> { 0, BabaiHousePlan.Storey, BabaiHousePlan.Loft, BabaiHousePlan.Eave };
            foreach (var o in openings)
            {
                heights.Add(Math.Min(o.Bottom, BabaiHousePlan.Eave));
                heights.Add(Math.Min(o.Top, BabaiHousePlan.Eave));
                if (o.Door) wall.DoorReveals(timber, o);
                else BuildBabaiActiveWindow(shell, o.Name, wall.Point(o.Across, o.Bottom + o.Height * .5f), yaw, o.Width, o.Height);
            }

            openings.Sort((a, b) => a.Across.CompareTo(b.Across));
            // The same scan across open spans drives the visible courses,
            // lined rooms and solid strips. Only the outside needs board cuts.
            var upperCuts = new SortedSet<float>(heights.Where(y => y >= BabaiHousePlan.Storey && y <= BabaiHousePlan.Loft));
            for (var i = 1; i < 18; i++) upperCuts.Add(Mathf.Lerp(BabaiHousePlan.Storey, BabaiHousePlan.Loft, i / 18f));
            Bands(lowerCuts, (a, b, low, high) => wall.Logs(timber, ends, a, b, low, high));
            Bands(upperCuts, (a, b, low, high) => wall.LapSiding(siding, a, b, low, high));
            Bands(heights, (a, b, low, high) =>
            {
                var size = alongX ? new Vector3(b-a, high-low, .20f) : new Vector3(.20f, high-low, b-a);
                var at = wall.Point((a+b)*.5f, (low+high)*.5f);
                Contact(name+"Strip"+contacts.GetChildCount(), size, at);
                var skin = alongX ? new Vector3(size.X, size.Y, .012f) : new Vector3(.012f, size.Y, size.Z);
                var plaster = low >= BabaiHousePlan.Loft ? loftWall : low >= BabaiHousePlan.Storey ? upperWall : main;
                plaster.AppendFrom(unit, 0, new Transform3D(Basis.FromScale(skin), wall.Point((a+b)*.5f, (low+high)*.5f, -.095f)));
            });
            void Bands(SortedSet<float> cuts, Action<float, float, float, float> span)
            {
                var low = cuts.Min;
                foreach (var high in cuts)
                {
                    if (high - low < .00001f) continue;
                    var cursor = from;
                    foreach (var hole in openings)
                    {
                        if (hole.Bottom >= high || hole.Top <= low) continue;
                        if (hole.Left > cursor) span(cursor, hole.Left, low, high);
                        cursor = hole.Right;
                    }
                    if (cursor < to) span(cursor, to, low, high);
                    low = high;
                }
            }
            MeshPart("Babai_Wall_"+name, timber.Build(), Vector3.Zero, logMaterial);
            wall.Mansard(mansard, gable, openings);
            if (!alongX) return;
            var panel = MeshPart("BabaiInnerLining"+name+"Gable", gable.Build(), Vector3.Zero, lining);
            contacts.AddChild(new CollisionShape3D { Name=name+"GableContact", Shape=panel.Mesh.CreateTrimeshShape() });
        }
        Wall("Front",true,BabaiHousePlan.WallFront,BabaiHousePlan.WallWest,BabaiHousePlan.WallEast,1,0,front);
        Wall("Back",true,BabaiHousePlan.WallBack,BabaiHousePlan.WallWest,BabaiHousePlan.WallEast,-1,180,rear);
        Wall("West",false,BabaiHousePlan.WallWest,BabaiHousePlan.WallBack,BabaiHousePlan.WallFront,-1,-90,west);
        Wall("East",false,BabaiHousePlan.WallEast,BabaiHousePlan.WallBack,BabaiHousePlan.WallFront,1,90,east);

        for (var level=0; level<linings.Length; level++)
            MeshPart("BabaiInnerLining"+level, linings[level].Commit(), Vector3.Zero, lining);
        MeshPart("BabaiEndGrain", ends.Build(), Vector3.Zero, PainterlyMaterialLibrary.ForColor("a37c54", "wood_cut"));
        MeshPart("Babai_Wall_Clapboard", siding.Build(), Vector3.Zero, PainterlyMaterialLibrary.ForColor("668780", "wood_painted_trim"));
        MeshPart("Babai_Wall_MansardBoards", mansard.Build(), Vector3.Zero, PainterlyMaterialLibrary.ForColor("416967", "wood_painted_trim"));

        const float slope = (BabaiHousePlan.Ridge - BabaiHousePlan.Eave) / (BabaiHousePlan.Width * .5f);
        const float run = BabaiHousePlan.RoofHalfRun;
        const float roofDepth = BabaiHousePlan.Depth + 1.3f;
        var angle = Mathf.Atan(slope);
        var length = run / Mathf.Cos(angle);
        var innerRoof = PainterlyMaterialLibrary.ForColor("927a5c", "wood_floor_planked", sheltered:true);
        const int pans = 22;
        var winter = VillageSeason.Winter;
        // The zinc folds and ridge stay outside the two occluder sources.
        var zinc = new BabaiShellSurface(8 + (winter ? 0 : 2 * (pans - 1) * 4));
        var snowRidge = new BabaiShellSurface(winter ? 8 : 0);
        var sheet = RuralPropGeometry.Box(new(length, .16f, roofDepth));
        var undersideSheet = RuralPropGeometry.Box(new(length, .035f, BabaiHousePlan.Depth+.2f));
        using var rakes = new SurfaceTool();
        rakes.Begin(Mesh.PrimitiveType.Triangles);
        var rakeBoard = RuralPropGeometry.ChamferBox(new(length, .205f, .086f), .006f);
        var soffit = RuralPropGeometry.Box(new(length, .032f, .40f));
        foreach (var side in new[] { -1f, 1f })
        {
            var rotation = new Vector3(0, 0, -side * angle);
            var normal = new Vector3(side * Mathf.Sin(angle), Mathf.Cos(angle), 0);
            var downSlope = new Vector3(side * Mathf.Cos(angle), -Mathf.Sin(angle), 0);
            var centre = new Vector3(BabaiHousePlan.CentreX + side * run * .5f, BabaiHousePlan.Ridge - run * .5f * slope, BabaiHousePlan.CentreZ);
            // Retain two simple, solid occlusion sources and matching contacts.
            var roof = MeshPart("BabaiRoof"+side, sheet, centre + normal * .08f, roofMaterial, rotation);
            contacts.AddChild(new CollisionShape3D { Name="RoofContact"+side, Transform=roof.Transform, Shape=new BoxShape3D { Size=new(length, .16f, roofDepth) } });
            MeshPart("LoftRoofLining"+side, undersideSheet, centre - normal * .0175f, innerRoof, rotation);
            foreach (var (name, z, direction) in new[] { ("Front", BabaiHousePlan.Front+.637f, 1), ("Back", BabaiHousePlan.Back-.637f, -1) })
            {
                MeshPart("Babai_"+name+(side < 0 ? "_VergeLeft" : "_VergeRight"), rakeBoard,
                    (centre with { Z=z }) + normal * .026f, trim, rotation);
                var underside = (centre with { Z=z - direction * .235f }) - normal * .016f;
                rakes.AppendFrom(soffit, 0, new Transform3D(Basis.FromEuler(rotation), underside));
            }

            // Raised double folds run downhill to the change of pitch.
            // A continuous winter blanket completely buries the folds.
            if (winter)
            {
                MeshPart("BabaiRoofSnow"+side, RuralPropGeometry.Box(new(length, .10f, roofDepth)), centre + normal * .21f, snowMaterial, rotation);
                Cap(snowRidge, .26f);
            }
            else
            {
                for (var i = 1; i < pans; i++)
                {
                    var z = BabaiHousePlan.Back - .65f + roofDepth * i / pans;
                    var origin = (centre with { Z=z }) + normal * .16f - downSlope * (length * .5f - .12f);
                    var runVector = downSlope * (length - .12f);
                    var foot0 = origin - Vector3.Back * .012f; var foot1 = origin + Vector3.Back * .012f;
                    var crown0 = origin + normal * .035f - Vector3.Back * .005f;
                    var crown1 = origin + normal * .035f + Vector3.Back * .005f;
                    zinc.Quad(foot0, foot0 + runVector, crown0 + runVector, crown0, Vector3.Forward);
                    zinc.Quad(foot1, foot1 + runVector, crown1 + runVector, crown1, Vector3.Back);
                    zinc.Quad(crown0, crown0 + runVector, crown1 + runVector, crown1, normal);
                    zinc.Quad(foot0 + runVector, foot1 + runVector, crown1 + runVector, crown0 + runVector, downSlope);
                }
            }
            Cap(zinc, .16f);
            void Cap(BabaiShellSurface surface, float thickness)
            {
                var centreLine = new Vector3(BabaiHousePlan.CentreX, BabaiHousePlan.Ridge + (thickness + .045f) / normal.Y,
                    BabaiHousePlan.Back - .65f);
                var hem = centreLine + downSlope * .222f;
                var lip = hem - normal * .047f;
                var span = Vector3.Back * roofDepth;
                surface.Quad(centreLine, centreLine + span, hem + span, hem, normal);
                surface.Quad(hem, hem + span, lip + span, lip, downSlope);
                var basePoint = centreLine - Vector3.Up * .095f;
                surface.Quad(centreLine, hem, lip, basePoint, Vector3.Forward);
                surface.Quad(centreLine + span, hem + span, lip + span, basePoint + span, Vector3.Back);
            }
        }
        MeshPart("BabaiGableSoffits", rakes.Commit(), Vector3.Zero, innerRoof);
        MeshPart("BabaiRoofRidge", zinc.Build(), Vector3.Zero, roofMaterial);
        if (winter) MeshPart("BabaiRoofRidgeSnow", snowRidge.Build(), Vector3.Zero, snowMaterial);
        foreach(var z in new[]{-5f,-2f,1.4f})
        {
            var beamY=BabaiHousePlan.Eave+.68f;
            var size=new Vector3(2*((BabaiHousePlan.Ridge-beamY)/slope+.05f),.16f,.14f);
            var at=new Vector3(BabaiHousePlan.CentreX,beamY,z);
            MeshPart("LoftCollarBeam"+z,RuralPropGeometry.BevelBox(size,.01f),at,logMaterial);
            Contact("LoftCollarBeamContact"+z,size,at);
        }
        // A low landing meets the retained entrance panel/target, without rails
        // across its approach. Terrain/foundation integration remains the caller.
        const float porchStart=BabaiHousePlan.WallFront+.10f;
        var porchSize=new Vector3(2.4f,.16f,BabaiHousePlan.PorchEnd-porchStart);
        var porchAt=new Vector3(StyleBenchmarkInteriorFactory.DoorX,-.08f,(porchStart+BabaiHousePlan.PorchEnd)*.5f);
        using var decking=new SurfaceTool();
        decking.Begin(Mesh.PrimitiveType.Triangles);
        const int planks=8;
        var spacing=porchSize.Z/planks;
        var board=RuralPropGeometry.BevelBox(new(porchSize.X,.049f,spacing-.004f),.005f);
        for(var i=0;i<planks;i++)
            decking.AppendFrom(board,0,new Transform3D(Basis.Identity,new(0,.0555f,(i+.5f)*spacing-porchSize.Z*.5f)));
        var beam=RuralPropGeometry.BevelBox(new(.13f,.111f,porchSize.Z),.006f);
        foreach(var x in new[]{-1.04f,0f,1.04f})
            decking.AppendFrom(beam,0,new Transform3D(Basis.Identity,new(x,-.0245f,0)));
        var apron=RuralPropGeometry.BevelBox(new(2.4f,.109f,.04f),.004f);
        decking.AppendFrom(apron,0,new Transform3D(Basis.Identity,new(0,-.0245f,porchSize.Z*.5f-.021f)));
        MeshPart("BabaiEntranceLanding",decking.Commit(),porchAt,logMaterial);
        Contact("EntranceLandingContact",porchSize,porchAt);
    }
}
