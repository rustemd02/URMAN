using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Urman.Godot;

public sealed record VehicleRadioSegment(string Id,string Kind,string Language,string Title,string Transcript,
    string StreamPath,double DurationSeconds,string RightsStatus,string Provenance,
    string Origin="",string Acceptance="",string ModelLicense="",string RepeatsSegmentId="",string Sha256="")
{
    public bool IsSyntheticPreview => RightsStatus=="licensed-synthetic-preview"
        && Origin=="synthetic-preview" && ModelLicense=="MIT"
        && Acceptance=="preview-pending-listening-and-language-review" && Kind!="music";
    public bool IsRecordingRepeat => RightsStatus=="licensed-recording-repeat" && Origin=="recorded-music-repeat"
        && Acceptance=="reuses-existing-approved-recording" && Kind=="music" && !string.IsNullOrWhiteSpace(RepeatsSegmentId);
    public bool CanPlay => !string.IsNullOrWhiteSpace(Provenance)
        && (RightsStatus=="approved" || IsSyntheticPreview || IsRecordingRepeat);

    public bool HasValidRepeatSource(IReadOnlyList<VehicleRadioSegment> programme)
        => !IsRecordingRepeat || programme.Any(source=>source.Id==RepeatsSegmentId&&source.Id!=Id
            &&source.RightsStatus=="approved"&&source.Kind=="music"&&source.CanPlay
            &&source.StreamPath==StreamPath&&source.Provenance==Provenance&&source.Sha256==Sha256
            &&Sha256.Length==64&&source.Language==Language&&source.DurationSeconds==DurationSeconds);

    public static VehicleRadioSegment FromJson(JsonElement row)
    {
        string Text(string key)=>row.TryGetProperty(key,out var value)?value.GetString()??string.Empty:string.Empty;
        return new(Text("id"),Text("kind"),Text("language"),Text("title"),Text("transcript"),
            Text("streamPath"),row.GetProperty("durationSeconds").GetDouble(),Text("rightsStatus"),Text("provenance"),
            Text("origin"),Text("acceptance"),Text("modelLicense"),Text("repeatsSegmentId"),Text("sha256"));
    }
}

/// <summary>Stable segment IDs preserve playback when station data is reordered.</summary>
public sealed class VehicleRadioTimeline
{
    public IReadOnlyList<VehicleRadioSegment> Segments { get; }
    public int Index { get; private set; }
    public double Offset { get; private set; }
    public VehicleRadioSegment Current => Segments[Index];
    public VehicleRadioTimeline(IReadOnlyList<VehicleRadioSegment> segments)
    {
        if(segments.Count==0 || segments.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=segments.Count
            || segments.Any(x=>string.IsNullOrWhiteSpace(x.Id)||!double.IsFinite(x.DurationSeconds)||x.DurationSeconds<=0))
            throw new InvalidDataException("Radio programme needs unique IDs and positive finite durations.");
        Segments=segments;
    }
    public bool Advance(double seconds)
    {
        if(!double.IsFinite(seconds)||seconds<=0)return false;
        var crossed=Offset+seconds>=Current.DurationSeconds;Offset+=seconds;
        var total=Segments.Sum(segment=>segment.DurationSeconds);
        if(Offset>total)Offset%=total;
        for(var count=0;Offset>=Current.DurationSeconds&&count<=Segments.Count;count++)
        {Offset-=Current.DurationSeconds;Index=(Index+1)%Segments.Count;}
        return crossed;
    }
    public void Restore(string? id,double offset)
    {
        Index=0;var found=false;
        for(var i=0;i<Segments.Count;i++)if(Segments[i].Id==id){Index=i;found=true;break;}
        Offset=found&&double.IsFinite(offset)?Math.Clamp(offset,0,Math.Max(0,Current.DurationSeconds-.001)):0;
    }
}

