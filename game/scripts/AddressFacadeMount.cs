using Godot;

namespace Urman.Godot;

/// <summary>Mounts the entire physical plate on an exterior facade. Exact polygon
/// subtraction checks openings; a foreground prism includes posts and annexes.
/// The plate is a village house plate, 0.60 x 0.23 m (2026-09-24: the author
/// found the former 1.18 m street-sign size too big), the same on every house,
/// and hangs beside the door at human reading height so a row of plates reads
/// level (author 2026-10-04: no roof edges, plinths, fences or invented
/// platforms; when the facade cannot carry the plate beside the entrance, the
/// import records the failure instead of inventing a mount).</summary>
internal static class AddressFacadeMount
{
    internal const float HalfWidth=.30f, HalfHeight=.115f;
    internal const float RivetX=HalfWidth-.03f, RivetY=HalfHeight-.03f;
    // Plate centre above the facade's ground or its explicit raised entrance floor. This is a human reading band
    // beside the entrance, not "under the eave": 1.5 m is the lowest comfortable
    // letter line, 2.1 m the highest, 1.8 m the target. A wall shorter than the
    // band yields no candidate, and the mount honestly fails.
    internal const float MountHeight=1.8f, MountLow=1.5f, MountHigh=2.1f;
    internal const string ReadingFloorMeta="addressSignReadingFloor";
    // The board may follow hewn-log courses and casing by at most this much, so
    // it still reads as screwed to the wall - never a ledge, shelf, canopy or
    // roof verge pushed out in front of it.
    internal const float MaxCladdingProud=.09f;
    // The plate offset in front of the drawn wall plane (2.1 cm).
    internal const float MountOffset=.021f;
    internal const string FenceMountSuffix=" (parcel fence mount)";
    internal sealed record Triangle(Vector2 A,Vector2 B,Vector2 C);
    internal sealed record Coverage(bool Supported,double MissingArea,string Owner,string Reason,bool TimberCladding=false,float Depth=MountOffset);
    internal sealed record Face(Vector3 A,Vector3 B,Vector3 C,string Owner);
    private sealed record PreparedWallMeshFaces(Vector3[] Vertices,string Owner);
    private sealed record PreparedMeshFaces(MeshInstance3D Instance,Mesh Mesh,Transform3D Transform,Aabb WorldBounds,string Owner)
    {
        public Face[]? Faces;
    }
    private sealed record BoundsNode(Vector3 Minimum,Vector3 Maximum,int Left,int Right,int Start,int Count,bool CanPrune);

    /// <summary>A synchronous, caller-owned snapshot for repeated sightline queries during one world-build pass.</summary>
    internal sealed class PreparedWorldFaces
    {
        private const int BoundsLeafSize=8;
        private readonly PreparedMeshFaces[] _meshes;
        private readonly int[] _boundsOrder;
        private readonly BoundsNode[] _boundsTree;
        private readonly int _boundsRoot;
        private readonly long _meshSnapshotTicks;
        private readonly long _boundsTreeTicks;
        private long _visibleQueryCount;
        private long _visibleCandidateCount;
        private long _visibleCandidateTicks;
        private long _faceTransformCount;
        private long _transformedTriangleCount;
        private long _faceTransformTicks;
        private long _visibleTotalTicks;
        private bool _profileReported;

        internal PreparedWorldFaces(Node3D root)
        {
            var meshSnapshotStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            _meshes=Descendants(root).OfType<MeshInstance3D>()
                .Select(mesh=>(Instance:mesh,Mesh:mesh.Mesh))
                .Where(pair=>pair.Mesh is not null
                    &&!IsWalkThroughFoliage(pair.Instance)
                    &&!IsInteriorDressing(pair.Instance))
                .Select(pair=>
                {
                    var transform=pair.Instance.GlobalTransform;
                    var bounds=pair.Mesh!.GetAabb();
                    var worldBounds=Bounds(Enumerable.Range(0,8).Select(i=>transform*bounds.GetEndpoint(i)));
                    return new PreparedMeshFaces(pair.Instance,pair.Mesh!,transform,worldBounds,pair.Instance.GetPath().ToString());
                }).ToArray();
            _meshSnapshotTicks = System.Diagnostics.Stopwatch.GetTimestamp() - meshSnapshotStarted;

            var boundsTreeStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            _boundsOrder=Enumerable.Range(0,_meshes.Length).ToArray();
            var nodes=new List<BoundsNode>();
            _boundsRoot=_meshes.Length==0?-1:BuildBoundsTree(_boundsOrder,0,_boundsOrder.Length,nodes);
            _boundsTree=nodes.ToArray();
            _boundsTreeTicks = System.Diagnostics.Stopwatch.GetTimestamp() - boundsTreeStarted;
        }

        internal Face[] VisibleFaces(Aabb bounds)
        {
            var visibleStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            var result=new List<Face>();
            var candidates=new List<int>();
            var candidateStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            if(_boundsRoot>=0)CollectBoundsCandidates(_boundsRoot,bounds,CanSafelyPrune(bounds),candidates);
            candidates.Sort(); // Restore the original depth-first mesh order before materializing faces.
            _visibleCandidateTicks += System.Diagnostics.Stopwatch.GetTimestamp() - candidateStarted;
            _visibleCandidateCount += candidates.Count;
            _visibleQueryCount++;
            foreach(var index in candidates)
            {
                var prepared=_meshes[index];
                if(!prepared.WorldBounds.Intersects(bounds))continue;
                var mesh=prepared.Instance;
                if(mesh.Mesh is null||!mesh.IsVisibleInTree())continue;
                if(mesh.GetParent() is AddressSignVisualComponent)continue;
                var faces = prepared.Faces;
                if(faces is null)
                {
                    var transformStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                    faces = TransformFaces(prepared.Mesh,prepared.Transform,prepared.Owner);
                    _faceTransformTicks += System.Diagnostics.Stopwatch.GetTimestamp() - transformStarted;
                    _faceTransformCount++;
                    _transformedTriangleCount += faces.Length;
                    prepared.Faces = faces;
                }
                result.AddRange(faces);
            }
            var visibleFaces = result.ToArray();
            _visibleTotalTicks += System.Diagnostics.Stopwatch.GetTimestamp() - visibleStarted;
            return visibleFaces;
        }

        internal void ReportProfile()
        {
            if (_profileReported) return;
            _profileReported = true;
            static string Seconds(long ticks) => (ticks / (double)System.Diagnostics.Stopwatch.Frequency)
                .ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);

            GD.Print($"world-build-profile|address-face-snapshot|{Seconds(_meshSnapshotTicks + _boundsTreeTicks)}s"
                + $" meshes={_meshes.Length} mesh-snapshot={Seconds(_meshSnapshotTicks)}s bvh={Seconds(_boundsTreeTicks)}s"
                + $" visible-queries={_visibleQueryCount} broadphase-candidates={_visibleCandidateCount}"
                + $" candidate-search={Seconds(_visibleCandidateTicks)}s face-transforms={_faceTransformCount}"
                + $" transformed-triangles={_transformedTriangleCount} transform-faces={Seconds(_faceTransformTicks)}s"
                + $" visible-total={Seconds(_visibleTotalTicks)}s");
        }

