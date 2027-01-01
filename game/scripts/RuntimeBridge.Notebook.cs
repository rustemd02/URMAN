using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using Urman.Core.Runtime;

namespace Urman.Godot;

public partial class RuntimeBridge
{
    public const float MapExplorationCellSize = 18f;
    private const string MapExplorationPrefix = "notebook/map/explored/";
    private const string SchoolCopyRoute = "notebook/route/school-copy";
    private const int MaximumMapCell = 4096;
    private int _mapCheckpointRevision;

    public SettlementRegistry? NotebookSettlement =>
        (GetTree().GetFirstNodeInGroup("act1_connected_world") as Act1ConnectedWorld)?.AddressRegistry;

    // A photograph keeps the village zone as its return address. The player's
    // coordinates in the photograph have no correspondence to that map.
    internal bool CanExploreSettlementMap =>
        CurrentZoneId is "village_day" or "zirat_road" or "kara_urman_night"
        && ActiveSceneId is { } scene && scene != Main.NivaArrivalSceneId && !Main.IsPhotoWorldScene(scene);

    internal bool SchoolCopyRouteTracked => _kernel is not null && !IsPhotoBookProjectionDeferred
        && SelectWorldProps().TryGetProperty(SchoolCopyRoute, out var route) && route.ValueKind == JsonValueKind.Object
        && route.TryGetProperty("tracked", out var tracked) && tracked.ValueKind == JsonValueKind.True;

    internal async Task<bool> SetSchoolCopyRouteAsync(bool tracked)
    {
        if (_kernel is not { } session || IsPhotoBookProjectionDeferred || NeedsPhysicalRecovery) return false;
        return await DispatchWorldPropsAsync(new JsonArray(new JsonObject
            { ["propId"] = SchoolCopyRoute, ["tracked"] = tracked }))
            && ReferenceEquals(session, _kernel) && await SaveCheckpointAsync(force: true);
    }

    public static Vector2I MapExplorationCell(Vector3 position) => new(
        Mathf.FloorToInt(position.X / MapExplorationCellSize),
        Mathf.FloorToInt(position.Z / MapExplorationCellSize));

