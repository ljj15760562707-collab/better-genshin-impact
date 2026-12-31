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

    /// <summary>按客户区推导识别帧，并与生产截图链路的缩放结果逐项核对。</summary>
    [Theory]
    [InlineData(1920, 1080, 1920, 1080, "Wide16x9")]
    [InlineData(2560, 1440, 1920, 1080, "Wide16x9")]
    [InlineData(3840, 2160, 1920, 1080, "Wide16x9")]
    [InlineData(2560, 1600, 1920, 1200, "Tall16x10")]
    [InlineData(1920, 1200, 1920, 1200, "Tall16x10")]
    [InlineData(1280, 720, 1280, 720, null)]
    [InlineData(3440, 1440, 2580, 1080, null)]
    [InlineData(1440, 1080, 1440, 1080, null)]
    public void MatchesProductionFrameDerivation(int clientWidth, int clientHeight, int frameWidth, int frameHeight, string? aspect)
    {
        Assert.True(QuestLayout.TryExpectedFrame(clientWidth, clientHeight, out var expectedWidth, out var expectedHeight));
        Assert.Equal((frameWidth, frameHeight), (expectedWidth, expectedHeight));
        using var derived = new GameCaptureRegion(new Mat(clientHeight, clientWidth, MatType.CV_8UC3, Scalar.Black), 0, 0).DeriveTo1080P();
        Assert.Equal((frameWidth, frameHeight), (derived.Width, derived.Height));

        var accepted = QuestLayout.TryCreate(clientWidth, clientHeight, derived.Width, derived.Height,
            out var layout, out var reasonCode, out _);
        if (aspect is null)
        {
            Assert.False(accepted);
            Assert.Equal("unsupported_size", reasonCode);
        }
        else
        {
            Assert.True(accepted);
            Assert.Equal(aspect, layout!.Aspect.ToString());
        }
    }

    /// <summary>验证两种画幅的比例、中心和留白，同比例不同客户区得到一致布局。</summary>
    [Fact]
    public void ComputesCenterScaleAndMargins()
    {
        Assert.True(QuestLayout.TryCreate(1920, 1080, 1920, 1080, out var wide, out _, out _));
        Assert.Equal((960, 540), (wide.CenterX, wide.CenterY));
        Assert.Equal(1d, wide.Scale);
        Assert.Equal((0, 0), (wide.MarginX, wide.MarginY));
        Assert.True(wide.Executable);

        Assert.True(QuestLayout.TryCreate(2560, 1600, 1920, 1200, out var tall, out _, out _));
        Assert.Equal((960, 600), (tall.CenterX, tall.CenterY));
        Assert.Equal(1d, tall.Scale);
        Assert.Equal((0, 60), (tall.MarginX, tall.MarginY));
        Assert.False(tall.Executable);

        Assert.True(QuestLayout.TryCreate(1920, 1200, 1920, 1200, out var native, out _, out _));
        Assert.Equal((tall.CenterX, tall.CenterY, tall.Scale, tall.MarginY),
            (native.CenterX, native.CenterY, native.Scale, native.MarginY));
    }

    /// <summary>16:10 允许预览，但执行模式与未适配画幅均返回明确原因。</summary>
    [Fact]
    public void AuthorizesPreviewAndRejectsUncalibratedExecution()
    {
        Assert.True(QuestLayout.TryCreate(2560, 1600, 1920, 1200, out var tall, out _, out _));
        Assert.True(tall.TryAuthorize(false, out _, out _));
        Assert.False(tall.TryAuthorize(true, out var code, out var message));
        Assert.Equal("uncalibrated_size", code);
        Assert.Contains("仅支持预览", message);

        Assert.True(QuestLayout.TryCreate(2560, 1440, 1920, 1080, out var wide, out _, out _));
        Assert.True(wide.TryAuthorize(true, out _, out _));
    }

    /// <summary>空帧、未知比例和客户区不一致返回可区分的原因。</summary>
    [Theory]
    [InlineData(0, 0, 0, 0, "empty_frame")]
    [InlineData(1920, 1080, 0, 0, "empty_frame")]
    [InlineData(2560, 1600, 1920, 1080, "frame_mismatch")]
    [InlineData(1920, 1080, 1280, 720, "frame_mismatch")]
    [InlineData(1280, 720, 1280, 720, "unsupported_size")]
    [InlineData(3440, 1440, 2580, 1080, "unsupported_size")]
    [InlineData(1440, 1080, 1440, 1080, "unsupported_size")]
    public void RejectsInvalidFrameWithReason(int clientWidth, int clientHeight, int frameWidth, int frameHeight, string reasonCode)
    {
        Assert.False(QuestLayout.TryCreate(clientWidth, clientHeight, frameWidth, frameHeight, out var layout, out var code, out var message));
        Assert.Null(layout);
        Assert.Equal(reasonCode, code);
        Assert.NotEmpty(message);
    }

    /// <summary>左上与中心锚点的坐标换算，以及越界和空区域的拒绝原因。</summary>
    [Fact]
    public void MapsReferenceRectsAndRejectsOverflow()
    {
        Assert.True(QuestLayout.TryCreate(2560, 1600, 1920, 1200, out var tall, out _, out _));
        var quest = new Rect(0, 220, 650, 235);
        Assert.True(tall.TryMapRect(quest, QuestAnchor.TopLeft, out var mapped, out _));
        Assert.Equal(quest, mapped);

        var prompt = new Rect(1090, 330, 60, 420);
        Assert.True(tall.TryMapRect(prompt, QuestAnchor.Center, out mapped, out _));
        Assert.Equal(new Rect(1090, 390, 60, 420), mapped);

        Assert.True(QuestLayout.TryCreate(1920, 1080, 1920, 1080, out var wide, out _, out _));
        Assert.True(wide.TryMapRect(prompt, QuestAnchor.Center, out mapped, out _));
        Assert.Equal(prompt, mapped);

        Assert.False(tall.TryMapRect(new Rect(1800, 1000, 200, 100), QuestAnchor.TopLeft, out _, out var message));
        Assert.Contains("越界", message);
        Assert.False(tall.TryMapRect(new Rect(0, 1150, 100, 100), QuestAnchor.TopLeft, out _, out _));
        Assert.False(tall.TryMapRect(new Rect(0, 0, 0, 10), QuestAnchor.TopLeft, out _, out _));
    }

    /// <summary>重复输入同一帧以模拟稳定识别。</summary>
    private static QuestAction Confirm(QuestPolicy policy, QuestFrame frame)
    {
        policy.Next(frame, TimeSpan.Zero);
        return policy.Next(frame, TimeSpan.Zero);
    }
}
