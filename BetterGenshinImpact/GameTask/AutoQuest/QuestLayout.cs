using OpenCvSharp;
using System;
using System.Diagnostics.CodeAnalysis;

namespace BetterGenshinImpact.GameTask.AutoQuest;

/// <summary>已适配识别帧的画幅类别。@author liujunjie</summary>
internal enum QuestAspect
{
    /// <summary>16:9 参考画幅，例如 1920×1080，允许预览和执行。</summary>
    Wide16x9,
    /// <summary>16:10 画幅，例如 1920×1200，仅允许预览。</summary>
    Tall16x10
}

/// <summary>1080p 参考区域映射到识别帧时的锚定方式。@author liujunjie</summary>
internal enum QuestAnchor
{
    /// <summary>按左上角对齐，用于贴左上角的 HUD。</summary>
    TopLeft,
    /// <summary>按画面中心对齐，用于居中或随分辨率居中的界面。</summary>
    Center
}

/// <summary>识别帧与游戏客户区的比例、中心、留白和坐标换算。@author liujunjie</summary>
internal sealed class QuestLayout
{
    /// <summary>参考画布宽度，所有识别坐标以此为基准。</summary>
    public const int ReferenceWidth = 1920;

    /// <summary>参考画布高度。</summary>
    public const int ReferenceHeight = 1080;

    /// <summary>16:10 识别帧高度，宽度与参考画布一致。</summary>
    private const int TallFrameHeight = 1200;

    /// <summary>当前版本允许的画幅：仅 16:9 可执行，16:10 仅预览。</summary>
    public const string AllowedSummary = "可执行画幅 1920×1080（16:9）；仅预览 1920×1200（16:10）";

    /// <summary>按已校验的客户区和识别帧创建布局。</summary>
    private QuestLayout(int clientWidth, int clientHeight, int frameWidth, int frameHeight, QuestAspect aspect)
    {
        ClientWidth = clientWidth;
        ClientHeight = clientHeight;
        FrameWidth = frameWidth;
        FrameHeight = frameHeight;
        Aspect = aspect;
    }

    /// <summary>游戏客户区宽度，物理像素。</summary>
    public int ClientWidth { get; }

    /// <summary>游戏客户区高度，物理像素。</summary>
    public int ClientHeight { get; }

    /// <summary>实际识别帧宽度。</summary>
    public int FrameWidth { get; }

    /// <summary>实际识别帧高度。</summary>
    public int FrameHeight { get; }

    /// <summary>识别帧所属画幅类别。</summary>
    public QuestAspect Aspect { get; }

    /// <summary>识别帧中心横坐标。</summary>
    public int CenterX => FrameWidth / 2;

    /// <summary>识别帧中心纵坐标。</summary>
    public int CenterY => FrameHeight / 2;

    /// <summary>1080p 参考画布映射到识别帧的比例。</summary>
    public double Scale => FrameWidth / (double)ReferenceWidth;

    /// <summary>识别帧相对参考画布多出的宽度。</summary>
    public int ExtraWidth => FrameWidth - (int)Math.Round(ReferenceWidth * Scale);

    /// <summary>识别帧相对参考画布多出的高度，16:10 时为 120。</summary>
    public int ExtraHeight => FrameHeight - (int)Math.Round(ReferenceHeight * Scale);

    /// <summary>参考画布居中放置时左右单侧留白。</summary>
    public int MarginX => ExtraWidth / 2;

    /// <summary>参考画布居中放置时上下单侧留白，16:10 时为 60。</summary>
    public int MarginY => ExtraHeight / 2;

    /// <summary>是否允许进入执行模式；16:10 的 HUD 锚点未校准，只允许预览。</summary>
    public bool Executable => Aspect == QuestAspect.Wide16x9;

    /// <summary>按截图链路 DeriveTo1080P 的规则计算客户区归一后的预期识别帧大小。</summary>
    public static bool TryExpectedFrame(int clientWidth, int clientHeight, out int frameWidth, out int frameHeight)
    {
        frameWidth = 0;
        frameHeight = 0;
        if (clientWidth <= 0 || clientHeight <= 0)
        {
            return false;
        }

        // 不超过参考画布时保持原尺寸，否则按宽高中较小的缩放比等比归一。
        if (clientWidth <= ReferenceWidth && clientHeight <= ReferenceHeight)
        {
            frameWidth = clientWidth;
            frameHeight = clientHeight;
            return true;
        }

        var scale = Math.Min(clientWidth / (double)ReferenceWidth, clientHeight / (double)ReferenceHeight);
        frameWidth = (int)Math.Round(clientWidth / scale);
        frameHeight = (int)Math.Round(clientHeight / scale);
        return true;
    }