    public IReadOnlyList<Vector2I> ExploredMapCells()
    {
        if (_kernel is null) return [];
        var cells = new HashSet<Vector2I>();
        foreach (var prop in SelectWorldProps().EnumerateObject())
        {
            if (!prop.Name.StartsWith(MapExplorationPrefix, StringComparison.Ordinal)
                || prop.Value.ValueKind != JsonValueKind.Object
                || !prop.Value.TryGetProperty("explored", out var explored)
                || explored.ValueKind != JsonValueKind.True) continue;
            var key = prop.Name.AsSpan(MapExplorationPrefix.Length);
            var separator = key.IndexOf('/');
            if (separator <= 0 || separator == key.Length - 1
                || !int.TryParse(key[..separator], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var x)
                || !int.TryParse(key[(separator + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var z)
                || Math.Abs((long)x) > MaximumMapCell || Math.Abs((long)z) > MaximumMapCell) continue;
            cells.Add(new Vector2I(x, z));
        }
        return cells.OrderBy(cell => cell.X).ThenBy(cell => cell.Y).ToArray();
    }

    public async Task<bool> RememberMapExplorationCellAsync(Vector2I cell)
    {
        if (_kernel is null || Math.Abs((long)cell.X) > MaximumMapCell || Math.Abs((long)cell.Y) > MaximumMapCell
            || !CanExploreSettlementMap
            || CapturePlayTimeBlocks() != PlayTimeBlock.None
            || FindPlayer() is not { ModalOpen: false } player
            || MapExplorationCell(player.GlobalPosition) != cell)
            return false;
        var propId = MapExplorationPrefix + cell.X.ToString(CultureInfo.InvariantCulture)
            + "/" + cell.Y.ToString(CultureInfo.InvariantCulture);
        var props = SelectWorldProps();
        if (props.TryGetProperty(propId, out var prior) && prior.ValueKind == JsonValueKind.Object
            && prior.TryGetProperty("explored", out var explored) && explored.ValueKind == JsonValueKind.True)
            return true;
        var session = _kernel;
        // Only the map observes these cells. It updates upon success and reads
        // the saved set when opened. No NPC, prop or interaction has moved.
        if (!await CommitWorldPropsAsync(new JsonArray(new JsonObject
            { ["propId"] = propId, ["explored"] = true }), refreshWorld: false)
            || !ReferenceEquals(session, _kernel)) return false;
        QueueMapExplorationCheckpoint(session);
        return true;
    }

    private void QueueMapExplorationCheckpoint(RuntimeKernel session)
    {
        var revision = ++_mapCheckpointRevision;
        _ = SaveMapExplorationCheckpointAsync(session, revision);
    }

    private async Task SaveMapExplorationCheckpointAsync(RuntimeKernel session, int revision)
    {
        await ToSignal(GetTree().CreateTimer(5f), SceneTreeTimer.SignalName.Timeout);
        if (revision != _mapCheckpointRevision || !ReferenceEquals(session, SessionIdentity)
            || !CanExploreSettlementMap
            || CapturePlayTimeBlocks() != PlayTimeBlock.None
            || FindPlayer() is not { ModalOpen: false }) return;
        await SaveCheckpointAsync(force: true);
    }

    public IReadOnlyList<string> KnownAddressIds()
    {
        if (_kernel is null || NotebookSettlement is not { } registry) return [];
        var state = _kernel.SelectState();
        var knowledge = state.GetProperty("knowledge");
        var known = new HashSet<string>(LocatedAddressIds(), StringComparer.Ordinal);
        const string prefix = "urman.chapter1:knowledge/address-";
        foreach (var fact in knowledge.EnumerateObject())
        {
            if (fact.Name.StartsWith(prefix, StringComparison.Ordinal)
                && fact.Value.TryGetProperty("status", out var status) && status.GetString() == "confirmed"
                && registry.CanonicalAddressId("ADR-" + fact.Name[prefix.Length..].ToUpperInvariant()) is { } id) known.Add(id);
        }
        return known.OrderBy(id => registry.FormatAddress(id), StringComparer.CurrentCulture).ToArray();
    }

    public IReadOnlyList<string> LocatedAddressIds()
    {
        if (_kernel is null || NotebookSettlement is not { } registry) return [];
        // Hearing an address gives a lead. Its exact house and access point are
        // added to the sketch only after the player reads the physical plate.
        return SelectWorldProps().EnumerateObject()
            .Where(prop => prop.Name.StartsWith("address/", StringComparison.Ordinal)
                && prop.Value.TryGetProperty("read", out var read) && read.ValueKind == JsonValueKind.True)
            .Select(prop => registry.CanonicalAddressId(prop.Name[8..]))
            .Where(id => id is not null).Select(id => id!)
            .Distinct(StringComparer.Ordinal).OrderBy(id => registry.FormatAddress(id), StringComparer.CurrentCulture).ToArray();
    }

    public IReadOnlyList<ResolvedJournalEntry> NotebookAddresses()
    {
        if (NotebookSettlement is not { } registry) return [];
        var located = LocatedAddressIds().ToHashSet(StringComparer.Ordinal);
        var sources = JournalEntries();
        return KnownAddressIds().Select(id =>
        {
            var address = registry.Addresses[id];
            var street = registry.Streets[address.StreetId];
            var read = located.Contains(id);
            const string prefix = "urman.chapter1:knowledge/address-";
            var source = sources.FirstOrDefault(entry => entry.EntryId.StartsWith(prefix, StringComparison.Ordinal)
                && registry.CanonicalAddressId("ADR-" + entry.EntryId[prefix.Length..].ToUpperInvariant()) == id);
            var body = registry.FormatAddress(id) + "\n\n" + (source?.Body
                ?? (read ? "Прочитал адрес на табличке у этого дома." : "Адрес записан со слов собеседника."));
            body += "\n\nУлица: " + street.Tatar + " / " + street.Russian;
            return new ResolvedJournalEntry("notebook/address/" + id, "notebook/address/" + id,
                registry.FormatAddress(id), body, read ? "Адресная табличка" : source?.SourceTitle ?? "Разговор");
        }).ToArray();
    }

    public IReadOnlyList<ResolvedJournalEntry> NotebookPlaces()
    {
        var entries = JournalEntries();
        var places = new (string Id, string Title, string[] Facts)[]
        {
            ("arrival", "Остановка", ["discovery-arrival-"]),
            ("babai-yard", "Двор бабая", ["discovery-babai-yard-"]),
            ("babai-house", "Дом бабая и әби", ["discovery-house-"]),
            ("streets", "Улицы Кара-Урмана", ["discovery-main-street-", "discovery-connective-street-"]),
            ("outbuildings", "Сараи и настил", ["discovery-shed-", "discovery-underdeck-"]),
            ("fap", "ФАП", ["discovery-fap-"]),
            ("zirat-road", "Зиратская дорога", ["discovery-zirat-"]),
            ("kara-urman", "Кара-Урман", ["discovery-kara-"]),
            ("mosque", "Мечеть", ["mosque-visit"]),
            ("bathhouse", "Баня", ["bathhouse-condensation-observation"])
        };
        return places.Select(place =>
        {
            var found = entries.Where(entry => place.Facts.Any(fact => entry.EntryId.StartsWith(
                "urman.chapter1:knowledge/" + fact, StringComparison.Ordinal)))
                .DistinctBy(entry => entry.EntryId).ToArray();
            return found.Length == 0 ? null : new ResolvedJournalEntry(
                "notebook/place/" + place.Id, "notebook/place/" + place.Id, place.Title,
                string.Join("\n\n", found.Select(entry => entry.Title + "\n" + entry.Body)),
                "Найдено и записано на месте");
        }).Where(place => place is not null).Select(place => place!).ToArray();
    }

    public IReadOnlyList<ResolvedJournalEntry> NotebookPeople()
    {
        if (_kernel is null) return [];
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        var props = SelectWorldProps();
        foreach (var prop in props.EnumerateObject())
        {
            if (!prop.Name.StartsWith("notebook/person/", StringComparison.Ordinal)
                || !prop.Value.TryGetProperty("dialogueId", out var dialogue)
                || !prop.Value.TryGetProperty("nodeId", out var node)) continue;
            var first = _content.RequireDialogue(dialogue.GetString()!).Nodes[node.GetString()!];
            found.TryAdd(prop.Name["notebook/person/".Length..], ResolveText(first.TextId));
        }
        // Old saves already contain actual answered lines. Project those without
        // migrating them into a second conversation log or granting new knowledge.
        var state = _kernel.SelectState();
        if (state.TryGetProperty("dialogueChoices", out var choices))
        foreach (var row in choices.EnumerateArray())
        {
            var dialogueId = row.GetProperty("dialogueId").GetString()!;
            var nodeId = row.GetProperty("nodeId").GetString()!;
            if (!_content.RequireDialogue(dialogueId).Nodes.TryGetValue(nodeId, out var node)) continue;
            var role = node.SpeakerRole;
            if (role is "aidar" or "narrator" or "") continue;
            // Keep the first encounter until a saved reply gives Aidar something more specific.
            var memory = (dialogueId, row.TryGetProperty("choiceId", out var choice) ? choice.GetString() : null) switch
            {
                (ShuraleAnswerDialogue, "d07-02") =>
                    "Шурале стоял за спиной у фотографа. Вот на кого смотрели все трое.",
                ("urman.fullgame:dialogue/pw-gulsina-author", "record-authorship") =>
                    "«Ты мне в прошлый раз полголовы срезал. Дай-ка сюда». Так әби и сняла пустой стул.",
                ("urman.fullgame:dialogue/pw-mansur-film", "marat" or "river") =>
                    "Бабай хранит Маратову плёнку на компьютере, в «Семейных снимках».",
                (PhotoBankApproachPresence.AlsuBeforeW04DialogueId, "agree_to_show_view") =>
                    "Обещал Алсу снять наш дом с холма за рекой.",
                (PhotoBankApproachPresence.AlsuLeafDialogueId, "return-together") => ResolveText(node.TextId),
                ("urman.fullgame:dialogue/pw-home-epilogue", "leave-open") => ResolveText(node.TextId),
                _ => null
            };
            if (memory is not null) found[role] = memory;
            else if (!found.ContainsKey(role)) found.Add(role, ResolveText(node.TextId));
        }
        return found.Select(pair => new ResolvedJournalEntry("notebook/person/" + pair.Key, "notebook/person/" + pair.Key,
            DialogueUi.SpeakerName(pair.Key), pair.Value, "Личный разговор")).ToArray();
    }

    /// <summary>
    /// Projects saved PhotoWorlds provenance into the existing observations
    /// page. The kernel remains the only owner of facts and confirmed evidence.
    /// </summary>
    public IReadOnlyList<ResolvedJournalEntry> PhotoWorldKnowledgeEntries()
    {
        if (_kernel is null || !_content.HasPhotoWorlds) return [];
        var state = _kernel.SelectState();
        if (!state.TryGetProperty("photoworlds", out var photoWorlds)
            || photoWorlds.ValueKind != JsonValueKind.Object
            || !photoWorlds.TryGetProperty("facts", out var facts)
            || facts.ValueKind != JsonValueKind.Object)
            return [];

        const string reflectionSourceId = "urman.fullgame:interaction/pw-water-reflection";
        const string sketchDescription = "В отражении у трёх стоек виден край настила. Дальше он теряется за камышом.";

        const string commonRelationsFactId = "common_three_relations_seen";
        const string commonRelationsSourceId = "urman.fullgame:interaction/pw-common-three-places";
        var savedCommonRelationsObservation = facts.TryGetProperty(commonRelationsFactId, out var commonRelationsFact)
            && commonRelationsFact.ValueKind == JsonValueKind.Object
            && commonRelationsFact.TryGetProperty("sources", out var commonRelationsSources)
            && commonRelationsSources.ValueKind == JsonValueKind.Array
            && commonRelationsSources.EnumerateArray().Any(savedSource =>
                savedSource.ValueKind == JsonValueKind.Object
                && savedSource.TryGetProperty("sourceId", out var sourceId)
                && sourceId.ValueKind == JsonValueKind.String
                && StringComparer.Ordinal.Equals(sourceId.GetString(), commonRelationsSourceId));

        // The interaction label is a prompt. Only a matching saved fact and source
        // can replace it with what Aidar actually saw or did.
        static (string Title, string Text)? Observation(string fact, string source) => (fact, source) switch
        {
            ("forest_camera_back_seen", "urman.fullgame:interaction/pw-forest-group") =>
                ("У трёх стволов", "Из леса видны и жердь, и корень справа, как на снимке. Все трое смотрят мимо объектива."),
            ("forest_beyond_frame_seen", "urman.fullgame:interaction/pw-forest-photographer") =>
                ("За поворотом", "За поваленной сосной тропа идёт дальше. На снимке этого уже не видно."),
            ("forest_shurale_instructions_heard", "urman.fullgame:interaction/pw-forest-shurale") =>
                ("У корня", "Шурале держал ветку. Ремень сумки зацепился за корень."),
            ("forest_encounter_resolved", "urman.fullgame:interaction/pw-forest-bag-release") =>
                ("Старая сумка", "Ремень освободил. Сумку оставил возле корня."),
            ("water_reflection_relation_seen", reflectionSourceId) =>
                ("Отражение у мостков", sketchDescription),
            ("water_old_approach_seen", "urman.fullgame:interaction/pw-water-old-approach") =>
                ("Старый спуск", "За камышом ещё один спуск к воде. С мостков его не видно."),
            ("water_encounter_resolved", "urman.fullgame:interaction/pw-water-encounter") =>
                ("Дальние мостки", "Приподнял доску. Когда я поднял голову, у мостков стояла женщина. По пояс в воде."),
            ("water_damp_print", "urman.fullgame:interaction/pw-water-damp-print") =>
                ("Снимок мостков", "Уголок фотографии отсырел."),
            ("house_two_views_seen", "urman.fullgame:interaction/pw-house-two-views") =>
                ("Стул под яблоней", "От белой калитки яблоня слева от стула, как на снимке."),
            ("house_camera_position_seen", "urman.fullgame:interaction/pw-house-camera-position") =>
                ("Стул под яблоней", "У забора висит фотоаппарат. Кто должен был сесть на стул под яблоней?"),
            ("house_frame_seen", "urman.fullgame:interaction/pw-house-frame") =>
                ("Зарубка на раме", "Рядом вырезана буква «М»."),
            ("house_note_comparison_recorded", "urman.fullgame:interaction/pw-house-note-comparison") =>
                ("Буква «М»", "А я про Мансура бабая даже не подумал."),
            _ => null
        };

        var sourceEntries = new Dictionary<string, (string Title, string? Text, HashSet<string> Categories)>(StringComparer.Ordinal);
        foreach (var fact in facts.EnumerateObject())
        {
            if (fact.Value.ValueKind != JsonValueKind.Object
                || !fact.Value.TryGetProperty("sources", out var savedSources)
                || savedSources.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var savedSource in savedSources.EnumerateArray())
            {
                if (savedSource.ValueKind != JsonValueKind.Object
                    || !savedSource.TryGetProperty("sourceId", out var sourceIdValue)
                    || sourceIdValue.ValueKind != JsonValueKind.String
                    || string.IsNullOrWhiteSpace(sourceIdValue.GetString()))
                    continue;

                var sourceId = sourceIdValue.GetString()!;
                var source = DescribePhotoWorldSource(sourceId);
                var category = source.IsResolved
                    && savedSource.TryGetProperty("provenanceKind", out var provenanceValue)
                    && provenanceValue.ValueKind == JsonValueKind.String
                    ? PhotoWorldSourceCategory(provenanceValue.GetString()!, source.IsInsidePhotoWorld,
                        source.IsOriginResolved)
                    : "Источник знания не указан";

                if (!sourceEntries.TryGetValue(sourceId, out var entry))
                    entry = (source.Title, null, new HashSet<string>(StringComparer.Ordinal));
                entry.Categories.Add(category);
                if (Observation(fact.Name, sourceId) is { } note)
                    (entry.Title, entry.Text) = note;
                sourceEntries[sourceId] = entry;
            }
        }

        // The answer replaces the question here. Journal comparisons still
        // use the original sources, and the saved facts stay independent.
        if (sourceEntries.TryGetValue("urman.fullgame:interaction/pw-house-camera-position", out var camera)
            && camera.Text is not null)
            sourceEntries.Remove("urman.fullgame:interaction/pw-house-two-views");

        var entries = sourceEntries
            .OrderBy(pair => pair.Value.Title, StringComparer.CurrentCulture)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair =>
            {
                var categories = string.Join("; ",
                    pair.Value.Categories.OrderBy(category => category, StringComparer.CurrentCulture));
                var body = pair.Value.Text ?? string.Empty;
                IReadOnlyList<DocumentImageContent>? images = null;
                if (pair.Value.Text is not null && StringComparer.Ordinal.Equals(pair.Key, reflectionSourceId))
                {
                    images = [new DocumentImageContent(
                        "urman.fullgame:asset/w02-water-reflection-relation-sketch",
                        "res://assets/photoworlds/W02/water-reflection-relation-sketch.svg",
                        sketchDescription)];
                }
                if (savedCommonRelationsObservation
                    && StringComparer.Ordinal.Equals(pair.Key, commonRelationsSourceId))
                {
                    const string studyDescription = "Опушка с берёзами, излучина реки и бревенчатый дом на том берегу.";
                    body = facts.TryGetProperty("common_horizon_seen", out _)
                        ? "Сверху узнал наше крыльцо."
                        : "За речкой, между деревьями, видна крыша.";
                    images = [new DocumentImageContent(
                        "urman.fullgame:asset/w04-common-relations-study",
                        "res://assets/photoworlds/W04/common-relations-study.svg",
                        studyDescription)];
                }

                return new ResolvedJournalEntry(
                    "notebook/photoworlds/source/" + pair.Key,
                    pair.Key,
                    images is not null && pair.Key == commonRelationsSourceId ? "С холма" : pair.Value.Title,
                    body,
                    categories,
                    images);
            })
            // A saved source alone is not a notebook entry. Illustration-only
            // observations still belong here and in the family album.
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Body) || entry.Images is { Count: > 0 })
            .ToList();

