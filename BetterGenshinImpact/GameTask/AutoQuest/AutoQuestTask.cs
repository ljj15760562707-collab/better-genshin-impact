using BetterGenshinImpact.Core.Config;
using BetterGenshinImpact.Core.Input;
using BetterGenshinImpact.Core.Simulator.Extensions;
using BetterGenshinImpact.GameTask.AutoGeniusInvokation.Exception;
using BetterGenshinImpact.GameTask.AutoSkip;
using BetterGenshinImpact.GameTask.Common;
using BetterGenshinImpact.GameTask.Runtime;
using BetterGenshinImpact.GameTask.SoloTask;
using Microsoft.Extensions.Logging;
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using static BetterGenshinImpact.GameTask.Common.TaskControl;

namespace BetterGenshinImpact.GameTask.AutoQuest;

/// <summary>单段对话独立任务。仅接管由本次交互触发的剧情。@author liujunjie</summary>
[SoloTaskInfo(TaskId, "主线短程追踪与对话", Group = "工具", Order = 490, Scopes = SoloTaskScopes.Standalone)]
public sealed class AutoQuestTask(GameRuntime runtime, AllConfig config) : ISoloTask<AutoQuestParam, NoData>
{
    /// <summary>独立任务注册和界面按钮共用的标识。</summary>
    public const string TaskId = "auto_quest";

