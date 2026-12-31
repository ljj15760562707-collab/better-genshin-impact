using OpenCvSharp;
using System;

namespace BetterGenshinImpact.GameTask.AutoQuest;

/// <summary>AutoQuest 任务栏、交互提示、相邻选项、目标标记和距离框的 1080p 参考区域与锚定规则。@author liujunjie</summary>
internal static class QuestRegions
{
    /// <summary>任务栏目标文本，贴左上角锚定，不随画幅上下移动。</summary>
    public static readonly Rect Objective = new(0, 220, 650, 235);

    /// <summary>F 键提示搜索区，以画面中心锚定，16:10 时随中心下移。</summary>
    public static readonly Rect Prompt = new(1090, 330, 60, 420);

    /// <summary>交互选项单行文字的参考左边界，按画面中心水平锚定。</summary>
    public const int OptionLeft = 1210;

    /// <summary>交互选项文字的参考宽度。</summary>
    public const int OptionWidth = 278;

    /// <summary>交互选项区域相对 F 键行的半高。</summary>
    public const int OptionHalfHeight = 96;

    /// <summary>交互选项文字行与 F 键允许的最大行差。</summary>
    public const int OptionTolerance = 21;

    /// <summary>目标标记搜索区相对帧边缘的参考留白，随画幅向边缘扩展。</summary>
    public const int MarkerInsetLeft = 300;

    /// <summary>目标标记搜索区上边距。</summary>
    public const int MarkerInsetTop = 75;

    /// <summary>目标标记搜索区右边距。</summary>
    public const int MarkerInsetRight = 300;

    /// <summary>目标标记搜索区下边距。</summary>
    public const int MarkerInsetBottom = 90;

    /// <summary>距离框相对标记中心的参考左偏移。</summary>
    public const int DistanceLeft = -70;

    /// <summary>距离框相对标记中心的参考上偏移。</summary>
    public const int DistanceTop = -65;

    /// <summary>距离框的参考宽度。</summary>
    public const int DistanceWidth = 140;

    /// <summary>距离框的参考高度。</summary>
    public const int DistanceHeight = 140;

    /// <summary>任务栏文本区域，贴左上角锚定；越界直接放弃。</summary>
    public static bool TryObjective(QuestLayout layout, out Rect mapped, out string message) =>
        layout.TryMapRect(Objective, QuestAnchor.TopLeft, out mapped, out message);

    /// <summary>F 键提示搜索区，以画面中心锚定；越界直接放弃。</summary>
    public static bool TryPrompt(QuestLayout layout, out Rect mapped, out string message) =>
        layout.TryMapRect(Prompt, QuestAnchor.Center, out mapped, out message);

    /// <summary>目标标记搜索区，按帧边缘保留参考留白，从而覆盖 16:10 上下扩展出的可见画面。</summary>
    public static bool TryMarkerSearch(QuestLayout layout, out Rect mapped, out string message)
    {
        var left = (int)Math.Round(MarkerInsetLeft * layout.Scale);
        var top = (int)Math.Round(MarkerInsetTop * layout.Scale);
        var right = (int)Math.Round(MarkerInsetRight * layout.Scale);
        var bottom = (int)Math.Round(MarkerInsetBottom * layout.Scale);
        var width = layout.FrameWidth - left - right;
        var height = layout.FrameHeight - top - bottom;
        if (width <= 0 || height <= 0)
        {
            mapped = default;
            message = $"标记搜索区边距 {left}/{top}/{right}/{bottom} 超过识别帧 {layout.FrameWidth}×{layout.FrameHeight}";
            return false;
        }

        mapped = new Rect(left, top, width, height);
        message = "";
        return true;
    }

    /// <summary>相邻选项文字区域：水平随画面中心，纵向锚定在 F 键所在行；边缘自动裁剪。</summary>
    public static bool TryOptions(QuestLayout layout, int promptY, out Rect mapped, out string message)
    {
        var x = layout.CenterX + (int)Math.Round((OptionLeft - QuestLayout.ReferenceWidth / 2d) * layout.Scale);
        var y = promptY - (int)Math.Round(OptionHalfHeight * layout.Scale);
        var width = (int)Math.Round(OptionWidth * layout.Scale);
        var height = (int)Math.Round(OptionHalfHeight * 2 * layout.Scale);
        return Clip(layout, new Rect(x, y, width, height), out mapped, out message);
    }

    /// <summary>标记旁的距离框，锚定在标记位置；靠近边缘时裁剪，完全在帧外则放弃。</summary>
    public static bool TryDistance(QuestLayout layout, int markerX, int markerY, out Rect mapped, out string message)
    {
        var x = markerX + (int)Math.Round(DistanceLeft * layout.Scale);
        var y = markerY + (int)Math.Round(DistanceTop * layout.Scale);
        var width = (int)Math.Round(DistanceWidth * layout.Scale);
        var height = (int)Math.Round(DistanceHeight * layout.Scale);
        return Clip(layout, new Rect(x, y, width, height), out mapped, out message);
    }

    /// <summary>选项文字行差容差，按识别帧比例换算。</summary>
    public static double OptionToleranceOf(QuestLayout layout) => Math.Round(OptionTolerance * layout.Scale);

    /// <summary>把候选区域裁剪到识别帧内；完全在帧外时放弃并说明原因。</summary>
    public static bool Clip(QuestLayout layout, Rect candidate, out Rect mapped, out string message)
    {
        var left = Math.Max(0, candidate.X);
        var top = Math.Max(0, candidate.Y);
        var right = Math.Min(layout.FrameWidth, candidate.X + candidate.Width);
        var bottom = Math.Min(layout.FrameHeight, candidate.Y + candidate.Height);
        if (right <= left || bottom <= top)
        {
            mapped = default;
            message = $"区域 {candidate} 完全位于 {layout.FrameWidth}×{layout.FrameHeight} 识别帧之外，已放弃";
            return false;
        }

        mapped = new Rect(left, top, right - left, bottom - top);
        message = mapped == candidate
            ? ""
            : $"区域 {candidate} 超出 {layout.FrameWidth}×{layout.FrameHeight} 识别帧，已安全裁剪为 {mapped}";
        return true;
    }
}
