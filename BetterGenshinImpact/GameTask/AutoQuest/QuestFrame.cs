namespace BetterGenshinImpact.GameTask.AutoQuest;

/// <summary>单帧识别结果，距离和偏移均来自黄色标记。@author liujunjie</summary>
internal readonly record struct QuestFrame(string Npc = "", bool Talk = false, bool Main = false,
    bool Prompt = false, string Interaction = "", bool Missing = false, int? Meters = null, int Offset = 0);

/// <summary>单次决策，输入操作由运行层统一执行。</summary>
internal enum QuestAction
{
    Wait, Refresh, Turn, Walk, Interact, Dialogue, Finish, Stop
}