        // Only the kernel's separately persisted confirmed status is shown.
        // Facts from inside a PhotoWorld never create or imply these cards.
        if (!photoWorlds.TryGetProperty("evidence", out var evidence)
            || evidence.ValueKind != JsonValueKind.Object)
            return entries;

        foreach (var evidenceRecord in evidence.EnumerateObject().OrderBy(item => item.Name, StringComparer.Ordinal))
        {
            if (evidenceRecord.Value.ValueKind != JsonValueKind.Object
                || !evidenceRecord.Value.TryGetProperty("status", out var status)
                || status.ValueKind != JsonValueKind.String
                || status.GetString() != "confirmed"
                || !evidenceRecord.Value.TryGetProperty("constituents", out var constituents)
                || constituents.ValueKind != JsonValueKind.Array)
                continue;

            var sourceLines = new List<string>();
            foreach (var constituent in constituents.EnumerateArray())
            {
                if (constituent.ValueKind != JsonValueKind.Object
                    || !constituent.TryGetProperty("kind", out var kindValue)
                    || kindValue.ValueKind != JsonValueKind.String
                    || !constituent.TryGetProperty("sourceId", out var sourceIdValue)
                    || sourceIdValue.ValueKind != JsonValueKind.String
                    || string.IsNullOrWhiteSpace(sourceIdValue.GetString()))
                    continue;

                var kind = kindValue.GetString()!;
                var sourceId = sourceIdValue.GetString()!;
                if (kind == "fact" && sourceId is "urman.fullgame:interaction/pw-house-camera-position"
                    or "urman.fullgame:interaction/pw-water-old-approach")
                    entries.RemoveAll(entry => entry.SourceId == sourceId);
                var source = DescribePhotoWorldSource(sourceId);
                var provenanceKind = constituent.TryGetProperty("provenanceKind", out var provenanceValue)
                    && provenanceValue.ValueKind == JsonValueKind.String
                    ? provenanceValue.GetString()!
                    : string.Empty;
                var category = source.IsResolved
                    ? PhotoWorldConstituentCategory(kind, provenanceKind, source.IsInsidePhotoWorld,
                        source.IsOriginResolved)
                    : "Источник знания не указан";
                // Describe only the sources actually used in this saved comparison.
                sourceLines.Add((kind, sourceId) switch
                {
                    ("fact", "urman.fullgame:interaction/pw-water-old-approach") =>
                        "На снимке за камышом нашёлся второй спуск.",
                    ("photo-acquired", "urman.fullgame:interaction/pw-bank-copy-source") =>
                        "На схеме из сельсовета у самой воды отмечены четыре доски.",
                    ("fact", "urman.fullgame:interaction/pw-winter-piles-inspected") =>
                        "Изо льда у первой сваи торчат обломки настила.",
                    ("fact", "urman.fullgame:interaction/pw-house-camera-position") =>
                        "Объектив направлен на пустой стул под яблоней.",
                    ("photo-back-read", "urman.fullgame:interaction/pw-photographer-photo-source") =>
                        "На обороте второго снимка написано «Снимала Гөлсинә».",
                    ("fact", "urman.fullgame:interaction/pw-gulsina-author-talk") =>
                        "Марат поставил тот стул для әби. Она побоялась, что он опять срежет ей полголовы, и забрала фотоаппарат.",
                    _ => category + " — " + source.Title
                });
            }

            if (sourceLines.Count == 0) continue;
            var entryId = "notebook/photoworlds/evidence/" + evidenceRecord.Name;
            var (title, sources) = evidenceRecord.Name switch
            {
                "E-BANK-OUTSIDE" => ("Спуск к мосткам", "Снимок, схема и сваи на берегу"),
                "E-PHOTOGRAPHER-OUTSIDE" => ("Кто снимал двор", "Снимок и рассказ әби"),
                _ => ("Что удалось проверить", "Независимые источники")
            };
            entries.Add(new ResolvedJournalEntry(
                entryId,
                entryId,
                title,
                string.Join(" ", sourceLines),
                sources,
                Status: "confirmed"));
        }