    /// <summary>校验客户区和实际识别帧，只接受已适配的 1920×1080 与 1920×1200 识别帧。</summary>
    public static bool TryCreate(int clientWidth, int clientHeight, int frameWidth, int frameHeight,
        [NotNullWhen(true)] out QuestLayout? layout, out string reasonCode, out string message)
    {
        layout = null;
        reasonCode = "";
        message = "";
        if (clientWidth <= 0 || clientHeight <= 0 || frameWidth <= 0 || frameHeight <= 0)
        {
            reasonCode = "empty_frame";
            message = $"未获取到有效画面：客户区 {clientWidth}×{clientHeight}，识别帧 {frameWidth}×{frameHeight}";
            return false;
        }

        TryExpectedFrame(clientWidth, clientHeight, out var expectedWidth, out var expectedHeight);
        if (expectedWidth != frameWidth || expectedHeight != frameHeight)
        {
            reasonCode = "frame_mismatch";
            message = $"识别帧 {frameWidth}×{frameHeight} 与客户区 {clientWidth}×{clientHeight} 的预期 {expectedWidth}×{expectedHeight} 不一致";
            return false;
        }

        QuestAspect? aspect = (frameWidth, frameHeight) switch
        {
            (ReferenceWidth, ReferenceHeight) => QuestAspect.Wide16x9,
            (ReferenceWidth, TallFrameHeight) => QuestAspect.Tall16x10,
            _ => null
        };
        if (aspect is null)
        {
            reasonCode = "unsupported_size";
            message = $"暂不支持识别帧 {frameWidth}×{frameHeight}，目前仅适配 1920×1080 与 1920×1200";
            return false;
        }

        layout = new QuestLayout(clientWidth, clientHeight, frameWidth, frameHeight, aspect.Value);
        return true;
    }

    /// <summary>判断当前画幅在指定模式下能否运行，16:10 只允许预览。</summary>
    public bool TryAuthorize(bool execute, out string reasonCode, out string message)
    {
        reasonCode = "";
        message = "";
        if (!execute || Executable)
        {
            return true;
        }

        reasonCode = "uncalibrated_size";
        message = $"识别画幅 {FrameWidth}×{FrameHeight} 仅支持预览，HUD 锚点尚未校准，暂不允许执行；{AllowedSummary}";
        return false;
    }

    /// <summary>把 1080p 参考矩形按锚点换算到识别帧，空区域或越界时返回原因。</summary>
    public bool TryMapRect(Rect reference, QuestAnchor anchor, out Rect mapped, out string message)
    {
        mapped = default;
        message = "";
        if (reference.Width <= 0 || reference.Height <= 0)
        {
            message = $"参考区域尺寸无效：{reference.Width}×{reference.Height}";
            return false;
        }

        var x = (int)Math.Round(reference.X * Scale);
        var y = (int)Math.Round(reference.Y * Scale);
        var width = (int)Math.Round(reference.Width * Scale);
        var height = (int)Math.Round(reference.Height * Scale);
        if (anchor == QuestAnchor.Center)
        {
            // 参考画布中心对齐到识别帧中心，16:10 时整体下移上下单侧留白的差值。
            x += CenterX - (int)Math.Round(ReferenceWidth / 2d * Scale);
            y += CenterY - (int)Math.Round(ReferenceHeight / 2d * Scale);
        }

        mapped = new Rect(x, y, width, height);
        if (x < 0 || y < 0 || x + width > FrameWidth || y + height > FrameHeight)
        {
            message = $"参考区域 {reference} 按{AnchorName(anchor)}映射到 {FrameWidth}×{FrameHeight} 后越界：{mapped}";
            return false;
        }

        return true;
    }

    /// <summary>锚点的日志名称。</summary>
    private static string AnchorName(QuestAnchor anchor) => anchor == QuestAnchor.TopLeft ? "左上角" : "画面中心";
}
