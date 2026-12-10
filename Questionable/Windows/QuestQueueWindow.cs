using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Questionable.Model.Questing;
using Questionable.Windows.Common;
using Questionable.Windows.Common.Ui;

namespace Questionable.Windows;

[RegisterSingleton]
internal sealed class QuestQueueWindow : LWindow
{
    private readonly QuestQueue _queue;
    private readonly QuestController _controller;
    private readonly QuestData _questData;
    private readonly JournalProgressWindow _journal;

    public QuestQueueWindow(QuestQueue queue, QuestController controller, QuestData questData,
        JournalProgressWindow journal)
        : base(_L("Quest Queue") + "###QuestionableQuestQueue")
    {
        _queue = queue;
        _controller = controller;
        _questData = questData;
        _journal = journal;
        Size = new Vector2(500, 380);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new(375, 175) };
    }

    public override void DrawContent()
    {
        if (_queue.CharacterId == 0)
        {
            ImGui.TextWrapped(_L("Log in to view your character's Quest Queue."));
            return;
        }

        if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.BookBookmark, _L("Journal Progress")))
            _journal.IsOpenAndUncollapsed = true;

        ImGui.SameLine();
        if (_controller.IsRunningQuestQueue)
        {
            if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Stop, _L("Stop")))
                _controller.StopAllDueToConditionFailed("UI stop");
        }
        else
        {
            using var disabled = ImRaii.Disabled(_queue.Entries.Count == 0 || _controller.IsRunning);
            if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Play, _L("Run Queue")))
                _controller.StartQuestQueue();
        }

        if (_queue.Entries.Count == 0)
        {
            ImGui.TextWrapped(_L("Right-click a quest or group in Journal Progress to queue supported quests."));
            return;
        }

        ImGui.SameLine();
        if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Trash, _L("Clear")))
            ImGui.OpenPopup("ClearQuestQueue");
        using (var popup = ImRaii.Popup("ClearQuestQueue"))
        {
            if (popup)
            {
                if (ImGui.MenuItem(_L("Remove all queued quests")))
                    _queue.Clear();
            }
        }

        List<ushort> entries = [.. _queue.Entries];
        using var table = ImRaii.Table("QueuedQuests", 2,
            ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp);
        if (!table)
            return;

        ImGui.TableSetupColumn(_L("Quest"), ImGuiTableColumnFlags.WidthStretch);
        float controlsWidth = 3 * ImGui.GetFrameHeight() + 2 * ImGui.GetStyle().ItemSpacing.X;
        ImGui.TableSetupColumn(_L("Order"), ImGuiTableColumnFlags.WidthFixed, controlsWidth);
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();
        for (int index = 0; index < entries.Count; index++)
            DrawQuest(entries[index], index, entries.Count);
    }

    private unsafe void DrawQuest(ushort id, int index, int count)
    {
        using var rowId = ImRaii.PushId(id);
        QuestId questId = new(id);
        string name = _questData.TryGetQuestInfo(questId, out IQuestInfo? info) ? info.Name : id.ToString(CultureInfo.InvariantCulture);

        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextWrapped($"{index + 1}. {name}");

        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            ImGui.OpenPopup("QueueQuestActions");
        if (ImGui.BeginDragDropSource(ImGuiDragDropFlags.SourceAllowNullId))
        {
            ImGui.SetDragDropPayload("QST_QUEST_QUEUE", new ReadOnlySpan<byte>(&id, sizeof(ushort)), ImGuiCond.Once);
            ImGui.TextUnformatted(name);
            ImGui.EndDragDropSource();
        }

        if (ImGui.BeginDragDropTarget())
        {
            ImGuiPayloadPtr payload = ImGui.AcceptDragDropPayload("QST_QUEST_QUEUE");
            if (!payload.IsNull && payload.DataSize == sizeof(ushort))
                _queue.Move(*(ushort*)payload.Data, index);

            ImGui.EndDragDropTarget();
        }

        using (var popup = ImRaii.Popup("QueueQuestActions"))
        {
            if (popup)
            {
                if (ImGui.MenuItem(_L("Move to top"), enabled: index > 0))
                    _queue.Move(id, 0);
                if (ImGui.MenuItem(_L("Move to bottom"), enabled: index < count - 1))
                    _queue.Move(id, count - 1);
                if (ImGui.MenuItem(_L("Remove from Quest Queue")))
                    _queue.Remove(id);
            }
        }

        if (_controller.ActiveQueueQuest == questId)
            ImGui.TextColored(QstTheme.Accent, _L("Running"));
        else if (_queue.GetStatus(questId) is { } status)
            ImGui.TextColoredWrapped(QstTheme.Amber, status);

        ImGui.TableNextColumn();
        using (ImRaii.Disabled(index == 0))
        {
            if (QstWidgets.RailButton(FontAwesomeIcon.ArrowUp, _L("Move up")))
                _queue.Move(id, index - 1);
        }

        ImGui.SameLine();
        using (ImRaii.Disabled(index == count - 1))
        {
            if (QstWidgets.RailButton(FontAwesomeIcon.ArrowDown, _L("Move down")))
                _queue.Move(id, index + 1);
        }

        ImGui.SameLine();
        if (QstWidgets.RailButton(FontAwesomeIcon.Times, _L("Remove from Quest Queue")))
            _queue.Remove(id);
    }
}
