using BetterGenshinImpact.Core.Recognition;
using BetterGenshinImpact.GameTask.Common.BgiVision;
using BetterGenshinImpact.GameTask.Common.Element.Assets;
using BetterGenshinImpact.GameTask.I18n;
using BetterGenshinImpact.GameTask.Model.Area;
using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace BetterGenshinImpact.GameTask.AutoQuest;

/// <summary>在同一张 1080p 截图上获取任务、交互提示与标记，避免跨帧拼接。@author liujunjie</summary>
internal sealed class QuestVision(string language)
{
    /// <summary>任务目标文本规则。</summary>
    private readonly Regex _objective = LoadPattern(GameTextKeys.AutoQuest.Objective, language);
    /// <summary>标记旁的距离文本规则。</summary>
    private readonly Regex _distance = LoadPattern(GameTextKeys.AutoQuest.Distance, language);

    /// <summary>限制游戏文本正则的单次匹配耗时。</summary>
    private static Regex LoadPattern(string key, string language) =>
        new(GameTextService.Instance.Get(key, language), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    /// <summary>同一任务栏同时出现多个对话目标时拒绝自动选择。</summary>
    internal string ParseObjective(string text)
    {
        var matches = _objective.Matches(text);
        return matches.Count == 1 ? matches[0].Groups[1].Value : "";
    }

    /// <summary>区分无标记和重复标记，仅前者允许刷新追踪。</summary>
    internal static (int X, int Y)[] LocateMarkers(ImageRegion frame) =>
        Read(frame, ElementRecognition.Get("QuestYellowPoint", frame))
            .Select(point => (point.X, point.Y)).ToArray();

    /// <summary>只识别单一目标。交互提示优先于移动，遇到多个候选不猜测。</summary>
    internal QuestFrame Observe(ImageRegion frame)
    {
        if (Bv.IsInTalkUi(frame)) return new QuestFrame(Talk: true);
        if (!Bv.IsInMainUi(frame)) return new QuestFrame();

        var lines = Read(frame, RecognitionObject.Ocr(0, 220, 650, 235));
        var npc = ParseObjective(string.Concat(lines.Select(x => x.Text)));
        if (npc.Length == 0) return new QuestFrame(Main: true);
        var result = new QuestFrame(Npc: npc, Main: true);

        // 交互名称必须位于 F 键提示同行。
        var prompts = Read(frame, RecognitionAssets.Get("AutoPick", "F", frame));
        if (prompts.Length > 1) return result with { Prompt = true };
        if (prompts.Length == 1)
        {
            var names = Read(frame, RecognitionObject.Ocr(1148, prompts[0].Y - 21, 340, 42));
            return result with { Prompt = true, Interaction = names.Length == 1 ? names[0].Text : "" };
        }

        // 搜索区预留 OCR 边距，避免对屏幕外区域截图。
        var points = LocateMarkers(frame);
        if (points.Length != 1) return result with { Missing = points.Length == 0 };
        var point = points[0];
        var values = Read(frame, RecognitionObject.Ocr(point.X - 70, point.Y - 65, 140, 140))
            .Select(row => _distance.Match(row.Text)).Where(match => match.Success).ToArray();
        int? meters = values.Length == 1 && int.TryParse(values[0].Groups[1].Value, out var m) ? m : null;
        return result with { Meters = meters, Offset = point.X - frame.Width / 2 };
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
