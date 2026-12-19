using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Urman.Godot;

public sealed record SettlementGraphNode(string Id, SettlementPoint Position);
public sealed record SettlementGraphEdge(string Id, string A, string B, string RoadId, string StreetId, double Length, double Width, string Surface, SettlementTravelMode Modes, bool WinterBlocked, string GateKey);
public sealed record SettlementRoad(string Id, string StreetId, IReadOnlyList<SettlementPoint> Points, double Width, string Surface, SettlementTravelMode Modes, bool WinterBlocked = false, string GateKey = "", IReadOnlyList<string>? PointKeys = null);

/// <summary>One authored plot the car may drive inside. The rectangle has the
 /// same frame as the yard-lot data the fences are built from: <c>HalfX</c>
 /// lies along the lot's side, <c>HalfZ</c> along its street-facing forward
 /// axis (yaw 0 means HalfX along world X, HalfZ along world Z).</summary>
public readonly record struct CarDriveLot(double CentreX, double CentreZ, double YawDegrees, double HalfX, double HalfZ);

/// <summary>An axis-aligned box in world X/Z.</summary>
public readonly record struct CarBox(double MinX, double MinZ, double MaxX, double MaxZ)
{
    public bool Contains(double x, double z) => x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ;
}

/// <summary>Authored settlement drive envelope installed with the car policy
 /// (decision
 /// 2026-10-05: the car may use shoulders, verges and open yards, while the
 /// settlement boundary and the water cuts still refuse). Its permitted
 /// corridor is shared by cars, motorcycles and horse carts; each mode keeps
 /// its own carriageway footprint radius. Only the explicitly listed vehicle
 /// modes may leave that corridor and drive over the actual terrain.
 /// <para><c>VergeWidth</c>: metres beyond the carriageway half-width the car
 /// centre may reach on every car road (shoulder + verge band).</para>
 /// <para><c>Boundary</c>: keep-inside box of the authored settlement envelope
 /// (the forest ring's inner bounds). A null boundary never refuses on bounds.</para>
 /// <para><c>Yards</c>: authored lot rectangles (open part, far bank, the
 /// relocated babai yard) the car may enter; their fences, gates, houses and
 /// props stay the physical hard stops.</para>
 /// <para><c>BlockedAreas</c>: water polygons (gorge west/east, the bridge
 /// mouth between them, the ravine cut) that refuse the car inside them.</para>
 /// Foot travel and combined travel flags keep the carriageway corridor rule.</summary>
public sealed record CarTravelPolicy(double VergeWidth, CarBox? Boundary, IReadOnlyList<CarDriveLot> Yards, IReadOnlyList<IReadOnlyList<SettlementPoint>> BlockedAreas)
{
    public SettlementTravelMode OpenTerrainModes { get; init; }
}

/// <summary>One imported graph for the notebook, access audit and travel policy.
 /// It never teleports the player, changes terrain, or draws a quest route.</summary>
public sealed class SettlementRoadGraph
{
    private readonly Dictionary<string, SettlementRoad> _roads = new(StringComparer.Ordinal);
    private Dictionary<string, SettlementGraphNode> _nodes = new(StringComparer.Ordinal);
    private Dictionary<string, SettlementGraphEdge> _edges = new(StringComparer.Ordinal);
    // Reachability topology is immutable between RebuildCore calls. Keep an
    // ordered edge table plus per-node edge indices so each access query does
    // not reconstruct its own dictionary of neighbor lists.
    private SettlementGraphEdge[]? _reachabilityEdges;
    private Dictionary<string,int[]>? _reachabilityAdjacency;
    // Outside map-scale coordinates use the unpruned calculation.
    private static bool WithinProjectionBounds(SettlementPoint p) =>
        Math.Abs(p.X) < 1e6 && Math.Abs(p.Z) < 1e6;
    private readonly record struct VehicleSegment(SettlementGraphEdge Edge, SettlementPoint A, SettlementPoint B)
    {
        public bool Cullable { get; } = WithinProjectionBounds(A) && WithinProjectionBounds(B);
    }
    private VehicleSegment[]? _vehicleNearestEdges;
    private readonly HashSet<string> _blockedRoads = new(StringComparer.Ordinal);
    // Authored vehicle drive envelope (see CarTravelPolicy). Written only by
    // SetCarTravelPolicy; the yard cell index and blocked boxes are built there
    // once, so a per-tick CanTraverse is a plain bucket lookup and a short
    // rectangle/polygon test with no allocation.
    private CarTravelPolicy? _carPolicy;
    private Dictionary<long,List<int>>? _carYardCells;
    private (double MinX,double MinZ,double MaxX,double MaxZ)[] _carBlockedBounds=Array.Empty<(double MinX,double MinZ,double MaxX,double MaxZ)>();
    private const double CarYardCellSize=4;
    private bool _measureRebuild = Environment.GetEnvironmentVariable("URMAN_ADDRESS_GRAPH_PERF") == "1";
    // Cell-index storage is bounded so a pathological import cannot allocate an
    // unbounded bucket table. A segment that would overrun the budget is not
    // dropped: it is compared against every other segment in the candidate loop
    // below, exactly like the former whole-build fallback but only for that
    // segment. The candidate set therefore only grows, and the narrow phase and
    // its pair order are unchanged.
    private const long MaximumIndexMemberships = 65_536;
    // Reused per segment by the topology phase; rebuilt from scratch by every
    // publication, so no state can leak between rebuilds.
    private readonly List<Cut> cutScratch = new();
    private readonly HashSet<string> cutNodeScratch = new(StringComparer.Ordinal);
    // Total order for Cut, reproducing the former
    // OrderBy(T).ThenBy(Key, Ordinal) exactly: parameter, then the same ordinal
    // key comparison, then insertion position. The last term is what keeps the
    // unstable in-place sort equal to the stable pipeline when a segment holds
    // two cuts with the same parameter and the same junction key.
    private static readonly Comparison<Cut> CutOrder = static (a,b) =>
    {
        var byT=a.T.CompareTo(b.T);
        if(byT!=0)return byT;
        var byKey=string.CompareOrdinal(a.Key,b.Key);
        return byKey!=0?byKey:a.Order.CompareTo(b.Order);
    };
    // The grouping phase consumed segments.SelectMany(s=>s.Cuts).OrderBy(c=>c.Key,
    // StringComparer.Ordinal), which is a stable sort. Sorting the collected
    // sequence with (key, then its position in that sequence) reproduces exactly
    // the same permutation while replacing the iterator, buffer and key-array
    // allocations of the LINQ pipeline.
    private static readonly Comparison<(Cut Cut,int Order)> GroupOrder = static (left,right) =>
    {
        var byKey=string.CompareOrdinal(left.Cut.Key,right.Cut.Key);
        return byKey!=0?byKey:left.Order.CompareTo(right.Order);
    };
    // Node lookup by one-metre cell. NodeAt's tolerance is .001, so any matching
    // node lies in the query cell or one of its eight neighbours: the candidate set
    // is a superset and the same distance test and smallest-id tie-break are applied
    // to it, so the returned id is unchanged while the per-call scan over every node
    // (once per verified route on every publication) disappears. _nodes is written
    // only by RebuildCore, which rebuilds this index right after filling it.
    private Dictionary<long,List<string>> _nodeCells=new();
    // _nodes and _nodeCells are written together only by RebuildCore, and the cell
    // function below must stay identical to the one NodeAt uses: a plain (int) cast
    // would round towards zero and break the neighbour guarantee for negative
    // coordinates. Nodes is a read-only view — casting it back to Dictionary and
    // mutating it would leave this index stale.
    public IReadOnlyDictionary<string, SettlementRoad> Roads => _roads;
    public IReadOnlyDictionary<string, SettlementGraphNode> Nodes => _nodes;
    public IReadOnlyDictionary<string, SettlementGraphEdge> Edges => _edges;
    public Func<string, bool>? GateIsOpen { get; set; }

