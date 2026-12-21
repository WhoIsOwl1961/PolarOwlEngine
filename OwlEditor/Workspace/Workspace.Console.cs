using Brutal.ImGuiApi;
using float2 = Brutal.Numerics.float2;
using float4 = Brutal.Numerics.float4;

namespace OwlEditor;

internal sealed partial class Workspace
{
    private readonly List<LogEntry> _logCopy = new();
    private readonly List<LogEntry> _logVisible = new();
    private readonly ImInputString _logFilter = new(64);
    private bool _showInfo = true;
    private bool _showWarnings = true;
    private bool _showErrors = true;
    private bool _autoScroll = true;
    private int _logVersion = -1;
    private int _selectedLog = -1;

    private void DrawConsole()
    {
        if (!ImGui.Begin("Консоль"u8))
        {
            ImGui.End();
            return;
        }

        if (ImGui.Button("Очистить"u8))
        {
            EditorLog.Clear();
            _selectedLog = -1;
        }
        ImGui.SameLine();
        ImGui.Checkbox("Сообщения"u8, ref _showInfo);
        ImGui.SameLine();
        ImGui.Checkbox($"Внимание ({EditorLog.WarningCount})", ref _showWarnings);
        ImGui.SameLine();
        ImGui.Checkbox($"Ошибки ({EditorLog.ErrorCount})", ref _showErrors);
        ImGui.SameLine();
        ImGui.Checkbox("Прокрутка"u8, ref _autoScroll);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(MathF.Max(80f, ImGui.GetContentRegionAvail().X));
        ImGui.InputTextWithHint("##log-filter"u8, "фильтр"u8, _logFilter);
        ImGui.Separator();

        // Список строк — только видимые рисуются (в журнале их может быть тысячи).
        string filter = _logFilter.ToString().Trim();
        bool changed = _logVersion != EditorLog.Version;
        _logVersion = EditorLog.Version;
        EditorLog.CopyTo(_logCopy);
        _logVisible.Clear();
        foreach (var entry in _logCopy)
        {
            bool shown = entry.Level switch
            {
                LogLevel.Error => _showErrors,
                LogLevel.Warning => _showWarnings,
                _ => _showInfo,
            };
            if (shown && (filter.Length == 0 || entry.Text.Contains(filter, StringComparison.OrdinalIgnoreCase)))
                _logVisible.Add(entry);
        }

        float2? childSize = new float2(0f, 0f);
        if (ImGui.BeginChild("##log"u8, in childSize, ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar))
        {
            float lineHeight = ImGui.GetTextLineHeightWithSpacing();
            float viewHeight = ImGui.GetContentRegionAvail().Y;
            int first = Math.Max(0, (int)(ImGui.GetScrollY() / lineHeight) - 1);
            int count = (int)(viewHeight / lineHeight) + 3;
            int last = Math.Min(_logVisible.Count, first + count);

            if (first > 0)
            {
                var skip = new float2(1f, first * lineHeight);
                ImGui.Dummy(in skip);
            }
            for (int i = first; i < last; i++)
                DrawLogLine(_logVisible[i], i);
            if (last < _logVisible.Count)
            {
                var rest = new float2(1f, (_logVisible.Count - last) * lineHeight);
                ImGui.Dummy(in rest);
            }

            if (_autoScroll && changed && ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - lineHeight * 4f)
                ImGui.SetScrollY(_logVisible.Count * lineHeight);
        }
        ImGui.EndChild();
        ImGui.End();
    }

    private void DrawLogLine(LogEntry entry, int index)
    {
        var color = entry.Level switch
        {
            LogLevel.Error => Gui.ErrorColor,
            LogLevel.Warning => Gui.WarningColor,
            _ => Gui.TextColor,
        };
        ImGui.PushID(index);
        ImGui.PushStyleColor(ImGuiCol.Text, in color);
        string text = entry.Text.Replace('\n', ' ');
        if (ImGui.Selectable($"{entry.Time:HH:mm:ss}  {text}", index == _selectedLog, ImGuiSelectableFlags.AllowDoubleClick))
        {
            _selectedLog = index;
            if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && entry.File is { } file && File.Exists(file))
                Shell.Open(file); // ошибка компиляции — открыть файл скрипта
        }
        ImGui.PopStyleColor(1);
        if (ImGui.BeginPopupContextItem())
        {
            if (ImGui.MenuItem("Копировать"u8))
                ImGui.SetClipboardText(entry.Text);
            if (entry.File is { } file && ImGui.MenuItem("Открыть файл"u8))
                Shell.Open(file);
            ImGui.EndPopup();
        }
        if (entry.Text.Contains('\n') && ImGui.IsItemHovered(ImGuiHoveredFlags.DelayShort))
            ImGui.SetTooltip(entry.Text);
        ImGui.PopID();
    }
}