/// <summary>
/// Car-radio playback uses a data programme per station, two local sources and
/// one saved station/segment/offset. A transcript is never substituted for a
/// missing voice file. Present recordings and explicitly licensed synthetic
/// previews share playback; their delivery and acceptance counts remain
/// distinct and are reported for the station that is actually tuned in.
/// </summary>
public partial class VehicleRadioPlayer : Node3D
{
    public const string StationPath="res://content/vehicles/avyl_radio.v1.json";
    /// <summary>The dial. The first entry is the station a new session tunes to.</summary>
    public static readonly string[] StationPaths=[
        StationPath,
        "res://content/vehicles/kirlay_archive_radio.v1.json"
    ];

    /// <summary>One tuned frequency: its own programme, sources and phase.</summary>
    private sealed class Station
    {
        public required string Id{get;init;}
        public required string DisplayName{get;init;}
        public required string Frequency{get;init;}
        public required VehicleRadioTimeline Timeline{get;set;}
        public required Dictionary<string,AudioStream?> Streams{get;init;}
        public int ProgrammedSegmentCount{get;init;}
        public int PlayableSegmentCount{get;init;}
        public int RecordedSegmentCount{get;init;}
        public int SyntheticPreviewCount{get;init;}
        public int RepeatedSegmentCount{get;init;}
        public int PersonalDemoCount{get;init;}
        // Phase kept per station so switching away and back resumes the same
        // point of the same programme instead of restarting it.
        public string? SavedSegmentId{get;set;}
        public double SavedOffset{get;set;}
    }

    private readonly AudioStreamPlayer3D[] _players=new AudioStreamPlayer3D[2];
    private readonly List<Station> _stations=[];
    private Station _station=null!;
    private int _active=-1;
    private bool _paused;
    private bool _native;
    private float _fade;
    private float _volume=.65f;
    public bool Enabled { get; private set; }
    public string Display => _station.Timeline.Current is { Origin: "personal-demo" } song
        ? $"{_station.DisplayName} · {song.Title}" : _station.DisplayName;
    /// <summary>Dial readout for the dashboard: the tuned frequency, or dashes when off.</summary>
    public string Tuning => Enabled ? _station.Frequency : "— —";
    public string CurrentStationId => _station.Id;
    public int StationIndex { get; private set; }
    public int StationCount => _stations.Count;
    public string CurrentSegmentId => _station.Timeline.Current.Id;
    public double SegmentOffset => _station.Timeline.Offset;
    /// <summary>The programme order actually being played on the tuned station.</summary>
    public IReadOnlyList<VehicleRadioSegment> ActiveProgramme => _station.Timeline.Segments;
    public int PlayableSegmentCount => _station.PlayableSegmentCount;
    public int RecordedSegmentCount => _station.RecordedSegmentCount;
    public int SyntheticPreviewCount => _station.SyntheticPreviewCount;
    public int RepeatedSegmentCount => _station.RepeatedSegmentCount;
    public int ProgrammedSegmentCount => _station.ProgrammedSegmentCount;
    public int MissingRecordingCount => ProgrammedSegmentCount-PlayableSegmentCount;

