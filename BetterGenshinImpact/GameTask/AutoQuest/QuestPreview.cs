namespace BetterGenshinImpact.GameTask.AutoQuest;

/// <summary>预览与拒绝提示的统一文案：实际画幅、目标、距离、偏移、交互及可执行画幅说明。@author liujunjie</summary>
internal static class QuestPreview
{
    /// <summary>预览单帧摘要：实际画幅与模式、目标、距离、偏移、标记缺失与交互文本。</summary>
    public static string Describe(QuestLayout layout, QuestFrame frame)
    {
        var mode = layout.Executable ? "可执行" : "仅预览";
        var target = frame.Talk ? "剧情中" : frame.Npc.Length > 0 ? frame.Npc : frame.Main ? "未识别目标" : "非主界面";
        var distance = frame.Meters is int meters ? $"{meters}米" : "未知";
        var missing = frame.Missing ? " 标记缺失" : "";
        var interaction = frame.Prompt ? (frame.Interaction.Length > 0 ? frame.Interaction : "未识别") : "无";
        return $"画幅 {layout.FrameWidth}×{layout.FrameHeight}（{layout.Aspect}，{mode}） 目标={target} 距离={distance} 偏移={frame.Offset}{missing} 交互={interaction}";
    }

    /// <summary>拒绝原因文案：给出原因码、原因说明与当前允许的画幅。</summary>
    public static string Refused(string code, string message) => $"已拒绝（{code}）：{message}；{QuestLayout.AllowedSummary}";
}