        private int BuildBoundsTree(int[] order,int start,int count,List<BoundsNode> nodes)
        {
            var minimum=Vector3.Zero;
            var maximum=Vector3.Zero;
            var hasSafeBounds=false;
            var canPrune=true;
            for(var i=0;i<count;i++)
            {
                var bounds=_meshes[order[start+i]].WorldBounds;
                if(!CanSafelyPrune(bounds))
                {
                    canPrune=false;
                    continue;
                }
                var leafMinimum=ComponentMin(bounds.Position,bounds.End);
                var leafMaximum=ComponentMax(bounds.Position,bounds.End);
                if(!hasSafeBounds)
                {
                    minimum=leafMinimum;
                    maximum=leafMaximum;
                    hasSafeBounds=true;
                }
                else
                {
                    minimum=ComponentMin(minimum,leafMinimum);
                    maximum=ComponentMax(maximum,leafMaximum);
                }
            }
            var index=nodes.Count;
            nodes.Add(new(minimum,maximum,-1,-1,start,count,canPrune));
            if(count<=BoundsLeafSize)return index;

            var spanX=(double)maximum.X-minimum.X;
            var spanY=(double)maximum.Y-minimum.Y;
            var spanZ=(double)maximum.Z-minimum.Z;
            var axis=spanX>=spanY&&spanX>=spanZ?0:spanY>=spanZ?1:2;
            Array.Sort(order,start,count,Comparer<int>.Create((left,right)=>
            {
                static double Center(Aabb value,int axis)
                {
                    var start=axis switch {0=>value.Position.X,1=>value.Position.Y,_=>value.Position.Z};
                    var end=axis switch {0=>value.End.X,1=>value.End.Y,_=>value.End.Z};
                    return ((double)start+end)*.5d;
                }
                var leftCentre=Center(_meshes[left].WorldBounds,axis);
                var rightCentre=Center(_meshes[right].WorldBounds,axis);
                var comparison=leftCentre.CompareTo(rightCentre);
                return comparison!=0?comparison:left.CompareTo(right);
            }));

            var leftCount=count/2;
            var leftChild=BuildBoundsTree(order,start,leftCount,nodes);
            var rightChild=BuildBoundsTree(order,start+leftCount,count-leftCount,nodes);
            nodes[index]=new(minimum,maximum,leftChild,rightChild,0,0,canPrune);
            return index;
        }

        private void CollectBoundsCandidates(int nodeIndex,Aabb query,bool canPruneQuery,List<int> candidates)
        {
            var node=_boundsTree[nodeIndex];
            if(canPruneQuery&&node.CanPrune&&Disjoint(node.Minimum,node.Maximum,query))return;
            if(node.Count>0)
            {
                for(var i=0;i<node.Count;i++)candidates.Add(_boundsOrder[node.Start+i]);
                return;
            }
            CollectBoundsCandidates(node.Left,query,canPruneQuery,candidates);
            CollectBoundsCandidates(node.Right,query,canPruneQuery,candidates);
        }

        private static bool CanSafelyPrune(Aabb bounds)
        {
            // Malformed bounds and their ancestors stay on the traversal path;
            // exact per-mesh Intersects remains the final authority.
            if(!bounds.Position.IsFinite()||!bounds.Size.IsFinite()||!bounds.End.IsFinite()
                ||bounds.Size.X<0||bounds.Size.Y<0||bounds.Size.Z<0)return false;
            return true;
        }

        private static bool Disjoint(Vector3 minimum,Vector3 maximum,Aabb query)
        {
            var queryMinimum=query.Position;
            var queryMaximum=query.End;
            // Strict comparisons keep face/edge-touching bounds as candidates,
            // matching an inclusive intersection broad phase.
            return queryMaximum.X<minimum.X||queryMaximum.Y<minimum.Y||queryMaximum.Z<minimum.Z
                ||queryMinimum.X>maximum.X||queryMinimum.Y>maximum.Y||queryMinimum.Z>maximum.Z;
        }

        private static Vector3 ComponentMin(Vector3 left,Vector3 right)=>new(
            Mathf.Min(left.X,right.X),Mathf.Min(left.Y,right.Y),Mathf.Min(left.Z,right.Z));