    public override void _Ready()
    {
        AudioSettingsService.EnsureBuses();_native=DisplayServer.GetName()!="headless";
        foreach(var path in StationPaths)
        {
            var station = LoadStation(path);
#if TOOLS
            if (_native && path == StationPath && LocalSongs() is { } songs)
                station = AuditionAvyl(station, songs);
#endif
            _stations.Add(station);
        }
        if(_stations.Count==0)throw new InvalidDataException("The dial has no stations.");
        _station=_stations[0];
        for(var i=0;i<2;i++)
        {
            _players[i]=new AudioStreamPlayer3D{Name="RadioSpeaker"+i,Bus=AudioSettingsService.AmbienceBus,
                UnitSize=2,MaxDistance=12,VolumeDb=-60,Autoplay=false};
            AddChild(_players[i]);
        }
        PublishStationMeta();
    }

#if TOOLS
    // Private listening in the source checkout only. Never read a path from
    // a save, modify the distribution manifest, or claim recording approval.
    internal static List<(VehicleRadioSegment Row, AudioStream Stream)>? LocalSongs()
    {
        if (!OS.HasFeature("editor") || DisplayServer.GetName() == "headless") return null;
        var folder = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".tools", "avyl-fm"));
        if (!Directory.Exists(folder)) return null;
        var songs = new List<(VehicleRadioSegment, AudioStream)>();
        foreach (var (id, name, language) in new[]
        {
            ("kara-urman", "Кара урман", "tt-RU"),
            ("peregon", "Один перегон", "ru-RU"),
            ("milash", "Кызыл Миләш", "tt-RU"),
            ("ramka", "За рамкой", "ru-RU"),
            ("cups", "Turn My Cup Around", "en")
        })
        {
            var file = new FileInfo(Path.Combine(folder, id + ".mp3"));
            if (!file.Exists || file.Length is <= 0 or > 4000000) continue;
            var stream = AudioStreamMP3.LoadFromFile(file.FullName);
            if (stream is null || stream.GetLength() is not (> 1 and < 120)) continue;
            songs.Add((new VehicleRadioSegment("local-" + id, "music", language, name, "", "",
                stream.GetLength(), "personal-only", "local Suno audition", "personal-demo"), stream));
        }
        return songs.Count == 0 ? null : songs;
    }

    private static Station AuditionAvyl(Station broadcast, List<(VehicleRadioSegment Row, AudioStream Stream)> songs)
    {
        // Keep the ident and short local bulletins, interleave the songs.
        // The archive remains available on the second frequency.
        var programme = new List<VehicleRadioSegment>();
        var streams = new Dictionary<string, AudioStream?>(StringComparer.Ordinal);
        var next = 0;
        foreach (var row in broadcast.Timeline.Segments)
        {
            if (row.Kind == "music" || !broadcast.Streams.TryGetValue(row.Id, out var stream) || stream is null) continue;
            programme.Add(row);
            streams.Add(row.Id, stream);
            if (next < songs.Count && row.Id is "avyl-ident" or "school-bus" or "village-photos" or "local-workshop" or "lost-glove")
            {
                var demo = songs[next++];
                programme.Add(demo.Row);
                streams.Add(demo.Row.Id, demo.Stream);
            }
        }
        for (; next < songs.Count; next++)
        {
            programme.Add(songs[next].Row);
            streams.Add(songs[next].Row.Id, songs[next].Stream);
        }
        return new Station
        {
            Id = broadcast.Id, DisplayName = broadcast.DisplayName, Frequency = broadcast.Frequency,
            Timeline = new(programme), Streams = streams, ProgrammedSegmentCount = programme.Count,
            PlayableSegmentCount = programme.Count, PersonalDemoCount = songs.Count,
            RecordedSegmentCount = programme.Count(row => row.RightsStatus == "approved"),
            SyntheticPreviewCount = programme.Count(row => row.IsSyntheticPreview)
        };
    }