        return entries;
    }

    private (string Title, bool IsResolved, bool IsInsidePhotoWorld, bool IsOriginResolved)
        DescribePhotoWorldSource(string sourceId)
    {
        if (!_content.TryGetInteraction(sourceId, out var interaction))
            return ("Источник не подписан", false, false, false);

        string title;
        try
        {
            title = ResolveText(interaction.LabelTextId).Trim();
        }
        catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            return ("Источник не подписан", false, false, false);
        }

        if (string.IsNullOrWhiteSpace(title))
            return ("Источник не подписан", false, false, false);

        var insidePhotoWorld = false;
        var originResolved = false;
        if (_content.PhotoWorldDefinitions is { } catalog)
        {
            try
            {
                var scene = _content.RequireScene(interaction.SourceSceneId);
                originResolved = true;
                insidePhotoWorld = scene.EntryAnchorId is { } anchor
                    && catalog.Worlds.Any(world => StringComparer.Ordinal.Equals(world.AnchorId, anchor));
            }
            catch (KeyNotFoundException)
            {
                // A missing scene cannot establish an inside/outside category.
            }
        }

        return (title, true, insidePhotoWorld, originResolved);
    }

    private static string PhotoWorldSourceCategory(
        string provenanceKind,
        bool insidePhotoWorld,
        bool originResolved)
    {
        var description = provenanceKind switch
        {
            "family-conversation" or "character-conversation" => "Разговор",
            "character-response" => "Разговор",
            "family-authorship-confirmation" => "Семейный разговор",
            "shared-witness-conversation" => "Рассказ очевидца",
            "neighbor-consent" => "С разрешения хозяев",
            "source-reading" or "archive-source-reading" or "permissioned-source-reading"
                or "family-pc-source-reading" => "Из архива",
            "direct-photo-observation" => "Фотография",
            "one-shot-shared-world-event" => string.Empty,
            "independent-place-observation" or "independent-spatial-observation"
                or "direct-player-action" or "direct-world-observation" or "spatial-observation"
                or "one-shot-return-observation" or "household-object-observation" => string.Empty,
            _ => null
        };
        return description is null
            ? "Категория источника не указана"
            : PhotoWorldOriginLabel(description, insidePhotoWorld, originResolved);
    }

    private static string PhotoWorldConstituentCategory(
        string kind,
        string provenanceKind,
        bool insidePhotoWorld,
        bool originResolved)
    {
        if (kind == "fact") return PhotoWorldSourceCategory(provenanceKind, insidePhotoWorld, originResolved);
        var description = kind switch
        {
            "photo-acquired" => "Копия снимка",
            "photo-back-read" => "Оборот снимка",
            _ => null
        };
        return description is null
            ? "Категория источника не указана"
            : PhotoWorldOriginLabel(description, insidePhotoWorld, originResolved);
    }

    private static string PhotoWorldOriginLabel(string description, bool insidePhotoWorld, bool originResolved)
    {
        var place = originResolved ? (insidePhotoWorld ? "Внутри снимка" : "Вне снимка") : "Место не указано";
        return description.Length == 0 ? place : place + " · " + description;
    }

    private async Task RememberDialogueSpeakerAsync(string dialogueId, CompiledDialogueNodeContent node)
    {
        if (_kernel is null || node.SpeakerRole is "aidar" or "narrator" or "") return;
        var key = "notebook/person/" + node.SpeakerRole;
        if (SelectWorldProps().TryGetProperty(key, out _)) return;
        await DispatchWorldPropsAsync(new JsonArray(new JsonObject
        {
            ["propId"] = key, ["dialogueId"] = dialogueId, ["nodeId"] = node.Id
        }));
    }

    public async Task<bool> RememberAddressAsync(string addressId)
    {
        if (_kernel is null || NotebookSettlement is not { } registry
            || !registry.Addresses.ContainsKey(addressId)
            || FindPlayer() is not { } player || player.ModalOpen) return false;
        // A plate may be on the street-facing wall while the gate is around the
        // corner. Reading follows the actual focused plate, not the access point.
        var ray = player.GetNodeOrNull<RayCast3D>("Head/Camera3D/InteractionRay");
        if (ray is null) return false;
        ray.ForceRaycastUpdate();
        if (ray.GetCollider() is not InteractionTarget target
            || target.GetParent() is not AddressSignVisualComponent sign
            || sign.AddressId != addressId) return false;
        var camera = player.GetNodeOrNull<Camera3D>("Head/Camera3D");
        if (camera is null || !sign.IsVisibleInTree()
            || sign.GlobalBasis.Z.Normalized().Dot(camera.GlobalPosition - sign.GlobalPosition) <= .02f)
            return false;
        var props = SelectWorldProps();
        if (props.TryGetProperty("address/" + addressId, out var prior)
            && prior.TryGetProperty("read", out var read) && read.ValueKind == JsonValueKind.True) return true;
        if (!await DispatchWorldPropsAsync(new JsonArray(new JsonObject
            { ["propId"] = "address/" + addressId, ["read"] = true }))) return false;
        await SaveCheckpointAsync(force: true);
        return true;
    }

    public string PersonalNotebookText()
    {
        if (_kernel is null) return string.Empty;
        var props = SelectWorldProps();
        return props.TryGetProperty("notebook/personal", out var page) && page.TryGetProperty("text", out var text)
            ? text.GetString() ?? string.Empty : string.Empty;
    }

    public async Task<bool> SavePersonalNotebookAsync(string text)
    {
        if (_kernel is null || text.Length > 12000) return false;
        var session = _kernel;
        if (PersonalNotebookText() != text && !await DispatchWorldPropsAsync(new JsonArray(new JsonObject
            { ["propId"] = "notebook/personal", ["text"] = text }))) return false;
        if (!ReferenceEquals(session, _kernel)) return false;
        // An explicit write must report disk failure and permit retry even when
        // the previous attempt already committed the text to the runtime.
        return await SaveSlotAsync(CheckpointSlot) && ReferenceEquals(session, _kernel);
    }
}
