using BetterGenshinImpact.Core.Recognition;
using BetterGenshinImpact.Core.Recognition.OCR;
using OpenCvSharp;
using BetterGenshinImpact.GameTask.Common.BgiVision;
using BetterGenshinImpact.GameTask.Common.Element.Assets;
using BetterGenshinImpact.GameTask.I18n;
using BetterGenshinImpact.GameTask.Model.Area;
using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace BetterGenshinImpact.GameTask.AutoQuest;

/// <summary>在同一张识别帧上获取任务、交互提示与标记，避免跨帧拼接。@author liujunjie</summary>
internal sealed class QuestVision(string language)
{
    /// <summary>任务目标文本规则。</summary>
    private readonly Regex _objective = LoadPattern(GameTextKeys.AutoQuest.Objective, language);
    /// <summary>标记旁的距离文本规则。</summary>
    private readonly Regex _distance = LoadPattern(GameTextKeys.AutoQuest.Distance, language);
    /// <summary>跨层目标不适合使用地面直线追踪。</summary>
    private readonly Regex _vertical = LoadPattern(GameTextKeys.AutoQuest.Vertical, language);

    /// <summary>限制游戏文本正则的单次匹配耗时。</summary>
    private static Regex LoadPattern(string key, string language) =>
        new(GameTextService.Instance.Get(key, language), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    /// <summary>同一任务栏同时出现多个对话目标时拒绝自动选择。</summary>
    internal string ParseObjective(string text)
    {
        if (_vertical.IsMatch(text)) return "";
        var matches = _objective.Matches(text);
        return matches.Count == 1 ? matches[0].Groups[1].Value : "";
    }

    /// <summary>交互栏的菱形图标与导航标记相似。存在 F 键时整帧禁止导航。</summary>
    internal static (int X, int Y)[] LocateMarkers(ImageRegion frame, QuestLayout layout) => LocateMarkers(frame, layout, out _);

    /// <summary>将同一帧分流到交互或导航，避免重复识别 F 键；两个搜索区都按布局锚点换算。</summary>
    internal static (int X, int Y)[] LocateMarkers(ImageRegion frame, QuestLayout layout, out int? promptY)
    {
        promptY = null;
        // 共享识别表的 ROI 仍是 1080p 绝对坐标，克隆后只覆盖 ROI，不改动共享缓存对象。
        if (QuestRegions.TryPrompt(layout, out var promptRoi, out _))
        {
            var promptRule = RecognitionAssets.Get("AutoPick", "F", frame).Clone();
            promptRule.RegionOfInterest = promptRoi;
            var prompts = Read(frame, promptRule);
            promptY = prompts.Length switch { 0 => null, 1 => prompts[0].Y, _ => -1 };
        }

        if (promptY.HasValue) return [];
        if (!QuestRegions.TryMarkerSearch(layout, out var markerRoi, out _)) return [];
        var markerRule = ElementRecognition.Get("QuestYellowPoint", frame).Clone();
        markerRule.RegionOfInterest = markerRoi;
        return Read(frame, markerRule).Select(point => (point.X, point.Y)).ToArray();
    }

    /// <summary>一个 F 键可对应多个选项，检查相邻行并要求唯一文字位于选中行；区域按锚点换算并裁剪。</summary>
    internal static string ReadInteraction(ImageRegion frame, QuestLayout layout, int centerY, IOcrService ocr)
    {
        if (!QuestRegions.TryOptions(layout, centerY, out var roi, out _)) return "";
        using var view = new Mat(frame.SrcMat, roi);
        var rows = ocr.OcrResult(view).Regions.ToArray();
        if (rows.Length != 1) return "";
        var box = rows[0].Rect.BoundingRect();
        // 裁剪后 F 行在区域内的相对位置随之变化，用同样的相对位置判断行差。
        if (Math.Abs(box.Y + box.Height / 2 - (centerY - roi.Y)) > QuestRegions.OptionToleranceOf(layout)) return "";
        return string.Concat(rows[0].Text.Where(c => !char.IsWhiteSpace(c)));
    }

    /// <summary>只识别单一目标。交互提示优先于移动，遇到多个候选不猜测；各区域按布局锚点换算。</summary>
    internal QuestFrame Observe(ImageRegion frame, QuestLayout layout)
    {
        if (Bv.IsInTalkUi(frame)) return new QuestFrame(Talk: true);
        if (!Bv.IsInMainUi(frame)) return new QuestFrame();

        if (!QuestRegions.TryObjective(layout, out var tracker, out _)) return new QuestFrame(Main: true);
        var lines = Read(frame, RecognitionObject.Ocr(tracker));
        var npc = ParseObjective(string.Concat(lines.Select(x => x.Text)));
        if (npc.Length == 0) return new QuestFrame(Main: true);
        var result = new QuestFrame(Npc: npc, Main: true);

        // 交互名称必须位于 F 键提示同行。
        var points = LocateMarkers(frame, layout, out var promptY);
        if (promptY is int y)
        {
            return result with { Prompt = true, Interaction = y > 0 ? ReadInteraction(frame, layout, y, OcrFactory.Paddle) : "" };
        }

        // 距离框锚定在标记位置；边缘安全裁剪或放弃，避免对屏幕外区域截图。
        if (points.Length != 1) return result with { Missing = points.Length == 0 };
        var point = points[0];
        var offset = point.X - layout.CenterX;
        if (!QuestRegions.TryDistance(layout, point.X, point.Y, out var box, out _))
            return result with { Missing = true, Offset = offset };
        var values = Read(frame, RecognitionObject.Ocr(box))
            .Select(row => _distance.Match(row.Text)).Where(match => match.Success).ToArray();
        int? meters = values.Length == 1 && int.TryParse(values[0].Groups[1].Value, out var m) ? m : null;
        return result with { Meters = meters, Offset = offset };
    }

    /// <summary>仅复制识别值，及时释放派生区域，不跨帧持有 OpenCV 资源。</summary>
    private static (int X, int Y, string Text)[] Read(ImageRegion frame, RecognitionObject rule)
    {
        var rows = frame.FindMulti(rule);
        try
        {
            return rows.Select(row => (row.X + row.Width / 2, row.Y + row.Height / 2,
                string.Concat(row.Text.Where(c => !char.IsWhiteSpace(c))))).ToArray();
        }
        finally
        {
            foreach (var row in rows) row.Dispose();
        }
    }
}
