using Brutal.ImGuiApi;
using float2 = Brutal.Numerics.float2;

namespace OwlEditor;

internal sealed partial class Workspace
{
    // Keep only measurements. GPU resources and the physics scene are freed after each run.
    private sealed record StressRun(int Kind, int Width, PerfHistory History);
    private readonly List<StressRun> _runs = new();
    private StressRun _selectedRun = null!;
    private bool _showSummary;

    private void DrawStressSummary()
    {
        if (ImGui.Button("Новый тест"u8)) _showSummary = false;
        ImGui.SameLine();
        if (ImGui.Button("Экспорт CSV"u8)) SaveReport("Stress", _results);
        ImGui.SameLine();
        int passed = _runs.Count(x => x.History.Fps >= 60);
        ImGui.Text($"Завершено {_runs.Count} из {_runCount}   ·   60+ FPS: {passed}");
        ImGui.SeparatorText("Отчёт по нагрузке"u8);
        foreach (int width in StressScene.Widths)
        {
            var first = _runs.FirstOrDefault(x => x.Width == width);
            if (first == null) continue;
            bool active = _selectedRun.Width == width;
            if (ImGui.Button($"{width} × {width*9/16}"))
            {
                _selectedRun = _runs.FirstOrDefault(x => x.Width == width && x.Kind == _selectedRun.Kind) ?? first;
                active = true;
            }
            if (active) { ImGui.SameLine(); Gui.Colored(Gui.GoodColor,"●"); }
            ImGui.SameLine();
        }
        ImGui.NewLine();
        int selectedWidth = _selectedRun.Width;
        var baseline = _runs.Find(x => x.Width == selectedWidth && x.Kind == StressScene.ClassicMillion);
        var adaptive = _runs.Find(x => x.Width == selectedWidth && x.Kind == StressScene.AdaptiveMillion);
        if (baseline != null && adaptive != null && baseline.History.Fps > 0)
        {
            ImGui.Text($"1 млн сфер   ·   {baseline.History.Fps:F1} → {adaptive.History.Fps:F1} FPS   ·   ×{adaptive.History.Fps / baseline.History.Fps:F2}");
            Gui.Colored(Gui.Muted, "Авто: детализация по размеру на экране и кеш статических объектов.");
        }
        double max = Math.Max(60, _runs.Where(x => x.Width == selectedWidth).Max(x => x.History.Fps));
        var draw = ImGui.GetWindowDrawList();
        foreach (var run in _runs)
        {
            if (run.Width != selectedWidth) continue;
            float width = Math.Max(320,ImGui.GetContentRegionAvail().X);
            var p = ImGui.GetCursorScreenPos();
            var size = new float2(width,23);
            if (ImGui.InvisibleButton($"##result{run.Kind}",in size)) _selectedRun = run;
            var end = new float2(p.X+width,p.Y+23);
            if (run == _selectedRun || ImGui.IsItemHovered())
                draw.AddRectFilled(in p,in end,Gui.Rgba(.16f,.19f,.24f),4);
            var label = new float2(p.X+5,p.Y+3);
            draw.AddText(in label,Gui.Rgba(.94f,.95f,.97f),StressScene.Labels[run.Kind]);
            float left = p.X+185, span = width-291;
            var start = new float2(left,p.Y+6);
            var track = new float2(left+span,p.Y+17);
            draw.AddRectFilled(in start,in track,Gui.Rgba(.10f,.12f,.15f),3);
            double fps = run.History.Fps;
            var bar = new float2(left+Math.Max(2,span*(float)(fps/max)),p.Y+17);
            var color = fps >= 60 ? Gui.Rgba(.19f,.8f,.67f) : Gui.Rgba(1,.54f,.25f);
            draw.AddRectFilled(in start,in bar,color,3);
            var value = new float2(end.X-98,p.Y+3);
            draw.AddText(in value,color,$"{fps:F1} FPS");
        }
        Gui.Colored(Gui.Muted,"Выберите сценарий для подробностей. Оранжевый — ниже 60 FPS.");
        var h = _selectedRun.History;
        ImGui.SeparatorText("Время кадра"u8);
        ImGui.Text($"{StressScene.Labels[_selectedRun.Kind]}   ·   {selectedWidth} × {selectedWidth*9/16}   ·   {h.Count} кадров");
        if (ImGui.Button("Экспорт кадров выбранного теста"u8))
            SaveCaptureReport($"Stress-{_selectedRun.Kind}-{selectedWidth}", h);
        Stats(h, _stressSelection, true);
    }
}