        private static Vector3 ComponentMax(Vector3 left,Vector3 right)=>new(
            Mathf.Max(left.X,right.X),Mathf.Max(left.Y,right.Y),Mathf.Max(left.Z,right.Z));
    }

    internal static PreparedWorldFaces PrepareWorldFaces(Node3D root)=>new(root);

    private static Face[] TransformFaces(Mesh mesh,Transform3D transform,string owner)
    {
        var raw=mesh.GetFaces();var result=new Face[raw.Length/3];
        for(var i=0;i+2<raw.Length;i+=3)
            result[i/3]=new(transform*raw[i],transform*raw[i+1],transform*raw[i+2],owner);
        return result;
    }

    private sealed class Plane(float depth,string owner)
    {
        public float Depth=depth;
        public string Owner=owner;
        public readonly List<Triangle> Triangles=[];
    }

    private static readonly string[] NonWallParts =
    [
        "_Left_","_Right_","Plinth","Step","Stair","Bench","Shelf","Ledge","Platform","Fence","Gate",
        "Rail","Beam","Post","Canopy","Awning","Rafter","Verge","Gutter","Sill","Downpipe","Splash",
        "Trough","Spout","Towel","Ladder","Woodpile","Path","Sign"
    ];

    public static bool Eligible(string name)
    {
        if(new[]{"Roof","Snow","Window","Door","Foundation","Footing","Chimney","Interior","Rear","Back","SeniSide"}
            .Any(s=>name.Contains(s,StringComparison.Ordinal)))return false;
        // Walls only: a plate screwed to a plinth, step, bench, fence, gate post
        // or free-standing prop reads as a strange platform, not an address.
        if(NonWallParts.Any(s=>name.Contains(s,StringComparison.Ordinal)))return false;
        return name.Contains("_Wall_",StringComparison.Ordinal)||name.Contains("_Body_",StringComparison.Ordinal)
            ||name.Contains("GableFace",StringComparison.Ordinal)||name.Contains("GablePanel",StringComparison.Ordinal)
            ||name.Contains("_Gable_",StringComparison.Ordinal)||name.Contains("BoardedGable",StringComparison.Ordinal)
            ||name=="CoreWallVolume"||name.StartsWith("MosqueHallEast",StringComparison.Ordinal);
    }

    public static bool TryFind(Node3D building,Vector3 door,Vector3 outward,Node3D world,out Vector3 point,out Vector3 mountedOutward,out string owner,out string failure,string? explicitExteriorWall=null,PreparedWorldFaces? preparedWorldFaces=null)
    {
        if(TryFindOnWalls(building,door,outward,world,out point,out mountedOutward,out owner,out failure,explicitExteriorWall,preparedWorldFaces))return true;
        // No façade wall beside this door carries the plate at reading height.
        // Parcel fences, gate posts, plinths and props are deliberately not a
        // fallback (author 2026-10-04): a random rail or ledge reads as a strange
        // platform. The import records SIGN_MOUNT_NOT_FOUND and keeps failing;
        // only a household's own street gate (TryFindOnOwnYardFence, the
        // documented gate-entrance exception) may carry the plate instead.
        failure+="; no façade wall for the plate beside the door (fences and props are not facades)";
        return false;
    }

    private static bool TryFindOnWalls(Node3D building,Vector3 door,Vector3 outward,Node3D world,out Vector3 point,out Vector3 mountedOutward,out string owner,out string failure,string? explicitExteriorWall,PreparedWorldFaces? preparedWorldFaces)
    {
        point=default;mountedOutward=default;owner="";failure="";outward.Y=0;outward=outward.Normalized();
        // The four fallback orientations project the same eligible wall triangles
        // onto different axes. Capture their world-space vertices once for this
        // synchronous search; each orientation still applies its own plane test
        // and keeps the original candidate ordering.
        var preparedWallFaces=CaptureWallFaces(building,explicitExteriorWall);
        // Candidate checks only read this building; this cache dies with the synchronous search.
        Vector3[]? preparedCladdingVertices = null;
        // Seni-door houses face their side entry away from the street: the
        // door-facing planes are narrow and pierced while a blank street wall
        // stands around the corner. Try the door orientation first, then the
        // other three cardinals with a distance penalty — the sightline check
        // below still guarantees the plate reads from the street.
        var tried=new List<string>();
        foreach(var sweep in new[]{outward,-outward,new Vector3(outward.Z,0,-outward.X),new Vector3(-outward.Z,0,outward.X)})
        {
            if(TryFindOnWallsOriented(building,door,sweep,world,out point,out owner,out var orientedFailure,explicitExteriorWall,ref preparedCladdingVertices,
                oriented:sweep!=outward,preparedWorldFaces:preparedWorldFaces,preparedWallFaces:preparedWallFaces))
            {
                mountedOutward=sweep;
                if(sweep!=outward)owner+=" (street-facing wall; seni door faces elsewhere)";
                return true;
            }
            tried.Add($"[{sweep.X:0.0},{sweep.Z:0.0}]: "+orientedFailure);
        }
        failure=string.Join("; ",tried);
        return false;
    }

    private static bool TryFindOnWallsOriented(Node3D building,Vector3 door,Vector3 outward,Node3D world,out Vector3 point,out string owner,out string failure,string? explicitExteriorWall,ref Vector3[]? preparedCladdingVertices,bool oriented=false,PreparedWorldFaces? preparedWorldFaces=null,PreparedWallMeshFaces[]? preparedWallFaces=null)
    {
        point=default;owner="";failure="";outward.Y=0;outward=outward.Normalized();
        var right=new Vector3(outward.Z,0,-outward.X);
        var planes=Planes(building,outward,right,explicitExteriorWall,preparedWallFaces);
        // The plate hangs on the wall segment the door pierces (or its gate),
        // beside the entrance at human reading height: the free rectangle
        // nearest the door axis, target centre 1.8 m above the facade's own
        // ground. No normative height is claimed (B-R28-03).
        var doorAlong=door.Dot(right);
        float? landing = building.HasMeta(ReadingFloorMeta)
            ? building.ToGlobal(building.GetMeta(ReadingFloorMeta).AsVector3()).Y : null;
        var candidates=new List<(float Score,Vector2 Center,Plane Plane)>();
        foreach(var plane in planes)
        {
            var vertices=plane.Triangles.SelectMany(t=>new[]{t.A,t.B,t.C}).ToArray();
            var minX=vertices.Min(p=>p.X)+HalfWidth+.025f;var maxX=vertices.Max(p=>p.X)-HalfWidth-.025f;
            if(minX>maxX)continue;
            // The plate must sit beside the door, not above it: the door
            // pierces this wall segment, so require a full plate width of
            // clearance from the door axis along the facade. When the door
            // axis lies outside this plane's span (side door vs street wall),
            // the whole span is already beside the door.
            var ranges=new List<(float Lo,float Hi)>();
            if(doorAlong<minX||doorAlong>maxX)ranges.Add((minX,maxX));
            else
            {
                var clearance=minX;var doorClear=doorAlong+HalfWidth+.10f;
                if(doorClear>minX&&doorClear<maxX)clearance=doorClear;
                var lo=Math.Max(minX,clearance);var hi=maxX;
                // When the door-side segment cannot fit the plate, the far side
                // (left of the door) is tried as an explicit fallback.
                if(lo<=hi)ranges.Add((lo,hi));
                var farHi=Math.Min(maxX,doorAlong-HalfWidth-.10f);
                if(minX<=farHi)ranges.Add((minX,farHi));
            }
            if(ranges.Count==0)continue;
            var bottom=vertices.Min(p=>p.Y)+HalfHeight+.025f;
            var top=vertices.Max(p=>p.Y)-HalfHeight-.025f;
            var boards=BoardJoints(plane.Owner);
            foreach(var (rangeLo,rangeHi) in ranges)
            foreach(var x in Samples(rangeLo,rangeHi,Math.Clamp(doorAlong,rangeLo,rangeHi),.08f))
            {
                // A raised entrance is read from its real landing; other facades use their own terrain.
                var facadeGround=landing ?? Act1ConnectedWorld.AddressGround(right*x+outward*plane.Depth).Y;
                var minY=Math.Max(bottom,facadeGround+MountLow);
                var maxY=Math.Min(top,facadeGround+MountHigh);
                if(minY>maxY)continue;
                var targetY=Math.Clamp(facadeGround+MountHeight,minY,maxY);
                foreach(var y in Samples(minY,maxY,targetY,.06f))
                {
                    var center=new Vector2(x,y);
                    if(!HasMountSupport(plane.Triangles,center,boards))continue;
                    var orientationPenalty=oriented?4f:0f;
                    // Prefer the legal spot closest to the door axis and closest
                    // to the 1.8 m target; the wall plane itself must be the
                    // door's own plane when possible.
                    var score=(x-doorAlong)*(x-doorAlong)+(y-targetY)*(y-targetY)*1.6f
                        +Math.Abs(plane.Depth-door.Dot(outward))*.12f+orientationPenalty;
                    candidates.Add((score,center,plane));
                }
            }
        }
        if(candidates.Count==0){failure="No exterior facade rectangle with supported fasteners; eligible planes="+planes.Count;return false;}
        // Include sibling porch meshes and nearby buildings, not just eligible
        // wall owners. Bound the mesh read once, before testing candidates.
        var bounds=Bounds(candidates.Select(c=>right*c.Center.X+Vector3.Up*c.Center.Y+outward*c.Plane.Depth)).Grow(4.2f);
        var faces=VisibleFaces(world,bounds,preparedWorldFaces);
        var refusals=new Dictionary<string,int>(StringComparer.Ordinal);
        void Refused(string reason){refusals[reason]=refusals.GetValueOrDefault(reason)+1;}
        foreach(var candidate in candidates.OrderBy(c=>c.Score).ThenBy(c=>c.Plane.Owner,StringComparer.Ordinal))
        {
            var coverage=Cover(candidate.Plane.Triangles,candidate.Center,BoardJoints(candidate.Plane.Owner));
            if(!coverage.Supported){Refused(coverage.Reason+" at "+candidate.Plane.Owner);continue;}
            var p=right*candidate.Center.X+Vector3.Up*candidate.Center.Y+outward*(candidate.Plane.Depth+MountOffset);
            preparedCladdingVertices ??= CaptureVisibleBuildingVertices(building);
            var mounted=ProudOfOwnCladding(preparedCladdingVertices,p,outward,right);
            if(mounted.Dot(outward)-candidate.Plane.Depth>MaxCladdingProud
                &&!TimberFastenersSupported(building,mounted,outward,right))continue;
            // Check from the finished mount, not from behind its own cladding.
            if(Occluder(faces,mounted,outward,right) is { } occluder){Refused("Exterior view blocked by "+occluder);continue;}
            point=mounted;owner=candidate.Plane.Owner;return true;
        }
        failure=string.Join("; ",refusals.OrderByDescending(r=>r.Value).Take(3).Select(r=>r.Key+" ("+r.Value+" candidates)"));
        return false;
    }

    internal static Coverage Inspect(Node3D building,Vector3 point,Vector3 outward,Node3D world,string? explicitExteriorWall=null,PreparedWorldFaces? preparedWorldFaces=null)
    {
        outward=outward.Normalized();var right=new Vector3(outward.Z,0,-outward.X);
        if(explicitExteriorWall is null&&building.HasMeta("addressSignMountOwner")
            &&building.GetMeta("addressSignMountOwner").AsString() is { } mountOwner&&mountOwner.EndsWith(FenceMountSuffix,StringComparison.Ordinal))
            return InspectOwnMember(world,mountOwner[..^FenceMountSuffix.Length],point,outward,right,preparedWorldFaces);
        var center=new Vector2(point.Dot(right),point.Y);
        foreach(var plane in Planes(building,outward,right,explicitExteriorWall).Where(p=>point.Dot(outward)-p.Depth is >=.001f and <=.321f)
            .OrderByDescending(p=>p.Depth))
        {
            var covered=Cover(plane.Triangles,center,BoardJoints(plane.Owner));
            if(!covered.Supported)continue;
            var timber=point.Dot(outward)-plane.Depth>.09f;
            if(timber&&!TimberFastenersSupported(building,point,outward,right))continue;
            var obstruction=Occluder(VisibleFaces(world,new Aabb(point-Vector3.One*4.2f,Vector3.One*8.4f),preparedWorldFaces),point,outward,right);
            return new(obstruction is null,covered.MissingArea,plane.Owner,obstruction is null?"complete facade and exterior sightline":"occluded by "+obstruction,timber,point.Dot(outward)-plane.Depth);
        }
        return new(false,4*HalfWidth*HalfHeight,"","full rim and rivets lack an eligible facade");
    }

    internal static bool StructuralTimber(string name)=>name.Contains("_Street_Log",StringComparison.Ordinal)
        ||name.Contains("_Street_Portal",StringComparison.Ordinal)&&name.Contains("_Jamb",StringComparison.Ordinal);

    /// <summary>VIS-020, identification step. Names the geometry that actually
    /// covers a view from a point looking along a direction, largest first: owner
    /// path, class, world size, distance, screen fraction, the sign of its own
    /// face normal against the view ray (negative = the face the camera is
    /// looking at is the authored front; positive = we are looking at its back)
    /// and whether its material draws both sides. A dominating dark plane can
    /// therefore be tied to a node before anything is changed, instead of being
    /// guessed from a frame. Read-only, allocates nothing per frame and touches no
    /// geometry; it walks one bounded neighbourhood, so call it from a capture
    /// point, not every tick.</summary>
    internal static string DominantSurfaces(Node3D world,Vector3 from,Vector3 direction,float fovDegrees,
        int viewportWidth,int viewportHeight,float radius=12f,int top=8)
    {
        var forward=direction.Normalized();
        if(!forward.IsFinite()||viewportWidth<1||viewportHeight<1||radius<=0f)return "[]";
        var up=Vector3.Up.Cross(forward);
        up=up.LengthSquared()<1e-6f?Vector3.Right:up.Normalized();
        var right=up.Cross(forward).Normalized();
        var tanV=(float)Math.Tan(Mathf.DegToRad(fovDegrees)*.5f);
        var tanH=tanV*viewportWidth/Math.Max(viewportHeight,1);
        var box=new Aabb(from-Vector3.One*radius,Vector3.One*radius*2f);
        var rows=new Dictionary<string,(double Fraction,int Triangles,int BackFacing,int CullOff,Vector3 Size,float Distance,string Node)>();
        foreach(var face in VisibleFaces(world,box))
        {
            var points=new[]{face.A,face.B,face.C};
            var screen=new Vector2[3];var near=false;
            for(var i=0;i<3;i++)
            {
                var d=points[i]-from;
                var z=d.Dot(forward);
                if(z<.05f){near=true;break;}
                screen[i]=new Vector2(d.Dot(right)/(z*tanH)*.5f*viewportWidth,d.Dot(up)/(z*tanV)*.5f*viewportHeight);
            }
            if(near)continue;
            var area=Math.Abs(Cross(screen[1]-screen[0],screen[2]-screen[0]))*.5;
            if(area<=1.0)continue;
            var centre=(face.A+face.B+face.C)/3f;
            var normal=(face.B-face.A).Cross(face.C-face.A);
            if(normal.LengthSquared()<1e-12f)continue;
            var signed=normal.Dot(centre-from);
            var owner=face.Owner;
            var node=world.GetNodeOrNull<MeshInstance3D>(owner);
            if(node is null)continue;
            var bounds=node.GlobalTransform*node.GetAabb();
            var cull=node.GetActiveMaterial(0) is StandardMaterial3D standard
                &&standard.CullMode==BaseMaterial3D.CullModeEnum.Disabled;
            if(!rows.TryGetValue(owner,out var row))
                row=(0,0,0,0,bounds.Size,(centre-from).Length(),node.Name.ToString());
            rows[owner]=(row.Fraction+area/(viewportWidth*(double)viewportHeight),row.Triangles+1,
                row.BackFacing+(signed>0?1:0),row.CullOff+(cull?1:0),row.Size,row.Distance,row.Node);
        }
        return "["+string.Join(",",rows.OrderByDescending(r=>r.Value.Fraction).Take(top).Select(r=>
            "{\"owner\":\""+r.Key.Replace("\\","\\\\").Replace("\"","\\\"")+"\",\"node\":\""+r.Value.Node
            +"\",\"screenFraction\":"+r.Value.Fraction.ToString("0.0000",System.Globalization.CultureInfo.InvariantCulture)
            +",\"triangles\":"+r.Value.Triangles+",\"backFacingTriangles\":"+r.Value.BackFacing
            +",\"cullDisabledTriangles\":"+r.Value.CullOff
            +",\"worldSizeMetres\":["+r.Value.Size.X.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)
            +","+r.Value.Size.Y.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)
            +","+r.Value.Size.Z.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+"]"
            +",\"distanceMetres\":"+r.Value.Distance.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+"}"))+"]";
    }

    // A rigid sign bridges the grooves of a log wall, but every rivet must
    // actually meet timber. The complete backing wall still owns the outline
    // and opening checks; window trim, snow and loose props cannot support it.
    private static bool TimberFastenersSupported(Node3D building,Vector3 point,Vector3 outward,Vector3 right)
    {
        var faces=Descendants(building).OfType<MeshInstance3D>()
            .Where(m=>m.Mesh is not null&&m.IsVisibleInTree()&&StructuralTimber(m.Name.ToString()))
            .SelectMany(m=>m.Mesh!.GetFaces().Select(p=>m.ToGlobal(p))).ToArray();
        foreach(var fastener in FastenerPoints(new(point.Dot(right),point.Y)))
        {
            var origin=right*fastener.X+Vector3.Up*fastener.Y+outward*point.Dot(outward);
            var supported=false;
            for(var i=0;i+2<faces.Length;i+=3)
            {
                var hit=Geometry3D.RayIntersectsTriangle(origin,-outward,faces[i],faces[i+1],faces[i+2]);
                if(hit.VariantType==Variant.Type.Nil||origin.DistanceTo(hit.AsVector3())>.09f)continue;
                supported=true;break;
            }
            if(!supported)return false;
        }
        return true;
    }

    // Thin construction joints between vertical gable boards may sit behind a
    // rigid metal plate, including where a joint crosses the rim. Four fasteners
    // require solid wood. Material on both sides distinguishes a construction
    // joint from a missing exterior edge. Larger openings remain rejected.
    private static bool BoardJoints(string owner)=>owner.Contains("BoardedGable",StringComparison.Ordinal);
    private static readonly Vector2[] Fasteners = FastenerPoints(Vector2.Zero).ToArray();
    private static readonly Vector2[] Perimeter = RequiredMountPoints(Vector2.Zero).ToArray();

    private static bool HasMountSupport(IReadOnlyList<Triangle> triangles, Vector2 center, bool boards)
    {
        foreach (var offset in boards ? Fasteners : Perimeter)
        {
            var point = center + offset;
            var i = 0;
            while (i < triangles.Count && !Contains(triangles[i], point)) i++;
            if (i == triangles.Count) return false;
        }
        return true;
    }

    internal static Coverage Cover(IReadOnlyList<Triangle> triangles,Vector2 center,bool allowBoardJoints=false)
    {
        if(!HasMountSupport(triangles,center,allowBoardJoints))return new(false,0,"","unsupported boundary or fastener");
        var rect=Rectangle(center,HalfWidth,HalfHeight);
        var remaining=new List<List<Vector2>>{rect};
        foreach(var triangle in triangles)
        {
            var clip=new[]{triangle.A,triangle.B,triangle.C};
            if(Math.Abs(Cross(clip[1]-clip[0],clip[2]-clip[0]))<.0000001f)continue;
            if(Cross(clip[1]-clip[0],clip[2]-clip[0])<0)Array.Reverse(clip);
            var next=new List<List<Vector2>>();
            foreach(var polygon in remaining)Subtract(polygon,clip,next);
            remaining=next;
            if(remaining.Count==0)return new(true,0,"","fully covered");
        }
        var area=remaining.Sum(Area);
        var acceptable=remaining.All(p=>Area(p)<.000001 || allowBoardJoints&&IsNarrowBoardJoint(triangles,p));
        return new(acceptable,area,"",acceptable?"narrow vertical board joints only":"uncovered facade opening");
    }
    private static bool IsNarrowBoardJoint(IReadOnlyList<Triangle> triangles,List<Vector2> missing)
    {
        var min=missing.Min(p=>p.X);var max=missing.Max(p=>p.X);
        if(max-min>.012f)return false;
        // A joint crossing the rim is normal construction. An overhang beyond
        // the end of the last board has no material on its outside and fails.
        foreach(var y in new[]{missing.Min(p=>p.Y),missing.Max(p=>p.Y),(missing.Min(p=>p.Y)+missing.Max(p=>p.Y))*.5f})
            if(!triangles.Any(t=>Contains(t,new(min-.015f,y)))||!triangles.Any(t=>Contains(t,new(max+.015f,y))))return false;
        return true;
    }
    private static IEnumerable<Vector2> FastenerPoints(Vector2 center)
    {
        foreach(var x in new[]{-RivetX,RivetX})foreach(var y in new[]{-RivetY,RivetY})yield return center+new Vector2(x,y);
    }
    internal static IEnumerable<Vector2> RequiredMountPoints(Vector2 center)
    {
        // All corners and a dense perimeter expose overhang; exact subtraction
        // below is what detects holes between these points.
        for(var i=0;i<=12;i++){var x=-HalfWidth+2*HalfWidth*i/12;yield return center+new Vector2(x,-HalfHeight);yield return center+new Vector2(x,HalfHeight);}
        for(var i=1;i<6;i++){var y=-HalfHeight+2*HalfHeight*i/6;yield return center+new Vector2(-HalfWidth,y);yield return center+new Vector2(HalfWidth,y);}
        foreach(var x in new[]{-RivetX,RivetX})foreach(var y in new[]{-RivetY,RivetY})yield return center+new Vector2(x,y);
    }
    private static PreparedWallMeshFaces[] CaptureWallFaces(Node3D building,string? explicitExteriorWall)
    {
        if(explicitExteriorWall is not null&&!VerifiedExplicitWall(explicitExteriorWall))
            throw new ArgumentException("Unverified explicit exterior facade: "+explicitExteriorWall);
        var faces=new List<PreparedWallMeshFaces>();
        foreach(var mesh in Descendants(building).OfType<MeshInstance3D>().Where(m=>m.IsVisibleInTree()&&m.Mesh is not null
            &&(explicitExteriorWall is null?Eligible(m.Name.ToString()):m.Name==explicitExteriorWall)))
        {
            var raw=mesh.Mesh!.GetFaces();var transform=mesh.GlobalTransform;var vertices=new Vector3[raw.Length-raw.Length%3];
            for(var i=0;i<vertices.Length;i++)vertices[i]=transform*raw[i];
            faces.Add(new(vertices,mesh.GetPath().ToString()));
        }
        return faces.ToArray();
    }

    private static List<Plane> Planes(Node3D building,Vector3 outward,Vector3 right,string? explicitExteriorWall=null,PreparedWallMeshFaces[]? preparedWallFaces=null)
    {
        // The first two names are exterior walls in author_rural_dwelling; Pier1Skin is the
        // outer skin of the civic square's hollow front walls and Walls the solid shells of
        // the office and post. None is an interior room divider.
        // Explicit selection still checks actual faces,
        // openings, fasteners and every foreground obstruction. Default policy
        // and the reading-height band are unchanged.
        if(explicitExteriorWall is not null && !VerifiedExplicitWall(explicitExteriorWall))
            throw new ArgumentException("Unverified explicit exterior facade: "+explicitExteriorWall);
        var planes=new List<Plane>();
        if(preparedWallFaces is not null)
        {
            foreach(var prepared in preparedWallFaces)
            for(var i=0;i+2<prepared.Vertices.Length;i+=3)
            {
                var a=prepared.Vertices[i];var b=prepared.Vertices[i+1];var c=prepared.Vertices[i+2];var owner=prepared.Owner;
                if(Math.Abs((b-a).Cross(c-a).Normalized().Dot(outward))<.999f)continue;
                var depth=a.Dot(outward);var plane=planes.FirstOrDefault(p=>Math.Abs(p.Depth-depth)<.006f&&p.Owner==owner);
                if(plane is null){plane=new(depth,owner);planes.Add(plane);}
                plane.Triangles.Add(new(new(a.Dot(right),a.Y),new(b.Dot(right),b.Y),new(c.Dot(right),c.Y)));
            }
        }
        else
        {
            foreach(var mesh in Descendants(building).OfType<MeshInstance3D>().Where(m=>m.IsVisibleInTree()&&m.Mesh is not null
                &&(explicitExteriorWall is null?Eligible(m.Name.ToString()):m.Name==explicitExteriorWall)))
            {
                var owner=mesh.GetPath().ToString();var faces=mesh.Mesh!.GetFaces();
                for(var i=0;i+2<faces.Length;i+=3)
                {
                    var a=mesh.GlobalTransform*faces[i];var b=mesh.GlobalTransform*faces[i+1];var c=mesh.GlobalTransform*faces[i+2];
                    if(Math.Abs((b-a).Cross(c-a).Normalized().Dot(outward))<.999f)continue;
                    var depth=a.Dot(outward);var plane=planes.FirstOrDefault(p=>Math.Abs(p.Depth-depth)<.006f&&p.Owner==owner);
                    if(plane is null){plane=new(depth,owner);planes.Add(plane);}
                    plane.Triangles.Add(new(new(a.Dot(right),a.Y),new(b.Dot(right),b.Y),new(c.Dot(right),c.Y)));
                }
            }
        }
        return planes.GroupBy(p=>p.Owner,StringComparer.Ordinal).Select(g=>g.OrderByDescending(p=>p.Depth).First()).ToList();
    }
    // Explicit surface policy. The civic square generates exterior "Pier<n>Skin"
    // walls; MosqueHallEastLeft is the authored, sightline-cleared qibla-yawed wall.
    private static bool VerifiedExplicitWall(string name)
    {
        if(name is "DwellingFacade_Right_Wall_LOD0" or "DwellingFacade_SeniOuter_Wall_LOD0" or "MosqueHallEastLeft" or "MosqueOfficeConnectionNorth" or "Pier1Skin" or "Walls")return true;
        if(!name.StartsWith("Pier",StringComparison.Ordinal)||!name.EndsWith("Skin",StringComparison.Ordinal))return false;
        var digits=name.AsSpan(4,name.Length-8);
        if(digits.Length==0)return false;
        foreach(var c in digits)if(c<'0'||c>'9')return false;
        return true;
    }
    /// <summary>A yard whose street gate is the entrance carries its plate on that gate's own
    /// posts and rails, where a passer-by in the street can read it. Only members of this
    /// household are considered, never a neighbour's fence, and the complete rectangle must
    /// lie on one solid member's own street-facing face at reading height.</summary>
    internal static bool TryFindOnOwnYardFence(Node3D building,Vector3 gate,Vector3 outward,Node3D world,out Vector3 point,out string owner,out string failure,PreparedWorldFaces? preparedWorldFaces=null)
    {
        point=default;owner="";failure="";outward.Y=0;outward=outward.Normalized();
        var right=new Vector3(outward.Z,0,-outward.X);
        var pickets=new List<(MeshInstance3D Mesh,string Owner)>();
        foreach(var mesh in Descendants(building).OfType<MeshInstance3D>().Where(m=>m.Mesh is not null&&m.IsVisibleInTree()))
        {
            var name=mesh.Name.ToString();
            if(!(name.Contains("Fence",StringComparison.Ordinal)||name.Contains("Gate",StringComparison.Ordinal)
                ||name.Contains("Post",StringComparison.Ordinal)||name.Contains("Rail",StringComparison.Ordinal)))continue;
            if(name.Contains("Glass",StringComparison.Ordinal)||name.Contains("Leaf",StringComparison.Ordinal))continue;
            pickets.Add((mesh,mesh.GetPath().ToString()));
        }
        if(pickets.Count==0){failure="no own fence, gate or post meshes";return false;}
        var rails=new List<(MeshInstance3D Mesh,Face[] Faces,string Owner)>();
        foreach(var (mesh,path) in pickets)
        {
            var name=mesh.Name.ToString();
            // Solid members only: rails, posts, gate frames. Picket slats and
            // snow caps never carry the plate.
            var solid=name.Contains("Rail",StringComparison.Ordinal)||name.Contains("Post",StringComparison.Ordinal)
                ||name.Contains("Gate",StringComparison.Ordinal)||name.Contains("Frame",StringComparison.Ordinal)
                ||name.Contains("Beam",StringComparison.Ordinal);
            if(!solid)continue;
            var raw=mesh.Mesh!.GetFaces();var faces=new List<Face>();
            for(var i=0;i+2<raw.Length;i+=3)
            {
                var a=mesh.GlobalTransform*raw[i];var b=mesh.GlobalTransform*raw[i+1];var c=mesh.GlobalTransform*raw[i+2];
                // Near-vertical member faces only (|ny| below ~0.35): a sloped
                // rail is not a plate board.
                if(Math.Abs((b-a).Cross(c-a).Normalized().Dot(outward))<.94f)continue;
                faces.Add(new(a,b,c,path));
            }
            if(faces.Count>0)rails.Add((mesh,faces.ToArray(),path));
        }
        if(rails.Count==0){failure="own fence members have no street-facing solid planes";return false;}
        var candidates=new List<(float Score,Vector3 Point,string Owner)>();
        foreach(var (_,faces,path) in rails)
        {
            // The plate belongs on the member's street-facing face, not on its
            // back: pick the frontmost drawn plane of this solid member.
            var depth=faces.Select(f=>new[]{f.A,f.B,f.C}.Average(p=>p.Dot(outward))).Max();
            var along=faces.SelectMany(f=>new[]{f.A,f.B,f.C}).ToArray();
            var minA=along.Min(p=>p.Dot(right));var maxA=along.Max(p=>p.Dot(right));
            var minY=along.Min(p=>p.Y);var maxY=along.Max(p=>p.Y);
            var groundY=Act1ConnectedWorld.AddressGround(new Vector3((minA+maxA)*.5f*right.X,0,(minA+maxA)*.5f*right.Z)+outward*depth).Y;
            // The gate board is read from the street: keep it in the same
            // human band as the façade plate (never a fence-top shelf).
            var wantY=Math.Max(minY+.25f,groundY+1.45f);
            if(wantY+HalfHeight>Math.Min(maxY,groundY+MountHigh))continue;
            var memberTriangles=MemberTriangles(faces,outward,right,depth);
            foreach(var t in new[]{.2f,.35f,.5f,.65f,.8f})
            {
                var a=minA+(maxA-minA)*t;
                // A gate plate must lie wholly on the member's own face: no overhang past a post.
                if(!Cover(memberTriangles,new(a,wantY)).Supported)continue;
                var p=right*a+Vector3.Up*wantY+outward*(depth+MountOffset);
                var toGate=new Vector2(p.X-gate.X,p.Z-gate.Z).Length();
                if(toGate>9f)continue;
                candidates.Add((toGate,p,path));
            }
        }
        if(candidates.Count==0){failure="no own gate/rail rectangle at reading height";return false;}
        var bounds=Bounds(candidates.Select(c=>c.Point)).Grow(4.2f);
        var faces2=VisibleFaces(world,bounds,preparedWorldFaces);
        var refusals=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var candidate in candidates.OrderBy(c=>c.Score))
        {
            if(Occluder(faces2,candidate.Point,outward,right) is { } occluder)
            {
                refusals[occluder]=refusals.GetValueOrDefault(occluder)+1;continue;
            }
            point=candidate.Point;owner=candidate.Owner+FenceMountSuffix;return true;
        }
        failure="own gate candidates occluded: "+string.Join("; ",refusals.OrderByDescending(r=>r.Value).Take(2).Select(r=>r.Key+" ("+r.Value+")"));
        return false;
    }
    private static List<Triangle> MemberTriangles(IEnumerable<Face> faces,Vector3 outward,Vector3 right,float depth)
    {
        var result=new List<Triangle>();
        foreach(var f in faces)
        {
            if(Math.Abs(new[]{f.A,f.B,f.C}.Average(p=>p.Dot(outward))-depth)>.006f)continue;
            result.Add(new(new(f.A.Dot(right),f.A.Y),new(f.B.Dot(right),f.B.Y),new(f.C.Dot(right),f.C.Y)));
        }
        return result;
    }

    /// <summary>Verifies a plate recorded as mounted on a household's own gate or fence member:
    /// the plate rectangle must lie wholly on that member's street-facing plane, 1 mm to 9 cm proud,
    /// with a clear exterior sightline.</summary>
    private static Coverage InspectOwnMember(Node3D world,string ownerPath,Vector3 point,Vector3 outward,Vector3 right,PreparedWorldFaces? preparedWorldFaces)
    {
        if(world.GetNodeOrNull<MeshInstance3D>(ownerPath) is not { Mesh: not null } mesh)
            return new(false,4*HalfWidth*HalfHeight,ownerPath,"recorded fence member is missing");
        var raw=mesh.Mesh.GetFaces();var faces=new List<Face>();
        for(var i=0;i+2<raw.Length;i+=3)
        {
            var a=mesh.GlobalTransform*raw[i];var b=mesh.GlobalTransform*raw[i+1];var c=mesh.GlobalTransform*raw[i+2];
            if(Math.Abs((b-a).Cross(c-a).Normalized().Dot(outward))<.9f)continue;
            faces.Add(new(a,b,c,ownerPath));
        }
        var center=new Vector2(point.Dot(right),point.Y);
        foreach(var depth in faces.Select(f=>new[]{f.A,f.B,f.C}.Average(p=>p.Dot(outward))).Distinct().OrderByDescending(d=>d))
        {
            var gap=point.Dot(outward)-depth;
            if(gap is <.001f or >.09f)continue;
            var covered=Cover(MemberTriangles(faces,outward,right,depth),center);
            if(!covered.Supported)continue;
            var obstruction=Occluder(VisibleFaces(world,new Aabb(point-Vector3.One*4.2f,Vector3.One*8.4f),preparedWorldFaces),point,outward,right);
            return new(obstruction is null,covered.MissingArea,ownerPath,obstruction is null?"complete gate member and exterior sightline":"occluded by "+obstruction);
        }
        return new(false,4*HalfWidth*HalfHeight,ownerPath,"plate is not wholly on the recorded fence member");
    }

    private static Vector3[] CaptureVisibleBuildingVertices(Node3D building)
    {
        var vertices=new List<Vector3>();
        foreach(var mesh in Descendants(building).OfType<MeshInstance3D>().Where(m=>m.Mesh is not null&&m.IsVisibleInTree()))
        {
            if(mesh.GetParent() is AddressSignVisualComponent)continue;
            var raw=mesh.Mesh!.GetFaces();var transform=mesh.GlobalTransform;
            for(var i=0;i+2<raw.Length;i+=3)
            {
                vertices.Add(transform*raw[i]);
                vertices.Add(transform*raw[i+1]);
                vertices.Add(transform*raw[i+2]);
            }
        }
        return vertices.ToArray();
    }

    /// <summary>The house's own cladding in front of the wall plane (hewn log
    /// courses, casings) is presentation geometry the occluder ignores; a plate
    /// on the plane behind it would be buried. Move the plate onto the
    /// frontmost near-vertical cladding face, by at most MaxCladdingProud, that
    /// overlaps its rectangle; sloped roofs, snow and canopies never carry it.</summary>
    private static Vector3 ProudOfOwnCladding(Vector3[] vertices,Vector3 point,Vector3 outward,Vector3 right)
    {
        var depth=point.Dot(outward)-MountOffset;var front=depth;var cx=point.Dot(right);
        for(var i=0;i+2<vertices.Length;i+=3)
        {
            var a=vertices[i];var b=vertices[i+1];var c=vertices[i+2];
            var hi=Math.Max(a.Dot(outward),Math.Max(b.Dot(outward),c.Dot(outward)));
            if(hi<=front+.002f)continue;
            if(Math.Max(a.Y,Math.Max(b.Y,c.Y))<point.Y-HalfHeight||Math.Min(a.Y,Math.Min(b.Y,c.Y))>point.Y+HalfHeight)continue;
            // Only near-vertical faces (|n·outward| >= .94, |ny| below
            // ~0.35) may carry the plate forward: a sloped roof verge, snow
            // lip or canopy crossing the rectangle is not cladding, and
            // following it would put the plate on a roof edge.
            var normal=(b-a).Cross(c-a);
            if(normal.LengthSquared()<.0000001f||Math.Abs(normal.Normalized().Dot(outward))<.94f)continue;
            var ar=a.Dot(right);var br=b.Dot(right);var cr=c.Dot(right);
            if(Math.Max(ar,Math.Max(br,cr))<cx-HalfWidth||Math.Min(ar,Math.Min(br,cr))>cx+HalfWidth)continue;
            // A diagonal verge's bounds can overlap the plate while its
            // actual triangle stays above it. Only the clipped surface
            // beneath the plate may push it away from the wall.
            var overlap=ClipDepth([a,b,c],right,cx-HalfWidth,true);
            overlap=ClipDepth(overlap,right,cx+HalfWidth,false);
            overlap=ClipDepth(overlap,Vector3.Up,point.Y-HalfHeight,true);
            overlap=ClipDepth(overlap,Vector3.Up,point.Y+HalfHeight,false);
            if(Area(overlap.Select(p=>new Vector2(p.Dot(right),p.Y)).ToList())<.00001)continue;
            hi=overlap.Max(p=>p.Dot(outward));
            if(hi<=front+.002f||hi>depth+MaxCladdingProud)continue;
            front=hi;
        }
        return front>depth?point+outward*(front-depth):point;
    }

    private static Face[] VisibleFaces(Node3D root,Aabb bounds,PreparedWorldFaces? preparedWorldFaces=null)
    {
        if(preparedWorldFaces is not null)return preparedWorldFaces.VisibleFaces(bounds);
        var result=new List<Face>();
        foreach(var mesh in Descendants(root).OfType<MeshInstance3D>().Where(m=>m.Mesh is not null&&m.IsVisibleInTree()))
        {
            if(mesh.GetParent() is AddressSignVisualComponent)continue;
            // Walk-through presentation foliage (no collision owner) must not
            // veto a plate the player can actually stand in front of and read.
            // Solid occluders — walls, posts, annexes, rooted stems — stay.
            // Interior dressing is likewise invisible to the street prism.
            if(IsWalkThroughFoliage(mesh)||IsInteriorDressing(mesh))continue;
            var aabb=mesh.Mesh!.GetAabb();
            var worldBounds=Bounds(Enumerable.Range(0,8).Select(i=>mesh.GlobalTransform*aabb.GetEndpoint(i)));
            if(!worldBounds.Intersects(bounds))continue;
            var faces=mesh.Mesh.GetFaces();var owner=mesh.GetPath().ToString();
            for(var i=0;i+2<faces.Length;i+=3)result.Add(new(mesh.GlobalTransform*faces[i],mesh.GlobalTransform*faces[i+1],mesh.GlobalTransform*faces[i+2],owner));
        }
        return result.ToArray();
    }
    private static bool IsWalkThroughFoliage(MeshInstance3D mesh)
    {
        for(var node=(Node?)mesh;node is not null;node=node.GetParent())
        {
            if(node.HasMeta(PresentationOnlyKey)||node.HasMeta(PresentationOnlyInstanceKey)||node.HasMeta(VisualOnlyKey))return true;
            if(node is StaticBody3D||node is CollisionShape3D||node is CollisionObject3D)return false;
            var name=node.Name.ToString();
            if(name.Contains("PlantedFoliage",StringComparison.Ordinal)||name.Contains("Foliage",StringComparison.Ordinal)
                ||name.Contains("Thicket",StringComparison.Ordinal)||name.Contains("Undergrowth",StringComparison.Ordinal))return true;
        }
        return false;
    }
    // Interior dressing (ceilings, room volumes, furniture shells) is never a
    // legitimate street occluder: the sight prism starts outside the house and
    // only the exterior envelope may block it. A ceiling slab above the plate
    // height band is already skipped by the Y check; anything flagged here is
    // a room volume the prism should not see at all.
    private static bool IsInteriorDressing(MeshInstance3D mesh)
    {
        for(var node=(Node?)mesh;node is not null;node=node.GetParent())
        {
            if(node.HasMeta(InteriorZoneKey)||node.HasMeta(InteriorRoomKey)||node.HasMeta(RoomVolumeKey))return true;
            var name=node.Name.ToString();
            if(name is "Ceiling" or "Visible"||name.Contains("Interior",StringComparison.Ordinal)
                ||name.Contains("RoomVolume",StringComparison.Ordinal)||name.Contains("house_old_pc",StringComparison.Ordinal)
                ||name.Contains("babay-abi-house",StringComparison.Ordinal))return true;
        }
        return mesh.Name.ToString() is "Ceiling" or "Visible";
    }
    private static string? Occluder(IEnumerable<Face> faces,Vector3 point,Vector3 outward,Vector3 right)
    {
        var depth=point.Dot(outward);var cx=point.Dot(right);
        foreach(var face in faces)
        {
            if(Math.Max(face.A.Y,Math.Max(face.B.Y,face.C.Y))<point.Y-HalfHeight || Math.Min(face.A.Y,Math.Min(face.B.Y,face.C.Y))>point.Y+HalfHeight)continue;
            var ar=face.A.Dot(right);var br=face.B.Dot(right);var cr=face.C.Dot(right);
            if(Math.Max(ar,Math.Max(br,cr))<cx-HalfWidth||Math.Min(ar,Math.Min(br,cr))>cx+HalfWidth)continue;
            var ad=face.A.Dot(outward);var bd=face.B.Dot(outward);var cd=face.C.Dot(outward);
            if(Math.Max(ad,Math.Max(bd,cd))<depth+.035f||Math.Min(ad,Math.Min(bd,cd))>depth+4)continue;
            // Clip in depth before projection: a sloped canopy or a post can
            // cross the sight prism even when none of its vertices is inside.
            var polygon=new List<Vector3>{face.A,face.B,face.C};
            polygon=ClipDepth(polygon,outward,depth+.035f,true);
            polygon=ClipDepth(polygon,outward,depth+4.0f,false);
            if(polygon.Count<3)continue;
            var projected=polygon.Select(p=>new Vector2(p.Dot(right)-cx,p.Y-point.Y)).ToList();
            var rect=Rectangle(Vector2.Zero,HalfWidth,HalfHeight);
            for(var i=0;i<4&&projected.Count>0;i++)projected=Clip(projected,rect[i],rect[(i+1)%4],true);
            if(Area(projected)>.00001)return face.Owner;
        }
        return null;
    }
    internal static bool TriangleObstructs(Vector3 a,Vector3 b,Vector3 c,Vector3 point,Vector3 outward)
        =>Occluder([new(a,b,c,"regression surface")],point,outward,new(outward.Z,0,-outward.X)) is not null;
    private static List<Vector3> ClipDepth(List<Vector3> p,Vector3 axis,float depth,bool above)
    {
        var result=new List<Vector3>();if(p.Count==0)return result;
        var previous=p[^1];var pv=(previous.Dot(axis)-depth)*(above?1:-1);
        foreach(var current in p)
        {
            var cv=(current.Dot(axis)-depth)*(above?1:-1);
            if((cv>=0)!=(pv>=0))result.Add(previous.Lerp(current,pv/(pv-cv)));
            if(cv>=0)result.Add(current);previous=current;pv=cv;
        }
        return result;
    }
    private static void Subtract(List<Vector2> polygon,Vector2[] triangle,List<List<Vector2>> result)
    {
        var inside=polygon;
        for(var i=0;i<3&&inside.Count>0;i++)
        {
            var outside=Clip(inside,triangle[i],triangle[(i+1)%3],false);
            if(Area(outside)>.0000001)result.Add(outside);
            inside=Clip(inside,triangle[i],triangle[(i+1)%3],true);
        }
    }
    private static List<Vector2> Clip(List<Vector2> polygon,Vector2 a,Vector2 b,bool inside)
    {
        var result=new List<Vector2>();if(polygon.Count==0)return result;
        var previous=polygon[^1];var pv=Cross(b-a,previous-a)*(inside?1:-1);
        foreach(var current in polygon)
        {
            var cv=Cross(b-a,current-a)*(inside?1:-1);
            if((cv>=0)!=(pv>=0))result.Add(previous.Lerp(current,pv/(pv-cv)));
            if(cv>=0)result.Add(current);previous=current;pv=cv;
        }
        return result;
    }
    private static List<Vector2> Rectangle(Vector2 c,float x,float y)=>[c+new Vector2(-x,-y),c+new Vector2(x,-y),c+new Vector2(x,y),c+new Vector2(-x,y)];
    private static double Area(List<Vector2> p){double a=0;for(var i=0;i<p.Count;i++)a+=(double)p[i].X*p[(i+1)%p.Count].Y-(double)p[(i+1)%p.Count].X*p[i].Y;return Math.Abs(a)*.5;}
    private static Aabb Bounds(IEnumerable<Vector3> points){var a=points.ToArray();var min=a[0];var max=a[0];foreach(var p in a){min=min.Min(p);max=max.Max(p);}return new(min,max-min);}
    private static float[] Samples(float min,float max,float desired,float step){var points=new List<float>{min,max,Math.Clamp(desired,min,max),(min+max)*.5f};for(var x=min+step;x<max;x+=step)points.Add(x);return points.Distinct().ToArray();}
    private static float Cross(Vector2 a,Vector2 b)=>a.X*b.Y-a.Y*b.X;
    private static bool Contains(Triangle t,Vector2 p){var a=Cross(t.B-t.A,p-t.A);var b=Cross(t.C-t.B,p-t.B);var c=Cross(t.A-t.C,p-t.C);return a>=-.00001f&&b>=-.00001f&&c>=-.00001f||a<=.00001f&&b<=.00001f&&c<=.00001f;}
    // HasMeta(string) builds a StringName on every call, and both walks below ask
    // the same key set for every ancestor of every candidate mesh; keeping the
    // keys as StringNames is what the engine's own guidance recommends for
    // repeatedly used names.
    private static readonly StringName PresentationOnlyKey=new("presentationOnly");
    private static readonly StringName PresentationOnlyInstanceKey=new("presentationOnlyInstance");
    private static readonly StringName VisualOnlyKey=new("visualOnly");
    private static readonly StringName InteriorZoneKey=new("interiorZone");
    private static readonly StringName InteriorRoomKey=new("interiorRoom");
    private static readonly StringName RoomVolumeKey=new("roomVolume");
    // GetChildren returns an owned native array and this walk visits every
    // descendant, so leaving each array to the finaliser was real churn during the
    // world build. The typed view is iterated while the untyped alias owns the same
    // object and disposes it when the enumerator ends.
    private static IEnumerable<Node> Descendants(Node node)
    {
        var stack = new Stack<Node>();
        for (var i = node.GetChildCount() - 1; i >= 0; i--) stack.Push(node.GetChild(i));
        while (stack.TryPop(out var child))
        {
            yield return child;
            for (var i = child.GetChildCount() - 1; i >= 0; i--) stack.Push(child.GetChild(i));
        }
    }
}
