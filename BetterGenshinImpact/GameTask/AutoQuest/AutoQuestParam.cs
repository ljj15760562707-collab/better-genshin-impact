namespace BetterGenshinImpact.GameTask.AutoQuest;

/// <summary>任务启动快照，默认仅观察。@author liujunjie</summary>
public sealed class AutoQuestParam
{
    /// <summary>本次是否允许输入。</summary>
    public bool Execute { get; init; }
    /// <summary>需要与任务文本和交互提示精确匹配的目标姓名。</summary>
    public string Npc { get; init; } = "";
}