    /// <summary>每次启动后校验语言和输入，确保异常或取消时释放任务专属剧情租约。</summary>
    public async Task<SoloTaskResult<NoData>> RunAsync(AutoQuestParam param, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(param);
        var name = param.Npc?.Trim() ?? "";
        if (param.Execute && name.Length is < 1 or > 12)
            return SoloTaskResult.Failed("invalid_npc", "执行模式请填写一个有效的 NPC 名称");
        var language = config.OtherConfig.GameCultureInfoName;
        if (language != "zh-Hans")
            return SoloTaskResult.Skipped("unsupported_language", "当前仅支持简体中文游戏界面");

        // 固定帧间隔，避免连续截图造成重复输入。
        const int tickMs = 350, previewSeconds = 30, executionSeconds = 300;
        var limit = TimeSpan.FromSeconds(param.Execute ? executionSeconds : previewSeconds);
        var clock = Stopwatch.StartNew();
        var policy = new QuestPolicy(name);
        var vision = new QuestVision(language);
        QuestFrame? previous = null;
        QuestFrame? lastFrame = null;
        QuestLayout? layout = null;
        QuestDisplayGuard? display = null;
        IDisposable? dialogue = null;
        try
        {
            while (clock.Elapsed < limit)
            {
                await runtime.Delay(tickMs, ct);
                QuestFrame frame;
                using (var capture = runtime.CaptureToRectArea())
                {
                    // 读取游戏客户区、屏幕位置与实际识别帧，集中校验画幅；无有效画面或未适配时说明原因并退出。
                    var viewport = runtime.Window.Viewport;
                    var state = new QuestDisplayState(viewport.ScreenRect.X, viewport.ScreenRect.Y,
                        viewport.Width, viewport.Height, viewport.DpiScale);
                    var change = display?.Update(state) ?? QuestDisplayChange.None;
                    if (!QuestLayout.TryCreate(state.Width, state.Height, capture.Width, capture.Height,
                            out var current, out var reasonCode, out var message))
                    {
                        if (param.Execute) ReleaseKeys();
                        Logger.LogWarning("{Reason}", QuestPreview.Refused(reasonCode, message));
                        return SoloTaskResult.Skipped(reasonCode, $"{message}；{QuestLayout.AllowedSummary}");
                    }

                    // 16:10 等未校准画幅只开放预览，执行前直接拒绝，避免按未校准锚点操作键鼠。
                    if (!current.TryAuthorize(param.Execute, out var modeCode, out var modeMessage))
                    {
                        Logger.LogWarning("{Reason}", QuestPreview.Refused(modeCode, modeMessage));
                        return SoloTaskResult.Skipped(modeCode, modeMessage);
                    }

                    if (layout is null)
                    {
                        layout = current;
                        display = new QuestDisplayGuard(state);
                        Logger.LogInformation(
                            "识别画幅 客户区 {ClientWidth}×{ClientHeight} → 识别帧 {FrameWidth}×{FrameHeight}（{Aspect}），中心 ({CenterX},{CenterY})，上下留白 {MarginY}；{Allowed}",
                            current.ClientWidth, current.ClientHeight, current.FrameWidth, current.FrameHeight,
                            current.Aspect, current.CenterX, current.CenterY, current.MarginY, QuestLayout.AllowedSummary);
                    }
                    else if (change != QuestDisplayChange.None || layout.FrameWidth != current.FrameWidth
                             || layout.FrameHeight != current.FrameHeight || layout.ClientWidth != current.ClientWidth
                             || layout.ClientHeight != current.ClientHeight)
                    {
                        // 运行中窗口移动、尺寸或 DPI 变化：先松键并丢弃旧帧，重置识别状态，按新画幅重新校验后才能继续操作。
                        if (param.Execute) ReleaseKeys();
                        var hadDialogue = dialogue is not null;
                        dialogue?.Dispose();
                        dialogue = null;
                        Logger.LogWarning(
                            "画面环境变化（{Change}）：{Action}，客户区 {OldClientWidth}×{OldClientHeight} → {ClientWidth}×{ClientHeight}，识别帧 {OldFrameWidth}×{OldFrameHeight} → {FrameWidth}×{FrameHeight}（{Aspect}），已按新画幅重新校验；{Allowed}",
                            QuestDisplayGuard.Describe(change), param.Execute ? "已松键并丢弃旧帧" : "已丢弃旧帧",
                            layout.ClientWidth, layout.ClientHeight, current.ClientWidth, current.ClientHeight,
                            layout.FrameWidth, layout.FrameHeight, current.FrameWidth, current.FrameHeight,
                            current.Aspect, QuestLayout.AllowedSummary);
                        layout = current;
                        previous = null;
                        lastFrame = null;
                        policy = new QuestPolicy(name);
                        if (hadDialogue)
                            return SoloTaskResult.Unverified("画面尺寸或显示器变化时正在剧情中，已释放自动剧情并停止，请重新运行");
                    }

                    frame = vision.Observe(capture, current);
                }

                lastFrame = frame;
                if (frame != previous)
                {
                    if (param.Execute)
                        Logger.LogInformation("任务识别 {Frame}", frame);
                    else
                        Logger.LogInformation("预览 {Preview}", QuestPreview.Describe(layout!, frame));
                }
                previous = frame;
                if (!param.Execute) continue;
                ct.ThrowIfCancellationRequested();
                if (!runtime.Window.IsForeground || runtime.IsStopping || clock.Elapsed >= limit)
                    return SoloTaskResult.Unverified("窗口失焦或运行结束，已停止操作");

                // 保证同一帧最多执行一个动作，剧情期间不再发送移动命令。
                switch (policy.Next(frame, clock.Elapsed))
                {
                    case QuestAction.Refresh:
                        InputHub.Foreground.SimulateAction(GIActions.QuestNavigation);
                        await runtime.Delay(1000, ct);
                        break;
                    case QuestAction.Turn:
                        const int maxTurn = 110;
                        const double gain = 0.24;
                        InputHub.Foreground.Mouse.MoveMouseBy(Math.Clamp((int)Math.Round(frame.Offset * gain), -maxTurn, maxTurn), 0);
                        break;
                    case QuestAction.Walk:
                        await MoveAsync(frame.Meters!.Value, ct);
                        break;
                    case QuestAction.Interact:
                        InputHub.Foreground.SimulateAction(GIActions.PickUpOrInteract);
                        break;
                    case QuestAction.Dialogue:
                        dialogue = TaskTriggerDispatcher.Instance().AddTrigger("AutoSkip", new AutoSkipConfig
                        {
                            SubmitGoodsEnabled = false, AutoGetDailyRewardsEnabled = false,
                            AutoReExploreEnabled = false, ClosePopupPagedEnabled = false
                        });
                        if (dialogue is null) return SoloTaskResult.Failed("no_dialogue", "无法启用自动剧情");
                        break;
                    case QuestAction.Finish:
                        return SoloTaskResult.Success("单段对话结束，已返回主界面");
                    case QuestAction.Stop:
                        return SoloTaskResult.Unverified("目标未确认、进度停滞或剧情超时，请手动接管");
                }
            }
            if (param.Execute) return SoloTaskResult.Unverified("达到本次运行时限");
            return layout is null || lastFrame is null
                ? SoloTaskResult.Success("预览结束")
                : SoloTaskResult.Success($"预览结束：{QuestPreview.Describe(layout, lastFrame.Value)}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not NormalEndException)
        {
            Logger.LogError(ex, "主线任务识别或执行失败");
            return SoloTaskResult.Failed("auto_quest_error", "任务执行失败，请查看日志");
        }
        finally
        {
            dialogue?.Dispose();
        }
    }

    /// <summary>环境变化或校验失败时先松开可能按住的移动键，避免继续前进。</summary>
    private static void ReleaseKeys() => InputHub.Foreground.SimulateAction(GIActions.MoveForward, KeyType.KeyUp);

    /// <summary>短按前进，按键期间不等待窗口重新激活，取消时立即松键。</summary>
    private static async Task MoveAsync(int meters, CancellationToken ct)
    {
        const int nearMeters = 5, nearMs = 100, walkMs = 240;
        try
        {
            InputHub.Foreground.SimulateAction(GIActions.MoveForward, KeyType.KeyDown);
            await Task.Delay(meters <= nearMeters ? nearMs : walkMs, ct);
        }
        finally
        {
            InputHub.Foreground.SimulateAction(GIActions.MoveForward, KeyType.KeyUp);
        }
    }
}
