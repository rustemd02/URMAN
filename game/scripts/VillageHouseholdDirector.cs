using System.Text.Json;
using Godot;
using Urman.Core.Narrative;
using FileAccess = Godot.FileAccess;

namespace Urman.Godot;

/// <summary>Presentation only: pooled household voices with a restorable logical schedule.</summary>
public partial class VillageHouseholdDirector : Node3D
{
    public const int SpillBudget = 6;
    public const int VoiceBudget = 4;
    public const int ClipBudget = 8;
    public const int PcmBudget = 2_000_000;
    public const int ExpectedMotifCount = 47;
    public const string CatalogPath = "res://content/world/act1_village_life.v1.json";
    private readonly List<Window> _windows = [];
    private readonly List<House> _houses = [];
    private readonly HashSet<ulong> _inhabitedOwners = new();
    private readonly SpotLight3D[] _lights = new SpotLight3D[SpillBudget];
    private readonly AudioStreamPlayer3D[] _voices = new AudioStreamPlayer3D[VoiceBudget];
    private readonly int[] _voiceHouses = [-1,-1,-1,-1];
    private readonly Dictionary<string, Clip> _clips = new(StringComparer.Ordinal);
    private Motif[] _motifs = [];
    private readonly RandomNumberGenerator _random = new();
    private readonly int[] _nearest = new int[SpillBudget];
    private readonly int[] _boundWindows = [-1,-1,-1,-1,-1,-1];
    private readonly int[] _spillRanks = [-1,-1,-1,-1,-1,-1];
    private readonly float[] _spillLevels = new float[SpillBudget];
    private readonly float[] _spillTargets = new float[SpillBudget];
    private readonly float[] _distances = new float[SpillBudget];
    private double _tick, _now, _nextEvent;
    private long _access;
    private int _clipBytes;
    public int WindowCount => _windows.Count;
    public int HouseCount => _houses.Count;
    public int MotifCount => _motifs.Length;
    public int LoadedClipCount => _clips.Count;
    public int LoadedPcmBytes => _clipBytes;
    public int PlayingVoiceCount => _voices.Count(v => v is not null && v.Playing);
    public int VisibleSpillCount => _lights.Count(l => l is not null && l.Visible);
    public int EventsStarted { get; private set; }
    internal bool IsScheduleInitialized { get; private set; }

    /// <summary>
    /// 1 = the authored ordinary living village; 0 = the village has gone
    /// quiet and hostile (fewer, softer household events; the sound-mood
    /// director raises its dread layer instead). Presentation only.
    /// </summary>
    public float Mood { get; set; } = 1f;

    public IReadOnlyList<string> MotifIds => _motifs.Select(m => m.Id).ToArray();

