using BetterGenshinImpact.GameTask.AutoQuest;
using BetterGenshinImpact.GameTask.SoloTask;
using BetterGenshinImpact.GameTask.Model.Area;
using OpenCvSharp;

namespace BetterGenshinImpact.UnitTest.GameTaskTests;

/// <summary>纯状态回放，无需启动主程序或发送键鼠输入。@author liujunjie</summary>
public sealed class AutoQuestTests
{
    /// <summary>使用实际发布的模板和识别配置验证搜索区域、坐标和多目标保护。</summary>
    [Fact]
    public void DetectsMarkersInSyntheticFrame()
    {
        // ImageRegion 缓存灰度图，模拟每次截图时必须建立新的帧。
        using var canvas = new Mat(1080, 1920, MatType.CV_8UC3, Scalar.Black);
        using var icon = Cv2.ImRead(Path.Combine(AppContext.BaseDirectory, "GameTask", "Common", "Element",
            "Assets", "1920x1080", "yellow_track_point_28x.png"), ImreadModes.Color);
        Assert.False(icon.Empty());
        using var empty = new ImageRegion(canvas.Clone(), 0, 0);
        Assert.Empty(QuestVision.LocateMarkers(empty));
        using var first = new Mat(canvas, new Rect(700, 350, icon.Width, icon.Height));
        icon.CopyTo(first);
        using var single = new ImageRegion(canvas.Clone(), 0, 0);
        Assert.Equal((700 + icon.Width / 2, 350 + icon.Height / 2), Assert.Single(QuestVision.LocateMarkers(single)));
        using var second = new Mat(canvas, new Rect(1200, 400, icon.Width, icon.Height));
        icon.CopyTo(second);
        using var multiple = new ImageRegion(canvas.Clone(), 0, 0);
        Assert.Equal(2, QuestVision.LocateMarkers(multiple).Length);
        Assert.Equal(QuestAction.Wait, Confirm(new QuestPolicy("琴"), new QuestFrame("琴", Main: true)));
    }

    /// <summary>验证随程序发布的游戏文本表及歧义处理。</summary>
    [Theory]
    [InlineData("与琴对话", "琴")]
    [InlineData("和「安柏」进行交谈", "安柏")]
    [InlineData("与琴对话与安柏对话", "")]
    [InlineData("击败敌人", "")]
    [InlineData("与安柏对话高处21m", "")]
    [InlineData("与琴对话低处9米", "")]
    [InlineData("月亮升起的地方与酒保对话[V]点击追踪", "酒保")]
    public void ParsesGameText(string text, string expected) =>
        Assert.Equal(expected, new QuestVision("zh-Hans").ParseObjective(text));

    /// <summary>复用真实注册表检查任务入口和默认参数。</summary>
    [Fact]
    public void RegistryDefaultsToPreview()
    {
        var registry = new SoloTaskRegistry([typeof(SoloTaskRegistry).Assembly]);
        var descriptor = registry.Get(AutoQuestTask.TaskId);
        Assert.Equal(SoloTaskScopes.Standalone, descriptor.Scopes);
        Assert.False(Assert.IsType<AutoQuestParam>(descriptor.CreateDefaultParam()).Execute);
    }

    /// <summary>确认对话只注册一次，且返回主界面前不再移动。</summary>
    [Fact]
    public void SingleInteractionEndsAfterReturningToMain()
    {
        var policy = new QuestPolicy("琴");
        var move = new QuestFrame("琴", Main: true, Meters: 6);
        var prompt = move with { Prompt = true, Interaction = "琴" };
        var talk = new QuestFrame(Talk: true);
        Assert.Equal(QuestAction.Walk, Confirm(policy, move));
        Assert.Equal(QuestAction.Interact, Confirm(policy, prompt));
        Assert.Equal(QuestAction.Wait, Confirm(policy, prompt));
        Assert.Equal(QuestAction.Wait, Confirm(policy, move));
        Assert.Equal(QuestAction.Dialogue, Confirm(policy, talk));
        Assert.Equal(QuestAction.Wait, Confirm(policy, talk));
        Assert.Equal(QuestAction.Finish, Confirm(policy, move));
    }

    /// <summary>仅对合法距离进行转向或移动。</summary>
    [Theory]
    [InlineData(0, 0, "Wait")]
    [InlineData(81, 0, "Wait")]
    [InlineData(80, 65, "Walk")]
    [InlineData(1, -66, "Turn")]
    [InlineData(null, 0, "Wait")]
    public void LimitsDistanceAndHeading(int? meters, int offset, string action)
    {
        var frame = new QuestFrame("琴", Main: true, Meters: meters, Offset: offset);
        Assert.Equal(action, Confirm(new QuestPolicy("琴"), frame).ToString());
    }

    /// <summary>拒绝误交互、途中剧情和失去目标后的移动。</summary>
    [Fact]
    public void RejectsUnexpectedFrames()
    {
        var policy = new QuestPolicy("琴");
        Assert.Equal(QuestAction.Wait, Confirm(policy, new QuestFrame("琴", Main: true, Prompt: true, Interaction: "安柏")));
        Assert.Equal(QuestAction.Wait, Confirm(policy, new QuestFrame(Talk: true)));
        Assert.Equal(QuestAction.Wait, Confirm(policy, new QuestFrame("安柏", Main: true, Meters: 2)));
        Assert.Equal(QuestAction.Stop, policy.Next(default, TimeSpan.FromSeconds(8)));
    }

    /// <summary>目标不接近时停止，避免持续顶墙。</summary>
    [Fact]
    public void StopsWhenBlocked()
    {
        var policy = new QuestPolicy("琴");
        var frame = new QuestFrame("琴", Main: true, Meters: 10);
        Assert.Equal(QuestAction.Walk, Confirm(policy, frame));
        for (var i = 1; i < 10; i++) Assert.Equal(QuestAction.Walk, policy.Next(frame, TimeSpan.Zero));
        Assert.Equal(QuestAction.Stop, policy.Next(frame, TimeSpan.Zero));
    }

    /// <summary>重复输入同一帧以模拟稳定识别。</summary>
    private static QuestAction Confirm(QuestPolicy policy, QuestFrame frame)
    {
        policy.Next(frame, TimeSpan.Zero);
        return policy.Next(frame, TimeSpan.Zero);
    }
}
