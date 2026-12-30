using System;

namespace BetterGenshinImpact.GameTask.AutoQuest;

/// <summary>每次启动单独创建状态，使用单调时钟，避免跨任务共享识别结果。@author liujunjie</summary>
internal sealed class QuestPolicy(string target)
{
    /// <summary>普通地面短程追踪的最大距离。</summary>
    private const int MaxMeters = 80;
    /// <summary>图标与屏幕中心允许的水平误差，单位为像素。</summary>
    private const int CenterTolerance = 65;
    /// <summary>连续两帧动作一致后才允许执行。</summary>
    private QuestAction _last = QuestAction.Wait;
    /// <summary>最后一次有效操作时刻。</summary>
    private TimeSpan _lastProgress;
    /// <summary>已经按下交互键，之后禁止继续移动。</summary>
    private bool _interacted;
    /// <summary>已确认剧情，之后只等待返回主界面。</summary>
    private bool _talking;
    /// <summary>本段已经观察到的最短距离。</summary>
    private int _best = int.MaxValue;
    /// <summary>累计刷新次数。</summary>
    private int _refreshes;
    /// <summary>未接近目标的移动次数。</summary>
    private int _stalls;
    /// <summary>累计转向次数。</summary>
    private int _turns;

    /// <summary>先检查超时，再做连续帧确认。等待时不会重复触发交互。</summary>
    internal QuestAction Next(QuestFrame frame, TimeSpan elapsed)
    {
        const int maxRefreshes = 2, maxStalls = 10, maxTurns = 14;
        if (string.IsNullOrWhiteSpace(target) || elapsed - _lastProgress >= TimeSpan.FromSeconds(_talking ? 240 : 8))
            return QuestAction.Stop;

        var action = Decide(frame);
        var stable = action == _last;
        _last = action;
        if (action == QuestAction.Wait || !stable)
            return QuestAction.Wait;

        // 同一回合只允许一次交互，剧情触发器只注册一次。
        switch (action)
        {
            case QuestAction.Interact:
                _interacted = true;
                break;
            case QuestAction.Dialogue:
                _talking = true;
                break;
            case QuestAction.Refresh:
                if (++_refreshes > maxRefreshes) return QuestAction.Stop;
                _last = QuestAction.Wait;
                break;
            case QuestAction.Turn:
                if (++_turns > maxTurns) return QuestAction.Stop;
                break;
            case QuestAction.Walk:
                if (frame.Meters is int meters && meters < _best)
                {
                    _best = meters;
                    _stalls = 0;
                }
                else if (++_stalls >= maxStalls) return QuestAction.Stop;
                break;
        }

        _lastProgress = elapsed;
        return action;
    }

    /// <summary>仅允许与任务目标同名的单个提示。途中意外剧情不接管。</summary>
    private QuestAction Decide(QuestFrame frame)
    {
        if (_talking) return frame.Main && !frame.Talk ? QuestAction.Finish : QuestAction.Wait;
        if (_interacted) return frame.Talk ? QuestAction.Dialogue : QuestAction.Wait;
        if (frame.Talk || !frame.Main || frame.Npc != target) return QuestAction.Wait;
        if (frame.Prompt) return frame.Interaction == target ? QuestAction.Interact : QuestAction.Wait;
        if (frame.Missing) return QuestAction.Refresh;
        if (frame.Meters is not (> 0 and <= MaxMeters)) return QuestAction.Wait;
        return Math.Abs(frame.Offset) > CenterTolerance ? QuestAction.Turn : QuestAction.Walk;
    }
}
