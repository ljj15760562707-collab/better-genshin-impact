using System;
using System.Collections.Generic;

namespace BetterGenshinImpact.GameTask.AutoQuest;

/// <summary>画面环境快照：窗口屏幕位置、客户区尺寸与 DPI 缩放，均来自 GameViewport 的实时查询。@author liujunjie</summary>
internal readonly record struct QuestDisplayState(int X, int Y, int Width, int Height, float DpiScale);

/// <summary>画面环境相对上一帧的变化项。@author liujunjie</summary>
[Flags]
internal enum QuestDisplayChange
{
    /// <summary>无变化。</summary>
    None = 0,
    /// <summary>窗口移动或切到另一块屏幕，原点变化。</summary>
    Moved = 1,
    /// <summary>客户区宽高变化。</summary>
    Resized = 2,
    /// <summary>显示器 DPI 缩放变化。</summary>
    Dpi = 4
}

/// <summary>相邻两帧画面环境有任意变化时要求丢弃旧帧、重新校验画幅后才能继续操作。@author liujunjie</summary>
internal sealed class QuestDisplayGuard
{
    private QuestDisplayState _last;

    /// <summary>以当前画面环境作为基准。</summary>
    public QuestDisplayGuard(QuestDisplayState initial) => _last = initial;

    /// <summary>比较本次快照并记录变化项；切屏时原点变化同样计为 Moved，不沿用旧坐标。</summary>
    public QuestDisplayChange Update(QuestDisplayState next)
    {
        var change = QuestDisplayChange.None;
        if (next.X != _last.X || next.Y != _last.Y) change |= QuestDisplayChange.Moved;
        if (next.Width != _last.Width || next.Height != _last.Height) change |= QuestDisplayChange.Resized;
        if (Math.Abs(next.DpiScale - _last.DpiScale) > 0.001f) change |= QuestDisplayChange.Dpi;
        _last = next;
        return change;
    }

    /// <summary>变化项的中文说明，用于日志定位是尺寸、位置或 DPI 变化。</summary>
    public static string Describe(QuestDisplayChange change)
    {
        if (change == QuestDisplayChange.None) return "无变化";
        var parts = new List<string>();
        if (change.HasFlag(QuestDisplayChange.Moved)) parts.Add("窗口位置或显示器");
        if (change.HasFlag(QuestDisplayChange.Resized)) parts.Add("窗口尺寸");
        if (change.HasFlag(QuestDisplayChange.Dpi)) parts.Add("DPI");
        return string.Join("、", parts);
    }
}
