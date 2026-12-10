using System.Diagnostics.CodeAnalysis;
using Questionable.Model.Questing;

namespace Questionable.Controller;

[RegisterSingleton]
internal sealed class QuestQueue(
    Configuration configuration,
    IDalamudPluginInterface pluginInterface,
    IPlayerState playerState,
    QuestFunctions questFunctions,
    QuestRegistry questRegistry,
    QuestValidator questValidator)
{
    private readonly Dictionary<ushort, string> _statuses = [];
    private readonly HashSet<ushort> _deferredQuests = [];
    private ulong _statusCharacter;

    public ulong CharacterId => playerState.ContentId;
    public IReadOnlyList<ushort> Entries =>
        configuration.QuestQueues.TryGetValue(CharacterId, out List<ushort>? entries) ? entries : [];

    public bool CanAdd(ElementId id) =>
        CharacterId != 0 && id is QuestId questId && !Entries.Contains(id.Value) && IsQueueable(questId);

    private bool IsQueueable(QuestId id) =>
        TryGetSupportedQuest(id, out _) && !IsFinished(id) && !questFunctions.IsQuestUnobtainable(id);

    private bool TryGetSupportedQuest(QuestId id, [NotNullWhen(true)] out Quest? quest) =>
        questRegistry.TryGetQuest(id, out quest) &&
        !quest.Root.Disabled &&
        !QuestFunctions.IsQuestRemoved(id) &&
        !questValidator.GetIssues(id).Any(issue => issue.Severity == EIssueSeverity.Error);

    public void Add(IEnumerable<ElementId> ids)
    {
        ulong characterId = CharacterId;
        if (characterId == 0)
            return;

        HashSet<ushort> seen = [.. Entries];
        List<ushort> added = ids.OfType<QuestId>()
            .Where(id => seen.Add(id.Value) && IsQueueable(id))
            .Select(id => id.Value)
            .ToList();
        if (added.Count == 0)
            return;

        if (!configuration.QuestQueues.TryGetValue(characterId, out List<ushort>? entries))
            configuration.QuestQueues[characterId] = entries = [];

        entries.AddRange(added);
        Save();
    }

    public void Remove(ushort id) => RemoveWhere(value => value == id);

    public void Remove(IEnumerable<ElementId> ids)
    {
        HashSet<ushort> questIds = ids.OfType<QuestId>().Select(id => id.Value).ToHashSet();
        RemoveWhere(questIds.Contains);
    }

    public void Clear() => RemoveWhere(_ => true);

    public void Move(ushort id, int destination)
    {
        if (!configuration.QuestQueues.TryGetValue(CharacterId, out List<ushort>? entries) ||
            destination < 0 || destination >= entries.Count)
            return;

        int source = entries.IndexOf(id);
        if (source < 0 || source == destination)
            return;

        entries.RemoveAt(source);
        entries.Insert(destination, id);
        Save();
    }

    private void RemoveWhere(Predicate<ushort> shouldRemove)
    {
        ulong characterId = CharacterId;
        if (!configuration.QuestQueues.TryGetValue(characterId, out List<ushort>? entries) ||
            entries.RemoveAll(shouldRemove) == 0)
            return;

        if (entries.Count == 0)
            configuration.QuestQueues.Remove(characterId);

        if (_statusCharacter == characterId)
        {
            _deferredQuests.RemoveWhere(shouldRemove);
            foreach (ushort id in _statuses.Keys.Where(id => shouldRemove(id)).ToArray())
                _statuses.Remove(id);
        }

        Save();
    }

    public bool IsFinished(ElementId id) =>
        !questFunctions.IsQuestAccepted(id) && questFunctions.IsQuestFinishedForPriorityRemoval(id);

    public void BeginRun()
    {
        _statusCharacter = CharacterId;
        _deferredQuests.Clear();
        _statuses.Clear();
    }

    public string? GetStatus(QuestId id)
    {
        if (!TryGetSupportedQuest(id, out _))
            return _L("No supported quest path");

        return _statusCharacter == CharacterId ? _statuses.GetValueOrDefault(id.Value) : null;
    }

    public void Defer(ushort id, string reason)
    {
        _deferredQuests.Add(id);
        _statuses[id] = reason;
    }

    public (Quest Quest, byte Sequence)? PickNext()
    {
        RemoveWhere(id => IsFinished(new QuestId(id)));
        foreach (ushort id in Entries)
        {
            if (_deferredQuests.Contains(id))
                continue;

            QuestId questId = new(id);
            if (!TryGetSupportedQuest(questId, out Quest? quest))
                continue;

            if (quest.Info.Level > playerState.Level ||
                (!questFunctions.IsQuestAccepted(questId) && !questFunctions.IsReadyToAcceptQuest(questId)))
            {
                _statuses[id] = _L("Quest requirements are not met");
                continue;
            }

            byte sequence = QuestFunctions.GetQuestProgressInfo(questId)?.Sequence ?? 0;
            if (quest.FindSequence(sequence) is not { Steps.Count: > 0 })
            {
                _statuses[id] = _L("No path for the current quest sequence");
                continue;
            }

            _statuses.Remove(id);
            return (quest, sequence);
        }

        return null;
    }

    private void Save() => pluginInterface.SavePluginConfig(configuration);
}