    public void Initialize(Node3D world)
    {
        if (_lights[0] is not null) return;
        _random.Randomize();
        var json = FileAccess.GetFileAsString(CatalogPath);
        _motifs = JsonSerializer.Deserialize<Catalog>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive=true })?.Events
            ?? throw new InvalidOperationException("Village household sound catalog missing");
        if (_motifs.Length != ExpectedMotifCount || _motifs.Select(m=>m.Id).Distinct().Count()!=ExpectedMotifCount
            || _motifs.Any(m=>!ResourceLoader.Exists(m.File) || m.Radius is <6 or >25 || m.MinWait<20 || m.MaxWait<m.MinWait))
            throw new InvalidOperationException("Invalid household event/catalog budgets");
        var owners = new Dictionary<ulong, House>();
        foreach (var pane in world.FindChildren("*",nameof(MeshInstance3D),true,false).OfType<MeshInstance3D>())
        {
            if (pane.Mesh is null || !pane.IsVisibleInTree()) continue;
            var name=pane.Name.ToString();
            var glass=name.Contains("Window",StringComparison.Ordinal) && name.Contains("Glass",StringComparison.Ordinal);
            if (pane.HasMeta("publicInteriorGlass") || (!glass && !pane.HasMeta("occupiedWindow"))) continue;
            var owner=ResidentialOwner(pane);
            if (owner is null) continue;
            // Bind after relocation/deferred suppression. Hidden kit copies do not
            // acquire sources; transparent glass in playable interiors stays intact.
            var identity=owner.GetPath().ToString();
            var glassMaterial=VillageWindowMaterials.For(identity);
            pane.MaterialOverride=glassMaterial;
            pane.SetMeta("occupiedWindow",true);
            pane.SetMeta("lightingRole","inhabited residential glass; shared warm curtains and frost");
            var bounds=pane.Mesh.GetAabb();
            var centre=pane.GlobalTransform*bounds.GetCenter();
            var normal=(pane.GlobalBasis*(bounds.Size.X<bounds.Size.Z ? Vector3.Right:Vector3.Back));
            normal.Y=0; normal=normal.Normalized();
            if (normal.Dot(centre-owner.GlobalPosition)<0) normal=-normal;
            // Match the glass shader's MODEL_MATRIX origin, not the mesh centre.
            var origin=pane.GlobalPosition;
            var phase=glassMaterial.GetShaderParameter("curtain_phase").AsSingle();
            var seed=origin.X*.327f+origin.Z*.583f+phase;
            seed-=Mathf.Floor(seed);
            var transmission=Mathf.Lerp(.12f,1f,Mathf.SmoothStep(.12f,.28f,seed));
            _windows.Add(new Window(pane, centre, normal, pane.GetPath().ToString(), transmission));
            if (!owners.TryGetValue(owner.GetInstanceId(),out var house))
            {
                house=new House(owner,identity,world.GetPathTo(owner).ToString(),centre-normal*.65f,centre+normal*.7f);
                owners.Add(owner.GetInstanceId(),house);
            }
        }
        _houses.AddRange(owners.Values.OrderBy(h=>h.Identity,StringComparer.Ordinal));
        foreach(var owner in owners.Keys)_inhabitedOwners.Add(owner);
        for (var i=0;i<_houses.Count;i++)
        {
            // Stable complete distribution, with runtime-random pauses. No reroll
            // on approach and no timer-based off-screen playback.
            _houses[i].Motif=i%_motifs.Length;
            _houses[i].Wait=2+(TimberHomeStyle.StableHash(_houses[i].Identity)%7);
        }
        for(var i=0;i<SpillBudget;i++)
        {
            var light=new SpotLight3D {Name=$"WindowSpill{i}",Visible=false,LightColor=Color.FromHtml("ffd3a1"),
                LightEnergy=.75f,SpotRange=4.9f,SpotAngle=65f,SpotAttenuation=1.6f,
                ShadowEnabled=GraphicsQuality.Preset=="high",LightSize=.12f,ShadowBias=.035f,
                DistanceFadeEnabled=true,DistanceFadeBegin=26f,DistanceFadeShadow=12f,DistanceFadeLength=8f};
            // Window spill shadows are a high-preset luxury (GraphicsQuality.Apply toggles the group).
            light.AddToGroup(GraphicsQuality.SoftShadowLampGroup);
            light.SetMeta("lightingRole","bounded nearest residential window spill");
            AddChild(light); _lights[i]=light;
        }
        AudioSettingsService.EnsureBuses();
        for(var i=0;i<VoiceBudget;i++)
        {
            var voice=new AudioStreamPlayer3D {Name=$"HouseholdVoice{i}",Autoplay=false,
                Bus=AudioSettingsService.AmbienceBus,MaxPolyphony=1,UnitSize=4,
                MaxDistance=25,AttenuationModel=AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                VolumeDb=-13,AttenuationFilterDb=-14};
            AddChild(voice); _voices[i]=voice;
        }
        SetMeta("windowCount",WindowCount); SetMeta("houseCount",HouseCount);
        SetMeta("eventTypes",MotifCount); SetMeta("presentationOnly",true);
        SetMeta("lightBudget",SpillBudget);SetMeta("voiceBudget",VoiceBudget);
        SetMeta("clipBudget",ClipBudget); SetMeta("pcmBudgetBytes",PcmBudget);
        GD.Print($"village-households: {HouseCount} homes, {WindowCount} warm panes, {MotifCount} events; budgets lights={SpillBudget}, voices={VoiceBudget}, clips={ClipBudget}, PCM={PcmBudget}");
        IsScheduleInitialized = true;
    }

    internal JsonElement CaptureScheduleSnapshot()
    {
        if (!IsScheduleInitialized) throw new InvalidOperationException("The household sound schedule is not initialized.");
        var snapshot = JsonSerializer.SerializeToElement(new
        {
            version = 1,
            rngState = _random.State,
            nextEventRemainingSeconds = Math.Max(0, _nextEvent - _now),
            tickRemainderSeconds = _tick,
            houses = _houses.Select(house => new
            {
                identity = house.ScheduleIdentity,
                motifId = _motifs[house.Motif].Id,
                waitSeconds = Math.Max(0, house.Wait)
            }).ToArray()
        });
        PhotoWorldState.ValidateHouseholdAudioSnapshot(snapshot);
        return snapshot;
    }

    internal void RestoreScheduleSnapshot(JsonElement snapshot)
    {
        PhotoWorldState.ValidateHouseholdAudioSnapshot(snapshot);
        if (!IsScheduleInitialized) throw new InvalidOperationException("The household sound schedule is not initialized.");
        var rngState = snapshot.GetProperty("rngState").GetUInt64();
        var tickRemainder = snapshot.GetProperty("tickRemainderSeconds").GetDouble();
        var nextEvent = _now + snapshot.GetProperty("nextEventRemainingSeconds").GetDouble();
        if (!double.IsFinite(nextEvent))
            throw new InvalidDataException("The restored household sound deadline must be finite.");
        var knownHouses = _houses.ToDictionary(house => house.ScheduleIdentity, StringComparer.Ordinal);
        var knownMotifs = _motifs.Select((motif, index) => (motif.Id, Index: index))
            .ToDictionary(motif => motif.Id, motif => motif.Index, StringComparer.Ordinal);
        var changes = new List<(House House, int Motif, double Wait)>();
        foreach (var record in snapshot.GetProperty("houses").EnumerateArray())
        {
            if (!knownHouses.TryGetValue(record.GetProperty("identity").GetString()!, out var house)) continue;
            var motif = knownMotifs.TryGetValue(record.GetProperty("motifId").GetString()!, out var index)
                ? index : house.Motif;
            changes.Add((house, motif, record.GetProperty("waitSeconds").GetDouble()));
        }

        StopVoices();
        _random.State = rngState;
        _nextEvent = nextEvent;
        _tick = tickRemainder;
        foreach (var change in changes)
        {
            change.House.Motif = change.Motif;
            change.House.Wait = change.Wait;
        }
    }

    /// <summary>The residential owner rule shared with the chimney smoke pool: a
    /// visible pane or chimney binds only to a dwelling, a facade or a neighbour
    /// facade, never to an outbuilding.</summary>
    public static Node3D? ResidentialOwner(Node node)
    {
        for(var parent=node.GetParent();parent is Node3D p;parent=p.GetParent())
        {
            var name=p.Name.ToString();
            if(name.EndsWith("_Dwelling",StringComparison.Ordinal)
                || name.Contains("DwellingFacade",StringComparison.Ordinal)
                || name.EndsWith("NeighborFacade",StringComparison.Ordinal)) return p;
            if(name.EndsWith("_Outbuilding",StringComparison.Ordinal)) return null;
        }
        return null;
    }

    // A playable interior has real transparent sashes. It is intentionally
    // absent from the fictitious window lights and recorded voice schedule.
    public bool IsInhabitedOwner(Node3D owner) => _inhabitedOwners.Contains(owner.GetInstanceId())
        || (owner.HasMeta("occupiedInterior")
            && owner.GetNodeOrNull<Node3D>(owner.GetMeta("occupiedInterior").AsString()) is not null);

    public void Tick(double delta,Vector3 viewer,Vector3 listener,bool audible,bool night)
    {
        AdvanceFlight(delta,viewer,audible && !night);
        _now+=Math.Min(delta,.5); _tick+=delta;
        if(!audible) StopVoices(); // Dialogue/prologue/pause/shelter/ending gate.
        AdvanceSpills(delta);
        if(_tick<.25) return;
        var elapsed=Math.Min(_tick,.5); _tick=0;
        VillageWindowMaterials.SetNight(VillageSeason.IsNight(night));
        UpdateSpills(viewer,VillageSeason.IsNight(night));
        if(!audible) return;
        // The deep-dread end of the sound-mood scale keeps the houses dark and
        // silent; only the sound-mood layers carry the village then.
        if(Mood<.15f) return;
        for(var slot=0;slot<VoiceBudget;slot++)
        {
            var index=_voiceHouses[slot];
            if(index<0) continue;
            var house=_houses[index]; var motif=_motifs[house.Motif];
            if(!_voices[slot].Playing || _voices[slot].GlobalPosition.DistanceSquaredTo(listener)>motif.Radius*motif.Radius
                || !house.Owner.IsVisibleInTree()) ReleaseVoice(slot);
        }
        int best=-1; float bestDistance=float.MaxValue;
        for(var i=0;i<_houses.Count;i++)
        {
            var house=_houses[i]; var motif=_motifs[house.Motif];
            if(night && motif.DayOnly || !night && motif.NightOnly) continue;
            var position=motif.Outdoor ? house.Outside:house.Inside;
            var distance=position.DistanceSquaredTo(listener);
            if(distance>motif.Radius*motif.Radius || !house.Owner.IsVisibleInTree()) continue;
            house.Wait-=elapsed;
            if(house.Wait<=0 && distance<bestDistance && !_voiceHouses.Contains(i)) {best=i;bestDistance=distance;}
        }
        if(best<0 || _now<_nextEvent) return;
        var available=Array.FindIndex(_voiceHouses,h=>h<0);
        if(available<0) return;
        StartEvent(best,available);
        _nextEvent=_now+2.5; // Prevent a chorus at a crossroads.
    }

    // Rooks crossing the village to roost. One silhouette mesh for the
    // entire flight. No simulated rigid bodies or extra light/shadow passes.
    private ShaderMaterial? _flightMaterial;
    private MeshInstance3D? _flight;
    private double _flightTime;
    private double _nextFlight = 5;
    private int _pass;

    private void AdvanceFlight(double delta, Vector3 viewer, bool outdoors)
    {
        if (!VillageSeason.Winter || !outdoors)
        {
            if (_flight is { Visible:true }) _flight.Visible=false;
            return;
        }
        _flightTime+=Math.Min(delta,.1);
        if (_flightTime < _nextFlight) return;
        float age=(float)(_flightTime-_nextFlight);
        if (age>26f)
        {
            if (_flight != null) _flight.Visible=false;
            _nextFlight=_flightTime+98+(_pass++*29)%65;
            return;
        }
        if (_flight == null)
        {
            _flight=BuildFlight();
            AddChild(_flight);
        }
        if (!_flight.Visible)
        {
            var heading=GetViewport().GetCamera3D()?.GlobalBasis.Z ?? Vector3.Back;
            heading.Y=0;
            if (heading.LengthSquared()<.01f) heading=Vector3.Back;
            heading=heading.Normalized();
            var origin=viewer-heading*58f;
            origin.Y=Math.Max(viewer.Y+18f,18f);
            _flight.GlobalTransform=new Transform3D(Basis.LookingAt(-heading,Vector3.Up),origin);
            _flight.Visible=true;
        }
        _flightMaterial!.SetShaderParameter("age",age);
    }

    private MeshInstance3D BuildFlight()
    {
        using var tool=new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        // Vertex colour encodes per-bird phase, lag and separation.
        for(int i=0;i<23;i++)
        {
            var seed=new Color((i*37%23)/23f,(i*7%23)/23f,(i*17%23)/23f,i/23f);
            void Tri(Vector3 a,Vector3 b,Vector3 c)
            {
                tool.SetColor(seed);
                tool.AddVertex(a);tool.AddVertex(b);tool.AddVertex(c);
            }
            foreach (int side in new[]{-1,1})
            {
                var breast=new Vector3(.16f,0,.052f*side);
                var hip=new Vector3(-.14f,0,.042f*side);
                var crown=new Vector3(.18f,.077f,0);
                var tail=new Vector3(-.32f,.012f,.074f*side);
                Tri(breast,hip,crown);
                Tri(breast,hip,new(0,-.076f,0));
                Tri(crown,breast,new(.29f,.015f,0));
                Tri(hip,tail,new(-.31f,.012f,0));
                Tri(hip,new(-.31f,.012f,0),new(.04f,0,0));
                var wrist=new Vector3(.13f,.02f,.30f*side);
                var elbow=new Vector3(-.098f,0,.26f*side);
                Tri(breast,hip,wrist);
                Tri(wrist,hip,elbow);
                for(int j=0;j<6;j++)
                {
                    float t=j/5f;
                    var tip=new Vector3(.095f-.259f*t,0,side*(.54f-.089f*t*t));
                    Tri(wrist.Lerp(elbow,Math.Max(0,t-.24f)),wrist.Lerp(elbow,Math.Min(1,t+.24f)),tip);
                }
            }
        }
        _flightMaterial=new ShaderMaterial { Shader=new Shader { Code="""
            shader_type spatial;
            render_mode unshaded, cull_disabled;
            uniform float age;
            void vertex(){
                vec4 s=COLOR;
                float t=age-12.+s.a*2.7;
                float beat=age*(23.+s.r*3.)+s.g*28.;
                float glide=smoothstep(-.86,-.18,sin(age*1.41+s.g*19.));
                float wing=abs(VERTEX.z);
                float bend=.14+glide*.86*sin(beat-1.6*wing);
                float bank=sin(t*.72+s.r*3.)*.38;
                float angle=sign(VERTEX.z)*bend+bank;
                VERTEX.yz=mat2(vec2(cos(angle),-sin(angle)),vec2(sin(angle),cos(angle)))*VERTEX.yz;
                VERTEX+=vec3(t*9.6+sin(t*.72+s.b*8.)*1.7,
                    2.4*sin(t*.48+s.a*2.)+s.g*5.+.035*cos(beat),
                    (s.b-.5)*16.+sin(t*.24+s.a)*5.);
            }
            void fragment(){ ALBEDO=vec3(.014,.019,.035); }
            """ }};
        return new MeshInstance3D { Name="RooksAtDusk",Mesh=tool.Commit(),Visible=false,
            MaterialOverride=_flightMaterial,CustomAabb=new Aabb(-160,-6,-18,320,18,36),
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off };
    }

    private void UpdateSpills(Vector3 viewer,bool night)
    {
        Array.Fill(_nearest,-1);Array.Fill(_distances,18f*18f);
        for(var i=0;i<_windows.Count;i++)
        {
            var w=_windows[i];
            var d=viewer.DistanceSquaredTo(w.Centre);
            if(d>=_distances[SpillBudget-1] || !w.Pane.IsVisibleInTree())continue;
            for(var slot=0;slot<SpillBudget;slot++)
            {
                if(d>=_distances[slot])continue;
                for(var j=SpillBudget-1;j>slot;j--) {_distances[j]=_distances[j-1];_nearest[j]=_nearest[j-1];}
                _distances[slot]=d;_nearest[slot]=i;break;
            }
        }
        // A change in distance order alone must never move a shadow projector.
        // Match retained panes first, then use idle lamps before fading old ones.
        var power=VillageSeason.Winter ? (night ? 2.45f : 2.1f) : (night ? 1.25f : .78f);
        for(var rank=0;rank<SpillBudget;rank++)
        {
            var index=_nearest[rank];
            if(index<0){_spillTargets[rank]=0f;continue;}
            var window=_windows[index];
            // Occupancy can change with the season. Read only the selected panes.
            var occupancy=1f;
            if(window.Pane.MaterialOverride is ShaderMaterial glass &&
                glass.GetShaderParameter("occupancy") is { VariantType: Variant.Type.Float } value)
                occupancy=Mathf.Clamp(value.AsSingle(),0f,1f);
            _spillTargets[rank]=power*window.Transmission*occupancy
                *(1f-Mathf.SmoothStep(12f,18f,Mathf.Sqrt(_distances[rank])));
        }
        Array.Fill(_spillRanks,-1);
        Span<bool> claimed=stackalloc bool[SpillBudget];
        claimed.Clear();
        for(var slot=0;slot<SpillBudget;slot++)
        {
            if(_boundWindows[slot]<0)continue;
            var rank=Array.IndexOf(_nearest,_boundWindows[slot]);
            if(rank<0)continue;
            _spillRanks[slot]=rank;
            claimed[rank]=true;
        }
        for(var rank=0;rank<SpillBudget && _nearest[rank]>=0;rank++)
        {
            if(claimed[rank])continue;
            var free=-1;
            for(var slot=0;slot<SpillBudget;slot++)
                if(_spillRanks[slot]<0 && (free<0 || _spillLevels[slot]<_spillLevels[free])) free=slot;
            if(free>=0)_spillRanks[free]=rank;
        }
    }

    private void AdvanceSpills(double delta)
    {
        if(delta<=0)return;
        var dt=(float)Math.Min(delta,.05);
        for(var slot=0;slot<SpillBudget;slot++)
        {
            var rank=_spillRanks[slot];
            var next=rank<0 ? -1 : _nearest[rank];
            var light=_lights[slot];
            var level=_spillLevels[slot];
            if(next!=_boundWindows[slot])
            {
                level=Mathf.MoveToward(level,0f,dt*16f);
                _spillLevels[slot]=level;
                light.LightEnergy=level;
                if(level>0f)continue;
                _boundWindows[slot]=next;
                if(next<0){light.Visible=false;continue;}
                var w=_windows[next];
                var position=w.Centre+w.Normal*.13f;
                light.GlobalPosition=position;
                light.LookAt(position+w.Normal+Vector3.Down*(VillageSeason.Winter ? .48f : .22f));
                var tint=Color.FromHtml("ffd3a1");
                if(VillageSeason.Winter && w.Pane.MaterialOverride is ShaderMaterial glass
                    && glass.GetShaderParameter("room_color") is { VariantType: Variant.Type.Color } room)
                    tint=tint.Lerp(room.AsColor(),.55f);
                light.LightColor=tint;
                light.SetMeta("sourcePane",w.Path);
                light.Visible=true;
            }
            if(next<0)continue;
            var target=_spillTargets[rank];
            if(level==target)continue;
            _spillLevels[slot]=Mathf.MoveToward(level,target,dt*11f);
            light.LightEnergy=_spillLevels[slot];
        }
    }

    private void StartEvent(int houseIndex,int slot)
    {
        var house=_houses[houseIndex];var motif=_motifs[house.Motif];
        var stream=GetClip(motif.File);
        if(stream is null) {house.Wait=30;return;}
        var voice=_voices[slot]; voice.Stream=stream;voice.GlobalPosition=motif.Outdoor?house.Outside:house.Inside;
        // Indoor motifs sit 3 dB lower and roll off harder, so a sound behind a
        // wall never reads louder than the same event in the open street.
        voice.VolumeDb=motif.VolumeDb+(motif.Outdoor?0f:-3f)+(Mood-1f)*8f;voice.MaxDistance=motif.Radius;
        voice.AttenuationFilterCutoffHz=motif.Outdoor?9000:1200;
        voice.AttenuationFilterDb=motif.Outdoor?-6f:-20f;
        voice.PitchScale=_random.RandfRange(.97f,1.03f);
        voice.SetMeta("eventId",motif.Id);voice.SetMeta("house",house.Identity);
        _voiceHouses[slot]=houseIndex;voice.Play();EventsStarted++;
        house.Wait=_random.RandfRange(motif.MinWait,motif.MaxWait)*(1f+(1f-Mood)*1.5f);
    }

    private AudioStream? GetClip(string path)
    {
        if(_clips.TryGetValue(path,out var hit)) {hit.Access=++_access;return hit.Stream;}
        // Exported PCKs retain the imported sample, not necessarily its source
        // WAV. ResourceLoader resolves that remap; count its decoded PCM size
        // rather than the smaller QOA payload so imported compression cannot
        // bypass the existing source-sized cache budgets.
        var stream=ResourceLoader.Load<AudioStreamWav>(path,cacheMode:ResourceLoader.CacheMode.Ignore)
            ??throw new InvalidDataException("Household WAV resource could not be loaded: "+path);
        var sampleFrames=Math.Ceiling((double)stream.GetLength()*stream.MixRate);
        var bytesPerFrame=(stream.Stereo?2L:1L)*(stream.Format==AudioStreamWav.FormatEnum.Format8Bits?1L:2L);
        var budgetLimit=Math.Min(PcmBudget,600_000);
        if(!double.IsFinite(sampleFrames) || sampleFrames<=0
            || sampleFrames>(budgetLimit-44L)/bytesPerFrame)
        {
            stream.Dispose();
            throw new InvalidOperationException("Household clip exceeded budget: "+path);
        }
        var bytes=checked((int)(sampleFrames*bytesPerFrame+44L));
        while(_clips.Count>=ClipBudget || _clipBytes+bytes>PcmBudget)
        {
            var oldest=_clips.Where(c=>!_voices.Any(v=>ReferenceEquals(v.Stream,c.Value.Stream)))
                .OrderBy(c=>c.Value.Access).FirstOrDefault();
            if(oldest.Value is null) {stream.Dispose();return null;}
            _clipBytes-=oldest.Value.Bytes;_clips.Remove(oldest.Key);oldest.Value.Stream.Dispose();
        }
        stream.LoopMode=AudioStreamWav.LoopModeEnum.Disabled;
        _clips.Add(path,new Clip(stream,bytes,++_access));_clipBytes+=bytes;return stream;
    }

    private void ReleaseVoice(int slot)
    {
        _voices[slot].Stop();_voices[slot].Stream=null;_voiceHouses[slot]=-1;
    }
    private void StopVoices()
    {
        for(var i=0;i<VoiceBudget;i++) if(_voiceHouses[i]>=0) ReleaseVoice(i);
    }
    public override void _ExitTree()
    {
        IsScheduleInitialized = false;
        if(_voices[0] is null)return;
        StopVoices();foreach(var clip in _clips.Values)clip.Stream.Dispose();_clips.Clear();_clipBytes=0;
    }
    private sealed record Window(MeshInstance3D Pane,Vector3 Centre,Vector3 Normal,string Path,float Transmission);
    private sealed class House(Node3D owner,string identity,string scheduleIdentity,Vector3 inside,Vector3 outside)
    {
        public Node3D Owner=owner;public string Identity=identity;public Vector3 Inside=inside,Outside=outside;
        public string ScheduleIdentity=scheduleIdentity;
        public int Motif;public double Wait;
    }
    private sealed class Clip(AudioStream stream,int bytes,long access)
    {
        public AudioStream Stream=stream;public int Bytes=bytes;public long Access=access;
    }
    private sealed record Catalog(Motif[] Events);
    private sealed record Motif(string Id,string Label,string File,bool Outdoor,bool DayOnly,float Radius,float VolumeDb,float MinWait,float MaxWait,bool NightOnly=false);
}