#endif

    private static Station LoadStation(string path)
    {
        using var file=global::Godot.FileAccess.Open(path,global::Godot.FileAccess.ModeFlags.Read)
            ??throw new InvalidDataException("Radio programme is missing: "+path);
        using var document=JsonDocument.Parse(file.GetAsText());var root=document.RootElement;
        var segments=root.GetProperty("segments").EnumerateArray().Select(VehicleRadioSegment.FromJson).ToArray();
        // Validate the complete authored programme even while some deliveries
        // are pending. Its missing rows never become periods of silent playback.
        _=new VehicleRadioTimeline(segments);
        var streams=new Dictionary<string,AudioStream?>(StringComparer.Ordinal);
        var playable=0;var recorded=0;var previews=0;var repeats=0;
        foreach(var segment in segments)
        {
            if(!segment.HasValidRepeatSource(segments))
                throw new InvalidDataException("A repeated radio segment differs from its approved source: "
                    +path+":"+segment.Id);
            var stream=segment.CanPlay && !string.IsNullOrEmpty(segment.StreamPath)&&ResourceLoader.Exists(segment.StreamPath)
                ?ResourceLoader.Load<AudioStream>(segment.StreamPath):null;
            streams[segment.Id]=stream;
            if(stream is not null)
            {
                playable++;
                if(segment.IsSyntheticPreview)previews++;
                else if(segment.IsRecordingRepeat)repeats++;else recorded++;
            }
        }
        var audible=segments.Where(segment=>streams[segment.Id] is not null).ToArray();
        return new Station{
            Id=root.GetProperty("stationId").GetString()!,
            DisplayName=root.GetProperty("displayName").GetString()!,
            Frequency=root.TryGetProperty("frequencyMhz",out var mhz)&&mhz.TryGetDouble(out var value)
                ?value.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)
                :root.GetProperty("displayName").GetString()!,
            Timeline=new(audible.Length>0?audible:segments),
            Streams=streams,
            ProgrammedSegmentCount=segments.Length,
            PlayableSegmentCount=playable,
            RecordedSegmentCount=recorded,
            SyntheticPreviewCount=previews,
            RepeatedSegmentCount=repeats,
        };
    }

    /// <summary>
    /// Moves to the next frequency on the dial, keeping the current station's
    /// position so a later switch back resumes it. Playback restarts only when
    /// the radio is on, so tuning while off does not start audio.
    /// </summary>
    public bool NextStation()
    {
        if(_stations.Count<2)return false;
        RememberStationPhase();
        StopPlayers();
        StationIndex=(StationIndex+1)%_stations.Count;
        _station=_stations[StationIndex];
        _station.Timeline.Restore(_station.SavedSegmentId,_station.SavedOffset);
        PublishStationMeta();
        if(Enabled)StartCurrent();
        return true;
    }

    private void RememberStationPhase()
    {
        _station.SavedSegmentId=_station.Timeline.Current.Id;
        _station.SavedOffset=_station.Timeline.Offset;
    }

    private void PublishStationMeta()
    {
        SetMeta("stationId",_station.Id);SetMeta("stationDisplay",_station.DisplayName);
        SetMeta("stationIndex",StationIndex);SetMeta("stationCount",_stations.Count);
        SetMeta("playableRecordings",PlayableSegmentCount);
        SetMeta("recordedSegments",RecordedSegmentCount);SetMeta("syntheticPreviews",SyntheticPreviewCount);
        SetMeta("repeatedSegments",RepeatedSegmentCount);
        SetMeta("personalDemoCount",_station.PersonalDemoCount);
        SetMeta("missingRecordings",MissingRecordingCount);
        SetMeta("recordingStatus",$"station={_station.Id}; recorded={RecordedSegmentCount}; repeats={RepeatedSegmentCount}; synthetic-preview={SyntheticPreviewCount}; pending={MissingRecordingCount}; listening and language acceptance remain separate");
    }

    public void SetEnabled(bool enabled)
    {
        if(Enabled==enabled)return;Enabled=enabled;
        if(enabled)StartCurrent();else StopPlayers();
    }

    public void SetPaused(bool paused)
    {
        _paused=paused;
        foreach(var player in _players)if(player is not null)player.StreamPaused=paused;
    }

    public void SetVolume(float volume)=>_volume=float.IsFinite(volume)?Math.Clamp(volume,0,1):.65f;

    public override void _Process(double delta)
    {
        if(!Enabled||_paused)return;
        if(_station.Timeline.Advance(delta))StartCurrent();
        if(_active<0)return;
        _fade=Math.Min(1,_fade+(float)delta/.3f);
        // AmbientAudioDirector owns the transient voice attenuation on this bus.
        // Applying it here as well would double-duck the same radio signal.
        _players[_active].VolumeDb=Mathf.LinearToDb(Math.Max(.0001f,_volume*_fade*.42f));
        _players[1-_active].VolumeDb=Mathf.LinearToDb(Math.Max(.0001f,_volume*(1-_fade)*.42f));
        if(_fade>=1&&_players[1-_active].Playing)_players[1-_active].Stop();
    }

    private void StartCurrent()
    {
        var next=(_active+1)%2;_players[next].Stop();_players[next].Stream=_station.Streams[_station.Timeline.Current.Id];
        _active=next;_fade=0;
        if(_native&&_players[next].Stream is { } stream)
        {
            var seek=Math.Min(_station.Timeline.Offset,Math.Max(0,stream.GetLength()-.01));
            _players[next].Play((float)seek);_players[next].StreamPaused=_paused;
        }
        SetMeta("currentSegment",_station.Timeline.Current.Id);
        SetMeta("currentRecordingPresent",_players[next].Stream is not null);
    }

    private void StopPlayers()
    {foreach(var player in _players)if(player is not null)player.Stop();_active=-1;_fade=0;}

    public JsonObject Capture()
    {
        var phases=new JsonObject();
        foreach(var entry in _stations)
        {
            var current=ReferenceEquals(entry,_station);
            phases[entry.Id]=new JsonObject{
                ["segmentId"]=current?entry.Timeline.Current.Id:entry.SavedSegmentId??entry.Timeline.Current.Id,
                ["offsetSeconds"]=current||entry.SavedSegmentId is null?entry.Timeline.Offset:entry.SavedOffset};
        }
        return new JsonObject{["enabled"]=Enabled,["stationId"]=_station.Id,
            ["segmentId"]=_station.Timeline.Current.Id,
            ["offsetSeconds"]=_station.Timeline.Offset,["volume"]=_volume,["stationPhases"]=phases};
    }

    public void Restore(JsonElement? record)
    {
        if(_stations.Count==0)return;
        StopPlayers();Enabled=false;
        // A record without a station id is an older save: it belongs to the
        // first station, which is the one those sessions could tune to.
        var stationId=record is {} probe&&probe.ValueKind==JsonValueKind.Object
            &&probe.TryGetProperty("stationId",out var stored)&&stored.ValueKind==JsonValueKind.String
            ?stored.GetString():null;
        StationIndex=Math.Max(0,_stations.FindIndex(entry=>entry.Id==stationId));
        _station=_stations[StationIndex];
        foreach(var entry in _stations)entry.Timeline.Restore(null,0);
        _volume=.65f;
        if(record is {} value&&value.ValueKind==JsonValueKind.Object)
        {
            if(value.TryGetProperty("stationPhases",out var phases)&&phases.ValueKind==JsonValueKind.Object)
                foreach(var entry in _stations)
                    if(phases.TryGetProperty(entry.Id,out var phase)&&phase.ValueKind==JsonValueKind.Object
                        &&phase.TryGetProperty("segmentId",out var savedSegment)&&savedSegment.ValueKind==JsonValueKind.String
                        &&phase.TryGetProperty("offsetSeconds",out var savedOffset)&&savedOffset.ValueKind==JsonValueKind.Number
                        &&savedOffset.TryGetDouble(out var secondsOffset)&&double.IsFinite(secondsOffset))
                        entry.Timeline.Restore(savedSegment.GetString(),secondsOffset);
            // The original tuned-station fields remain authoritative for old
            // records and for records that also carry all station phases.
            var id=value.TryGetProperty("segmentId",out var segment)&&segment.ValueKind==JsonValueKind.String?segment.GetString():null;
            var offset=value.TryGetProperty("offsetSeconds",out var seconds)&&seconds.ValueKind==JsonValueKind.Number
                &&seconds.TryGetDouble(out var parsed)?parsed:0;
            _station.Timeline.Restore(id,offset);
            if(value.TryGetProperty("volume",out var volume)&&volume.ValueKind==JsonValueKind.Number
                &&volume.TryGetSingle(out var level))SetVolume(level);
            Enabled=value.TryGetProperty("enabled",out var enabled)&&enabled.ValueKind==JsonValueKind.True;
        }
        foreach(var entry in _stations)
        {entry.SavedSegmentId=entry.Timeline.Current.Id;entry.SavedOffset=entry.Timeline.Offset;}
        PublishStationMeta();
        if(Enabled)StartCurrent();
    }

    public override void _ExitTree(){StopPlayers();foreach(var player in _players)if(player is not null)player.Stream=null;_stations.Clear();}
}