    public void AddRoad(SettlementRoad road)
    {
        ValidateRoad(road);
        if (_roads.ContainsKey(road.Id)) throw new InvalidOperationException("Road source ID is already imported: " + road.Id);
        _roads.Add(road.Id, road);
    }
    private static void ValidateRoad(SettlementRoad road)
    {
        if (road.Points.Count < 2 || road.Width <= 0 || string.IsNullOrWhiteSpace(road.Id)) throw new ArgumentException("Invalid imported road.");
        if (road.Points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y) || !double.IsFinite(p.Z))) throw new ArgumentException("Road coordinate is not finite.");
        if (road.PointKeys is not null && (road.PointKeys.Count != road.Points.Count || road.PointKeys.Distinct(StringComparer.Ordinal).Count() != road.PointKeys.Count))
            throw new ArgumentException("Explicit road vertex keys must be unique and match the point count.");
    }
    internal void SetVerifiedFootAccess(string accessId,IReadOnlyList<SettlementPoint> points)
    {
        if(string.IsNullOrWhiteSpace(accessId))throw new ArgumentException("Missing access identity.");
        var road=new SettlementRoad("access/"+accessId,"",points,.75,"snow_trampled",SettlementTravelMode.Foot);
        ValidateRoad(road);
        if(_roads.TryGetValue(road.Id,out var old)&&(old.StreetId.Length>0||old.Modes!=SettlementTravelMode.Foot))
            throw new InvalidOperationException("A verified access cannot replace an authored street.");
        _roads[road.Id]=road;
    }
    internal bool RemoveVerifiedFootAccess(string accessId)
    {
        var id="access/"+accessId;
        if(!_roads.TryGetValue(id,out var road))return false;
        if(road.StreetId.Length>0||road.Modes!=SettlementTravelMode.Foot)
            throw new InvalidOperationException("Access invalidation cannot remove an authored street.");
        _blockedRoads.Remove(id);
        return _roads.Remove(id);
    }
    public void SetRoadBlocked(string roadId, bool blocked)
    {
        if (blocked) _blockedRoads.Add(roadId); else _blockedRoads.Remove(roadId);
    }
    /// <summary>Install the authored car drive policy. Replaces any previous
    /// policy and rebuilds the yard cell index and the blocked-polygon bounds
    /// in one pass; callers must not mutate the lists afterwards.</summary>
    public void SetCarTravelPolicy(CarTravelPolicy policy)
    {
        var cells=new Dictionary<long,List<int>>();
        for(var index=0;index<policy.Yards.Count;index++)
        {
            var lot=policy.Yards[index];
            var yaw=lot.YawDegrees*Math.PI/180.0;
            var sin=Math.Abs(Math.Sin(yaw));var cos=Math.Abs(Math.Cos(yaw));
            // World-axis extents of the rotated rectangle.
            var extentX=sin*lot.HalfZ+cos*lot.HalfX;
            var extentZ=cos*lot.HalfZ+sin*lot.HalfX;
            var minX=(int)Math.Floor((lot.CentreX-extentX)/CarYardCellSize);
            var maxX=(int)Math.Floor((lot.CentreX+extentX)/CarYardCellSize);
            var minZ=(int)Math.Floor((lot.CentreZ-extentZ)/CarYardCellSize);
            var maxZ=(int)Math.Floor((lot.CentreZ+extentZ)/CarYardCellSize);
            for(var x=minX;x<=maxX;x++)for(var z=minZ;z<=maxZ;z++)
            {
                var key=CellKey(x,z);
                if(!cells.TryGetValue(key,out var bucket))cells[key]=bucket=[];
                bucket.Add(index);
            }
        }
        _carPolicy=policy;_carYardCells=cells;
        var bounds=new (double MinX,double MinZ,double MaxX,double MaxZ)[policy.BlockedAreas.Count];
        for(var index=0;index<bounds.Length;index++)
        {
            var polygon=policy.BlockedAreas[index];
            var minX=double.MaxValue;var minZ=double.MaxValue;var maxX=double.MinValue;var maxZ=double.MinValue;
            for(var point=0;point<polygon.Count;point++)
            {
                var p=polygon[point];
                if(p.X<minX)minX=p.X;if(p.X>maxX)maxX=p.X;
                if(p.Z<minZ)minZ=p.Z;if(p.Z>maxZ)maxZ=p.Z;
            }
            bounds[index]=(minX,minZ,maxX,maxZ);
        }
        _carBlockedBounds=bounds;
    }
    private sealed class Cut(SettlementPoint point, string key, double t, int order)
    {
        public SettlementPoint Point = point;
        public string Key = key;
        public double T = t;
        // Insertion position inside its segment. Two cuts may share both the
        // parameter and the key (a collinear overlap whose endpoints fall into
        // different junction groups), so the original pipeline's stable order is
        // only reproducible with this tie-break.
        public int Order = order;
        public string NodeId = "";
    }
    private sealed class Segment(SettlementRoad road, SettlementPoint a, SettlementPoint b, string key, string aKey, string bKey)
    {
        public SettlementRoad Road = road;
        public SettlementPoint A = a, B = b;
        public readonly double DeltaX=b.X-a.X, DeltaZ=b.Z-a.Z;
        public string Key = key;
        public List<Cut> Cuts = [new(a,aKey,0,0),new(b,bKey,1,1)];
        public readonly SegmentBounds Bounds = BoundsFor(a,b);
    }
    private readonly record struct SegmentBounds(double MinX,double MaxX,double MinZ,double MaxZ,bool Cullable);
    private static SegmentBounds BoundsFor(SettlementPoint a,SettlementPoint b)
    {
        // Cover both existing narrow-phase tolerances: endpoint parameters may
        // extend by 1e-8, and collinear projections may be less than 1e-5 apart.
        var padX=.00001+Math.Abs(b.X-a.X)*1e-8;
        var padZ=.00001+Math.Abs(b.Z-a.Z)*1e-8;
        // This is only an optimization envelope, never an import restriction.
        // Extreme coordinates retain the exhaustive path rather than assuming
        // that a world-sized absolute tolerance covers floating-point error.
        var cullable=Math.Max(Math.Max(Math.Abs(a.X),Math.Abs(a.Z)),Math.Max(Math.Abs(b.X),Math.Abs(b.Z)))<=10000;
        return new(Math.BitDecrement(Math.Min(a.X,b.X)-padX),Math.BitIncrement(Math.Max(a.X,b.X)+padX),
            Math.BitDecrement(Math.Min(a.Z,b.Z)-padZ),Math.BitIncrement(Math.Max(a.Z,b.Z)+padZ),cullable);
    }
    // The narrow phase tests tens of thousands of pairs, so its two predicates
    // read packed arrays of exactly the values the Segment objects already hold
    // (BoundsFor results and the endpoints' deltas). Copying a 40-byte bounds
    // struct out of two scattered objects per pair was measurable in
    // intersection_us; the arithmetic and therefore the decisions are unchanged.
    private static long CellKey(int x,int z)=>((long)x<<32)|(uint)z;
    private static bool MayIntersect(in SegmentBounds x,in SegmentBounds y,double ax,double az,double bx,double bz)
    {
        if(!x.Cullable||!y.Cullable||!(x.MaxX<y.MinX||y.MaxX<x.MinX||x.MaxZ<y.MinZ||y.MaxZ<x.MinZ))return true;
        // Do not cull an ill-conditioned non-parallel pair: cancellation in the
        // old t/u division can dominate its geometric endpoint tolerance. With
        // coordinates within 10 km and this determinant condition, rounding is
        // well below the retained 1e-5 pad. The old collinear branch uses clamped
        // projections, already covered by the padded bounds above.
        return RetainDisjointPair(ax,az,bx,bz);
    }
    private static bool RetainDisjointPair(double ax,double az,double bx,double bz)
    {
        var productA=ax*bz;
        var productB=az*bx;
        var determinant=Math.Abs(productA-productB);
        return determinant>1e-9&&determinant<=.001*(Math.Abs(productA)+Math.Abs(productB));
    }
    public void Rebuild(IReadOnlyDictionary<string, SettlementStreet> streets)=>RebuildCore(streets,true);

    // Intersecting every road can take several frames. Build just the derived
    // topology on a worker. No live gates, vehicle policy or scene callbacks.
    internal sealed class PendingTopology
    {
        private readonly SettlementRoadGraph _copy = new() { _measureRebuild = false };
        private readonly Dictionary<string, SettlementStreet> _streets;
        private readonly Task _build;

        internal PendingTopology(SettlementRoadGraph source, IReadOnlyDictionary<string, SettlementStreet> streets)
        {
            _streets = new(streets, StringComparer.Ordinal);
            foreach (var (id, road) in source._roads)
                _copy._roads.Add(id, road with { Points = road.Points.ToArray(), PointKeys = road.PointKeys?.ToArray() });
            _build = Task.Run(() =>
            {
                _copy.Rebuild(_streets);
                _copy.EnsureReachabilityTopology();
            });
        }

        internal bool IsComplete => _build.IsCompleted;

        internal bool TryPublish(SettlementRoadGraph target, IReadOnlyDictionary<string, SettlementStreet> streets)
        {
            if (!IsComplete) return false;
            _build.GetAwaiter().GetResult();
            if (target._roads.Count != _copy._roads.Count || streets.Count != _streets.Count) return false;
            foreach (var (key, street) in _streets)
                if (!streets.TryGetValue(key, out var current) || current != street) return false;
            foreach (var (id, road) in _copy._roads)
            {
                if (!target._roads.TryGetValue(id, out var current)
                    || (current with { Points = road.Points, PointKeys = road.PointKeys }) != road
                    || !current.Points.SequenceEqual(road.Points)
                    || (current.PointKeys is null) != (road.PointKeys is null)
                    || (current.PointKeys is not null && !current.PointKeys.SequenceEqual(road.PointKeys!))) return false;
            }
            target._nodes = _copy._nodes;
            target._edges = _copy._edges;
            target._nodeCells = _copy._nodeCells;
            target._reachabilityEdges = _copy._reachabilityEdges;
            target._reachabilityAdjacency = _copy._reachabilityAdjacency;
            target._vehicleNearestEdges = null;
            return true;
        }
    }
    // Same builder and narrow phase, with candidate indices disabled for equivalence
    // checks. No second graph algorithm or alternative production data owner.
    internal void RebuildExhaustiveForDiagnostics(IReadOnlyDictionary<string, SettlementStreet> streets)=>RebuildCore(streets,false);
    private void RebuildCore(IReadOnlyDictionary<string, SettlementStreet> streets,bool useBroadphase)
    {
        var startedUsec = _measureRebuild ? global::Godot.Time.GetTicksUsec() : 0UL;
        var allocatedBefore = _measureRebuild ? GC.GetAllocatedBytesForCurrentThread() : 0L;
        long acceptedPairs = 0,broadphaseRejectedPairs=0;
        _reachabilityEdges=null;_reachabilityAdjacency=null;
        _nodes.Clear(); _edges.Clear();
        _vehicleNearestEdges=null;
        var segments = new List<Segment>();
        foreach (var road in _roads.Values.OrderBy(r => r.Id, StringComparer.Ordinal))
        {
            var points = road.Points.ToArray();
            var keys = road.PointKeys?.ToArray();
            // Direction belongs to the street's committed origin, not input array order.
            // For non-street paths use explicit endpoint keys whenever available.
            var distanceOrder = streets.TryGetValue(road.StreetId, out var street)
                ? points[^1].DistanceXZ(street.Origin).CompareTo(points[0].DistanceXZ(street.Origin)) : 0;
            // Equal endpoint distances still need one input-independent direction.
            // Keep pinned vertex identities first; unkeyed roads use the existing
            // X/Z ordering. No epsilon may reverse a previously unequal pair.
            var reverse = distanceOrder != 0 ? distanceOrder < 0
                : keys is not null ? string.CompareOrdinal(keys[^1],keys[0]) < 0
                : Compare(points[^1],points[0]) < 0;
            if (reverse) { Array.Reverse(points); if (keys is not null) Array.Reverse(keys); }
            for (var i=0;i<points.Length-1;i++)
            {
                if (points[i].DistanceXZ(points[i+1]) < .00001) continue;
                var aKey = keys is not null ? keys[i] : road.Id + "/point/" + i;
                var bKey = keys is not null ? keys[i+1] : road.Id + "/point/" + (i+1);
                var segmentKey = road.Id + "/" + (string.CompareOrdinal(aKey,bKey)<=0 ? aKey+"/"+bKey : bKey+"/"+aKey);
                segments.Add(new(road,points[i],points[i+1],segmentKey,aKey,bKey));
            }
        }
        var bounds=new SegmentBounds[segments.Count];
        var deltaX=new double[segments.Count];
        var deltaZ=new double[segments.Count];
        for(var i=0;i<segments.Count;i++)
        {
            bounds[i]=segments[i].Bounds;
            deltaX[i]=segments[i].DeltaX;
            deltaZ[i]=segments[i].DeltaZ;
        }
        var intersectionsStartedUsec = _measureRebuild ? global::Godot.Time.GetTicksUsec() : 0UL;
        Dictionary<long,List<int>>? spatialCells=null,directionCells=null;
        (int MinX,int MaxX,int MinZ,int MaxZ,int DirX,int DirZ,int OppositeX,int OppositeZ)[]? pairCells=null;
        // Segments left out of the cell index because their padded AABB exceeds
        // the storage budget. They are still tested against every other segment.
        List<int>? unindexed=null;
        bool[]? indexable=null;
        if(useBroadphase)
        {
            pairCells=new (int,int,int,int,int,int,int,int)[segments.Count];
            indexable=new bool[segments.Count];
            var cellsBySegment=new long[segments.Count];
            long memberships=0;
            var supported=true;
            for(var i=0;i<segments.Count;i++)
            {
                var cellBounds=bounds[i];var norm=Math.Max(Math.Abs(deltaX[i]),Math.Abs(deltaZ[i]));
                if(!cellBounds.Cullable||!double.IsFinite(cellBounds.MinX)||!double.IsFinite(cellBounds.MaxX)||
                    !double.IsFinite(cellBounds.MinZ)||!double.IsFinite(cellBounds.MaxZ)||!double.IsFinite(norm)||norm<=0)
                { supported=false;break; }
                var dx=deltaX[i]/norm;var dz=deltaZ[i]/norm;
                if(!double.IsFinite(dx)||!double.IsFinite(dz)) { supported=false;break; }
                var cell=(MinX:(int)Math.Floor(cellBounds.MinX/8),MaxX:(int)Math.Floor(cellBounds.MaxX/8),
                    MinZ:(int)Math.Floor(cellBounds.MinZ/8),MaxZ:(int)Math.Floor(cellBounds.MaxZ/8),
                    DirX:(int)Math.Floor(dx*16),DirZ:(int)Math.Floor(dz*16),
                    OppositeX:(int)Math.Floor(-dx*16),OppositeZ:(int)Math.Floor(-dz*16));
                pairCells[i]=cell;
                cellsBySegment[i]=(long)(cell.MaxX-cell.MinX+1)*(cell.MaxZ-cell.MinZ+1);
                memberships+=cellsBySegment[i];
            }
            if(!supported) pairCells=null;
            else
            {
                unindexed=[];
                Array.Fill(indexable,true);
                if(memberships>MaximumIndexMemberships)
                {
                    // Bound index storage without disabling the whole build: the
                    // fewest, largest segments leave the cell index and are later
                    // compared against every other segment. Demoting the largest
                    // first keeps the many small segments indexed.
                    var order=new int[segments.Count];
                    for(var i=0;i<order.Length;i++)order[i]=i;
                    Array.Sort(order,(x,y)=>cellsBySegment[y].CompareTo(cellsBySegment[x]));
                    foreach(var i in order)
                    {
                        if(memberships<=MaximumIndexMemberships)break;
                        indexable[i]=false;unindexed.Add(i);memberships-=cellsBySegment[i];
                    }
                }
                spatialCells=[];directionCells=[];
                for(var i=0;i<pairCells.Length;i++)
                {
                    if(!indexable[i]) continue;
                    var cell=pairCells[i];
                    for(var x=cell.MinX;x<=cell.MaxX;x++) for(var z=cell.MinZ;z<=cell.MaxZ;z++)
                    {
                        if(!spatialCells.TryGetValue(CellKey(x,z),out var bucket))spatialCells[CellKey(x,z)]=bucket=[];
                        bucket.Add(i);
                    }
                    if(!directionCells.TryGetValue(CellKey(cell.DirX,cell.DirZ),out var directions))
                        directionCells[CellKey(cell.DirX,cell.DirZ)]=directions=[];
                    directions.Add(i);
                }
            }
        }
        if(pairCells is not null)
        {
            var marks=new int[segments.Count];
            var candidates=new List<int>();
            for(var i=0;i<segments.Count;i++)
            {
                candidates.Clear();var stamp=i+1;var cell=pairCells[i];
                void Add(int j)
                {
                    if(j<=i||marks[j]==stamp)return;
                    marks[j]=stamp;candidates.Add(j);
                }
                void Include(List<int> entries,bool directionOnly=false)
                {
                    foreach(var j in entries)
                    {
                        if(j<=i||marks[j]==stamp)continue;
                        marks[j]=stamp;
                        // Spatial candidates have already been included. For
                        // directions alone retain exactly the numeric fallback,
                        // avoiding sorted lists of disjoint parallel segments.
                        if(directionOnly&&!RetainDisjointPair(deltaX[i],deltaZ[i],deltaX[j],deltaZ[j]))continue;
                        candidates.Add(j);
                    }
                }
                if(indexable![i])
                {
                    for(var x=cell.MinX;x<=cell.MaxX;x++) for(var z=cell.MinZ;z<=cell.MaxZ;z++)
                        if(spatialCells!.TryGetValue(CellKey(x,z),out var spatialBucket))Include(spatialBucket);
                    // MayIntersect also retains disjoint, ill-conditioned pairs.
                    // With max-component-normalized directions its determinant
                    // condition implies distance <= .002 plus roundoff from v or
                    // -v on the unit square. A 1/16 cell and its neighbours leave
                    // a wide margin around that bound.
                    for(var sign=0;sign<2;sign++)
                    {
                        var dirX=sign==0?cell.DirX:cell.OppositeX;
                        var dirZ=sign==0?cell.DirZ:cell.OppositeZ;
                        for(var x=dirX-1;x<=dirX+1;x++) for(var z=dirZ-1;z<=dirZ+1;z++)
                            if(directionCells!.TryGetValue(CellKey(x,z),out var directionBucket))Include(directionBucket,directionOnly:true);
                    }
                    // Segments left out of the index are compared against every
                    // later segment, so add them here. The loop is empty unless
                    // the build ran into the storage budget.
                    foreach(var j in unindexed!) Add(j);
                }
                else
                {
                    // A demoted segment carries no cell entry: test it against
                    // every later segment instead of a stale default cell.
                    for(var j=i+1;j<segments.Count;j++) Add(j);
                }
                // Keep the original i/j order, including insertion order of cuts.
                candidates.Sort();
                if(_measureRebuild)broadphaseRejectedPairs+=segments.Count-i-1-candidates.Count;
                foreach(var j in candidates)VisitPair(i,j);
            }
        }
        else
        {
            for(var i=0;i<segments.Count;i++) for(var j=i+1;j<segments.Count;j++)VisitPair(i,j);
        }
        void VisitPair(int i,int j)
        {
            var a=segments[i];var b=segments[j];
            if(useBroadphase&&!MayIntersect(in bounds[i],in bounds[j],deltaX[i],deltaZ[i],deltaX[j],deltaZ[j]))
            {
                if(_measureRebuild)broadphaseRejectedPairs++;
                return;
            }
            var accepted=AddIntersections(a,b);
            if(_measureRebuild&&accepted)acceptedPairs++;
        }
        // Merge only physically coincident junctions; never round a gap shut.
        var groupingStartedUsec = _measureRebuild ? global::Godot.Time.GetTicksUsec() : 0UL;
        var groups = new List<List<Cut>>();
        // Index only the original anchor: this proximity relation is not
        // transitive. One-metre cells avoid tiny tolerance quotient rounding;
        // extreme imports keep the original exhaustive candidate scan.
        var groupCullable=useBroadphase;
        if(groupCullable) for(var i=0;i<bounds.Length;i++) if(!bounds[i].Cullable){groupCullable=false;break;}
        var groupCells = groupCullable ? new Dictionary<long,List<int>>() : null;
        // OrderBy(Key, Ordinal) is a stable sort, so equal keys keep the order of
        // segments.SelectMany(s=>s.Cuts). The explicit comparator reproduces that
        // permutation exactly (key, then the position in that sequence) without the
        // iterator, buffer and key-array allocations of the LINQ pipeline.
        // Every segment starts with two cuts, so this is the common size; a
        // segment with junctions needs a little more and the list grows once.
        var groupSequence=new List<(Cut Cut,int Order)>(segments.Count*2);
        var groupPosition=0;
        foreach(var segment in segments) foreach(var cut in segment.Cuts) groupSequence.Add((cut,groupPosition++));
        groupSequence.Sort(GroupOrder);
        foreach(var (cut,_) in groupSequence)
        {
            List<Cut>? group=null;
            (int X,int Z) cell=default;
            if(groupCells is null)
                group=groups.FirstOrDefault(g=>g[0].Point.DistanceXZ(cut.Point)<.00001 && Math.Abs(g[0].Point.Y-cut.Point.Y)<.5);
            else
            {
                cell=((int)Math.Floor(cut.Point.X),(int)Math.Floor(cut.Point.Z));
                var winner=int.MaxValue;
                for(var x=cell.X-1;x<=cell.X+1;x++) for(var z=cell.Z-1;z<=cell.Z+1;z++)
                {
                    if(!groupCells.TryGetValue(CellKey(x,z),out var candidates))continue;
                    foreach(var index in candidates)
                    {
                        if(index>=winner)break; // Bucket entries retain creation order.
                        var anchor=groups[index][0].Point;
                        if(anchor.DistanceXZ(cut.Point)<.00001 && Math.Abs(anchor.Y-cut.Point.Y)<.5)
                        { winner=index;break; }
                    }
                }
                if(winner!=int.MaxValue)group=groups[winner];
            }
            if(group is null)
            {
                if(groupCells is not null)
                {
                    if(!groupCells.TryGetValue(CellKey(cell.X,cell.Z),out var candidates))groupCells[CellKey(cell.X,cell.Z)]=candidates=[];
                    candidates.Add(groups.Count);
                }
                groups.Add([cut]);
            }
            else group.Add(cut);
        }
        var topologyStartedUsec = _measureRebuild ? global::Godot.Time.GetTicksUsec() : 0UL;
        foreach(var group in groups)
        {
            // Members already follow the globally stable ordinal key order.
            var committedKey=group[0].Key;
            foreach(var cut in group)
                if(!cut.Key.StartsWith("junction/",StringComparison.Ordinal)){committedKey=cut.Key;break;}
            var id=SettlementRegistry.StableId("ND",committedKey);
            var point=group[0].Point;
            _nodes[id]=new(id,point);
            foreach(var cut in group) cut.NodeId=id;
        }
        foreach(var s in segments)
        {
            // OrderBy(T).ThenBy(Key, Ordinal) is one sort on this composite key.
            // The later OrderBy(T) in the former pipeline was a no-op: the
            // sequence was already non-decreasing in (T, Key) and a stable sort
            // by T preserves the order of equal-T elements. GroupBy(NodeId) plus
            // First() is the first occurrence of each node id in that order,
            // which an ordered dedupe reproduces exactly.
            s.Cuts.Sort(CutOrder);
            cutScratch.Clear();cutNodeScratch.Clear();
            foreach(var cut in s.Cuts)
                if(cutNodeScratch.Add(cut.NodeId))cutScratch.Add(cut);
            for(var i=0;i<cutScratch.Count-1;i++)
            {
                var a=cutScratch[i];var b=cutScratch[i+1];
                if(a.NodeId==b.NodeId || a.Point.DistanceXZ(b.Point)<.00001) continue;
                var pairKey=string.CompareOrdinal(a.NodeId,b.NodeId)<=0 ? a.NodeId+"|"+b.NodeId : b.NodeId+"|"+a.NodeId;
                var id=SettlementRegistry.StableId("ED",s.Road.Id+"|"+pairKey);
                _edges[id]=new(id,a.NodeId,b.NodeId,s.Road.Id,s.Road.StreetId,a.Point.Distance(b.Point),s.Road.Width,s.Road.Surface,s.Road.Modes,s.Road.WinterBlocked,s.Road.GateKey);
            }
        }
        _nodeCells.Clear();
        foreach(var node in _nodes.Values)
        {
            var key=CellKey((int)Math.Floor(node.Position.X),(int)Math.Floor(node.Position.Z));
            if(!_nodeCells.TryGetValue(key,out var bucket))_nodeCells[key]=bucket=[];
            bucket.Add(node.Id);
        }
        if(_measureRebuild)
        {
            var finishedUsec=global::Godot.Time.GetTicksUsec();
            var allocatedBytes=GC.GetAllocatedBytesForCurrentThread()-allocatedBefore;
            // Capture before formatting/printing: one opt-in record per rebuild,
            // never per pair. Static Engine counters require no scene-tree owner.
            global::Godot.GD.Print(string.Create(CultureInfo.InvariantCulture,
                $"address-graph-rebuild: ticks_us={finishedUsec} process_frame={(global::Godot.Engine.GetProcessFrames())} physics_frame={(global::Godot.Engine.GetPhysicsFrames())} "
                + $"elapsed_us={finishedUsec-startedUsec} allocated_thread_bytes={allocatedBytes} roads={_roads.Count} segments={segments.Count} "
                + $"segment_us={intersectionsStartedUsec-startedUsec} intersection_us={groupingStartedUsec-intersectionsStartedUsec} "
                + $"group_us={topologyStartedUsec-groupingStartedUsec} topology_us={finishedUsec-topologyStartedUsec} group_index={(groupCells is null?0:1)} pair_index={(pairCells is null?0:1)} "
                + $"unindexed_segments={(unindexed is null?0:unindexed.Count)} "
                + $"pairs={(long)segments.Count*(segments.Count-1)/2} broadphase={(useBroadphase?1:0)} broadphase_rejected_pairs={broadphaseRejectedPairs} "
                + $"accepted_pairs={acceptedPairs} nodes={_nodes.Count} edges={_edges.Count}"));
        }
    }
    private static int Compare(SettlementPoint a, SettlementPoint b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z);
    private static bool AddIntersections(Segment a, Segment b)
    {
        string? junctionKey=null;
        var rx=a.DeltaX;var rz=a.DeltaZ;var sx=b.DeltaX;var sz=b.DeltaZ;
        var den=rx*sz-rz*sx;var qx=b.A.X-a.A.X;var qz=b.A.Z-a.A.Z;
        if(Math.Abs(den)>1e-9)
        {
            var t=(qx*sz-qz*sx)/den;var u=(qx*rz-qz*rx)/den;
            if(t>=-1e-8 && t<=1+1e-8 && u>=-1e-8 && u<=1+1e-8) Append(Math.Clamp(t,0,1),Math.Clamp(u,0,1));
            return junctionKey is not null;
        }
        if(Math.Abs(qx*rz-qz*rx)>1e-7) return false;
        // Collinear partial overlap must split at both endpoints.
        for(var i=0;i<4;i++)
        {
            var p=i switch{0=>a.A,1=>a.B,2=>b.A,_=>b.B};
            var pa=Project(p,a.A,a.B);var pb=Project(p,b.A,b.B);
            if(pa.Point.DistanceXZ(p)<.00001 && pb.Point.DistanceXZ(p)<.00001) Append(pa.T,pb.T);
        }
        return junctionKey is not null;

        void Append(double t,double u)
        {
            var p=a.A.Lerp(a.B,t);var q=b.A.Lerp(b.B,u);
            if(Math.Abs(p.Y-q.Y)>.5)return; // Bridges at different levels do not connect.
            // Direct calls keep the capture on the stack. Non-intersecting
            // pairs allocate no iterator, endpoint array or junction identity.
            junctionKey??="junction/" + (string.CompareOrdinal(a.Key,b.Key)<=0 ? a.Key+"|"+b.Key : b.Key+"|"+a.Key);
            a.Cuts.Add(new(p,junctionKey,t,a.Cuts.Count));
            b.Cuts.Add(new(q,junctionKey,u,b.Cuts.Count));
        }
    }
    public static (SettlementPoint Point,double T) Project(SettlementPoint p, SettlementPoint a, SettlementPoint b)
    {
        var dx=b.X-a.X;var dz=b.Z-a.Z;var length=dx*dx+dz*dz;
        var t=length<1e-12 ? 0 : Math.Clamp(((p.X-a.X)*dx+(p.Z-a.Z)*dz)/length,0,1);
        return(a.Lerp(b,t),t);
    }
    public (SettlementGraphEdge Edge, SettlementPoint Point, double Distance)? Nearest(SettlementPoint point, string? streetId=null, SettlementTravelMode mode=SettlementTravelMode.Foot, bool winter=true,Func<SettlementGraphEdge,bool>? filter=null)
    {
        (SettlementGraphEdge Edge, SettlementPoint Point, double Distance)? nearest=null;
        if(mode is SettlementTravelMode.Car or SettlementTravelMode.Motorcycle or SettlementTravelMode.HorseCart)
        {
            // Endpoints and membership are immutable until the next rebuild.
            // Gates, blocked roads and user filters remain live on every query.
            _vehicleNearestEdges??=_edges.Values.Where(static edge=>
                (edge.Modes&(SettlementTravelMode.Car|SettlementTravelMode.Motorcycle|SettlementTravelMode.HorseCart))!=0)
                .Select(edge=>new VehicleSegment(edge,_nodes[edge.A].Position,_nodes[edge.B].Position)).ToArray();
            var bounded = WithinProjectionBounds(point);
            foreach(ref readonly var segment in _vehicleNearestEdges.AsSpan())
            {
                if (!Eligible(segment.Edge)) continue;
                if (bounded && segment.Cullable && nearest is { } current)
                {
                    // The segment must intersect the square enclosing the best
                    // distance circle. Leave ties and sub-micron roundoff to
                    // the original projection and ordinal comparison.
                    var r = current.Distance + 1e-6;
                    if (segment.A.X < point.X-r && segment.B.X < point.X-r
                        || segment.A.X > point.X+r && segment.B.X > point.X+r
                        || segment.A.Z < point.Z-r && segment.B.Z < point.Z-r
                        || segment.A.Z > point.Z+r && segment.B.Z > point.Z+r) continue;
                }
                Consider(segment.Edge, segment.A, segment.B);
            }
        }
        else foreach(var edge in _edges.Values)
            if (Eligible(edge)) Consider(edge, _nodes[edge.A].Position, _nodes[edge.B].Position);
        return nearest;

        bool Eligible(SettlementGraphEdge edge) =>
            (streetId is null || edge.StreetId == streetId) && Allowed(edge,mode,winter)
            && (filter is null || filter(edge));

        void Consider(SettlementGraphEdge edge, SettlementPoint a, SettlementPoint b)
        {
            var projection=Project(point,a,b).Point;
            var distance=projection.DistanceXZ(point);
            // Match the existing distance/ordinal ordering, including NaN and
            // exact ties, without materializing a sorted sequence per query.
            var order=nearest is { } best ? distance.CompareTo(best.Distance) : -1;
            if(order<0 || order==0 && string.CompareOrdinal(edge.Id,nearest!.Value.Edge.Id)<0)
                nearest=(edge,projection,distance);
        }
    }
    // The same predicate as OrderBy(Id, Ordinal).FirstOrDefault(), without the
    // LINQ buffer: the ordinally smallest matching id does not depend on the
    // dictionary's enumeration order.
    public string? NodeAt(SettlementPoint point)
    {
        string? best=null;
        var cellX=(int)Math.Floor(point.X);var cellZ=(int)Math.Floor(point.Z);
        for(var x=cellX-1;x<=cellX+1;x++) for(var z=cellZ-1;z<=cellZ+1;z++)
        {
            if(!_nodeCells.TryGetValue(CellKey(x,z),out var bucket))continue;
            foreach(var id in bucket)
            {
                var node=_nodes[id];
                if(node.Position.DistanceXZ(point)<.001&&(best is null||string.CompareOrdinal(node.Id,best)<0))best=node.Id;
            }
        }
        return best;
    }
    public bool Allowed(SettlementGraphEdge edge,SettlementTravelMode mode,bool winter) =>
        (edge.Modes&mode)!=0 && !_blockedRoads.Contains(edge.RoadId) && (!winter || !edge.WinterBlocked)
        && (edge.GateKey.Length==0 || GateIsOpen?.Invoke(edge.GateKey)==true);
    private void EnsureReachabilityTopology()
    {
        if(_reachabilityEdges is not null)return;
        var edges=_edges.Values.ToArray();
        var building=new Dictionary<string,List<int>>(StringComparer.Ordinal);
        for(var index=0;index<edges.Length;index++)
        {
            var edge=edges[index];
            if(!building.TryGetValue(edge.A,out var fromA))building[edge.A]=fromA=[];
            fromA.Add(index);
            if(!building.TryGetValue(edge.B,out var fromB))building[edge.B]=fromB=[];
            fromB.Add(index);
        }
        var adjacency=new Dictionary<string,int[]>(building.Count,StringComparer.Ordinal);
        foreach(var (node,incidentEdges) in building)adjacency.Add(node,incidentEdges.ToArray());
        _reachabilityAdjacency=adjacency;
        _reachabilityEdges=edges;
    }
    public HashSet<string> ReachableNodes(string start,SettlementTravelMode mode,bool winter=true)
    {
        var seen=new HashSet<string>(StringComparer.Ordinal);
        if(!_nodes.ContainsKey(start))return seen;
        EnsureReachabilityTopology();
        var edges=_reachabilityEdges!;
        var adjacent=_reachabilityAdjacency!;
        // Keep the original global edge order and evaluate all live travel
        // predicates on every query before walking the topology snapshot.
        var allowed=new bool[edges.Length];
        for(var index=0;index<edges.Length;index++)allowed[index]=Allowed(edges[index],mode,winter);
        var pending=new Queue<string>();seen.Add(start);pending.Enqueue(start);
        while(pending.TryDequeue(out var node))
            if(adjacent.TryGetValue(node,out var next))foreach(var index in next)
            {
                if(!allowed[index])continue;
                var edge=edges[index];
                var id=edge.A==node?edge.B:edge.A;
                if(seen.Add(id))pending.Enqueue(id);
            }
        return seen;
    }
    public IReadOnlyList<string> Route(string start,string destination,SettlementTravelMode mode,bool winter=true,string? streetId=null)
    {
        if(!_nodes.ContainsKey(start)||!_nodes.ContainsKey(destination)) return [];
        var distances=new Dictionary<string,double>(StringComparer.Ordinal){{start,0}};
        var previous=new Dictionary<string,string>(StringComparer.Ordinal);
        var queue=new PriorityQueue<string,(double,string)>();
        queue.Enqueue(start,(0,start));
        while(queue.TryDequeue(out var node,out var priority))
        {
            if(priority.Item1>distances[node]) continue;
            if(node==destination) break;
            foreach(var edge in _edges.Values.Where(e=>(e.A==node||e.B==node) && Allowed(e,mode,winter) && (streetId is null||e.StreetId==streetId)).OrderBy(e=>e.Id,StringComparer.Ordinal))
            {
                var next=edge.A==node?edge.B:edge.A;
                var surfaceCost=edge.Surface is "snow_deep" or "ice" ? 1.7 : 1;
                var candidate=distances[node]+edge.Length*surfaceCost;
                if(distances.TryGetValue(next,out var old)&&old<=candidate) continue;
                distances[next]=candidate;previous[next]=node;queue.Enqueue(next,(candidate,next));
            }
        }
        if(!distances.ContainsKey(destination))return [];
        var path=new List<string>{destination};
        while(path[^1]!=start)path.Add(previous[path[^1]]);
        path.Reverse();return path;
    }
    public bool CanTraverse(SettlementPoint from, SettlementPoint to, SettlementTravelMode mode,out string reason,bool winter=true)
    {
        var radius=TraversalRadius(mode);
        var vehiclePolicy=UsesVehicleEnvelope(mode)?_carPolicy:null;
        var openTerrain=vehiclePolicy is not null && (vehiclePolicy.OpenTerrainModes & mode) != 0;
        var count=Math.Max(1,(int)Math.Ceiling(from.DistanceXZ(to)/.3));
        for(var i=0;i<=count;i++)
        {
            var point=from.Lerp(to,(double)i/count);
            var road=Nearest(point,mode:mode,winter:winter);
            var onRoad=road is { } candidate && candidate.Distance+radius<=candidate.Edge.Width*.5+.10;
            if(!onRoad)
            {
                if(vehiclePolicy is null){reason="Здесь нет подходящей дороги.";return false;}
                if(!VehiclePolicyAllows(point,road,vehiclePolicy,openTerrain,out reason))return false;
                // Ground support comes from the physical terrain. A road at a
                // different elevation cannot decide the height of a snowfield.
                if(openTerrain)continue;
            }
            if(road is { } level && Math.Abs(point.Y-level.Point.Y)>2.5)
            {reason="Этот проезд находится на другом уровне.";return false;}
        }
        reason="";return true;
    }
    /// <summary>The packed carriageway corridor alone, the former distance rule.
     /// The tyre model reads this for its Road surface family: the car's new
     /// verge and yard envelope is open snow and keeps the snow grip.</summary>
    public bool OnCarriageway(SettlementPoint from,SettlementPoint to,SettlementTravelMode mode,bool winter=true)
    {
        var radius=TraversalRadius(mode);
        var count=Math.Max(1,(int)Math.Ceiling(from.DistanceXZ(to)/.3));
        for(var i=0;i<=count;i++)
        {
            var point=from.Lerp(to,(double)i/count);
            var road=Nearest(point,mode:mode,winter:winter);
            if(road is null||road.Value.Distance+radius>road.Value.Edge.Width*.5+.10)return false;
        }
        return true;
    }
    private static double TraversalRadius(SettlementTravelMode mode)=>mode switch{SettlementTravelMode.Car=>.92,SettlementTravelMode.HorseCart=>.95,SettlementTravelMode.Motorcycle=>.50,_=>.32};
    private static bool UsesVehicleEnvelope(SettlementTravelMode mode)=>
        mode is SettlementTravelMode.Car or SettlementTravelMode.Motorcycle or SettlementTravelMode.HorseCart;
    /// <summary>Shared vehicle envelope: inside the authored settlement
     /// boundary, outside blocked water, and either within the carriageway +
    /// verge band of the nearest allowed road, inside an authored yard, or in
    /// open terrain explicitly enabled for this travel mode. The nearest road
    /// is the one CanTraverse already computed for this sample.</summary>
    private bool VehiclePolicyAllows(in SettlementPoint point,(SettlementGraphEdge Edge,SettlementPoint Point,double Distance)? nearest,
        CarTravelPolicy policy,bool allowOpenTerrain,out string reason)
    {
        if(policy.Boundary is { } boundary && !boundary.Contains(point.X,point.Z))
        {reason="За пределами разрешённой территории.";return false;}
        if(CarBlocked(point,policy))
        {reason="Дальше вода или обрыв; проехать нельзя.";return false;}
        if(allowOpenTerrain || nearest is { } road && road.Distance<=road.Edge.Width*.5+policy.VergeWidth)
        {reason="";return true;}
        if(CarYardContains(point,policy)){reason="";return true;}
        reason=nearest is null
            ? "Здесь нет проезда по дороге или открытому двору."
            : "Дальше нет проезда по дороге, обочине или открытому двору.";
        return false;
    }
    private bool CarYardContains(in SettlementPoint point,CarTravelPolicy policy)
    {
        var cells=_carYardCells;
        if(cells is null)return false;
        var key=CellKey((int)Math.Floor(point.X/CarYardCellSize),(int)Math.Floor(point.Z/CarYardCellSize));
        if(!cells.TryGetValue(key,out var indices))return false;
        foreach(var index in indices)
        {
            var lot=policy.Yards[index];
            var yaw=lot.YawDegrees*Math.PI/180.0;
            var fx=Math.Sin(yaw);var fz=Math.Cos(yaw);
            var dx=point.X-lot.CentreX;var dz=point.Z-lot.CentreZ;
            if(Math.Abs(dx*fz-dz*fx)<=lot.HalfX && Math.Abs(dx*fx+dz*fz)<=lot.HalfZ)return true;
        }
        return false;
    }
    private bool CarBlocked(in SettlementPoint point,CarTravelPolicy policy)
    {
        var bounds=_carBlockedBounds;
        for(var index=0;index<bounds.Length;index++)
        {
            var box=bounds[index];
            if(point.X<box.MinX||point.X>box.MaxX||point.Z<box.MinZ||point.Z>box.MaxZ)continue;
            if(InsidePolygon(policy.BlockedAreas[index],point))return true;
        }
        return false;
    }
    private static bool InsidePolygon(IReadOnlyList<SettlementPoint> polygon,in SettlementPoint point)
    {
        var inside=false;
        for(int i=0,j=polygon.Count-1;i<polygon.Count;j=i++)
        {
            var a=polygon[i];var b=polygon[j];
            if((a.Z>point.Z)!=(b.Z>point.Z)&&point.X<(b.X-a.X)*(point.Z-a.Z)/(b.Z-a.Z)+a.X)inside=!inside;
        }
        return inside;
    }
}
