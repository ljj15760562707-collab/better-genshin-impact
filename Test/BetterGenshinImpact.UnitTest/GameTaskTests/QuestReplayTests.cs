using BetterGenshinImpact.Core.Recognition;
using BetterGenshinImpact.GameTask.AutoQuest;
using BetterGenshinImpact.GameTask.Common.Element.Assets;
using BetterGenshinImpact.GameTask.Model.Area;
using BetterGenshinImpact.UnitTest.CoreTests.RecognitionTests.OCRTests;
using OpenCvSharp;
using System.Diagnostics;

namespace BetterGenshinImpact.UnitTest.GameTaskTests;

/// <summary>回放样本类别：原生截图、等比缩放截图或合成帧。@author liujunjie</summary>
internal enum QuestSampleKind
{
    /// <summary>样本本身就是识别帧（1920×1080 或 1920×1200），不做任何缩放。</summary>
    Native,
    /// <summary>真实攻略截图，按原始宽高比等比缩放到所属画幅并居中留边。</summary>
    Scaled,
    /// <summary>代码生成的合成帧，只用于验证几何与模板位置，不代表真实游戏画面。</summary>
    Synthetic
}

/// <summary>回放样本分类与画幅准备：保留原始比例，绝不把原生 16:10 压到 16:9。@author liujunjie</summary>
internal static class QuestReplay
{
    /// <summary>16:9 参考识别帧宽度。</summary>
    public const int WideWidth = 1920;

    /// <summary>16:9 参考识别帧高度。</summary>
    public const int WideHeight = 1080;

    /// <summary>16:10 识别帧高度，宽度与 16:9 相同。</summary>
    public const int TallHeight = 1200;

    /// <summary>16:9 与 16:10 宽高比的分界，用于决定缩放样本的目标画幅。</summary>
    private const double AspectBoundary = (16d / 9d + 16d / 10d) / 2;

    /// <summary>按 manifest 显式声明分类；未声明时，能直接作为识别帧校验的按原生处理，其余按缩放样本处理。</summary>
    public static QuestSampleKind Classify(int width, int height, string? declared = null)
    {
        if (!string.IsNullOrWhiteSpace(declared) && Enum.TryParse<QuestSampleKind>(declared, true, out var kind))
        {
            return kind;
        }

        return QuestLayout.TryCreate(width, height, width, height, out _, out _, out _)
            ? QuestSampleKind.Native
            : QuestSampleKind.Scaled;
    }

    /// <summary>准备回放帧：原生样本原样返回；缩放样本按宽高比选目标画幅后等比适配并居中留边。</summary>
    public static Mat Prepare(Mat source, QuestSampleKind kind, out string note)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (kind == QuestSampleKind.Native)
        {
            note = "native";
            return source.Clone();
        }

        var width = source.Width;
        var height = source.Height;
        var targetWidth = WideWidth;
        var targetHeight = (double)width / height < AspectBoundary ? TallHeight : WideHeight;
        // 等比缩放到目标画幅内，不拉伸：先取宽高缩放比的较小值，再居中贴到黑底画布。
        var scale = Math.Min(targetWidth / (double)width, targetHeight / (double)height);
        var scaledWidth = Math.Min(targetWidth, (int)Math.Round(width * scale));
        var scaledHeight = Math.Min(targetHeight, (int)Math.Round(height * scale));
        var left = (targetWidth - scaledWidth) / 2;
        var top = (targetHeight - scaledHeight) / 2;
        var canvas = new Mat(targetHeight, targetWidth, MatType.CV_8UC3, Scalar.Black);
        using var resized = source.Resize(new Size(scaledWidth, scaledHeight));
        using var view = new Mat(canvas, new Rect(left, top, scaledWidth, scaledHeight));
        resized.CopyTo(view);
        note = $"fit {scaledWidth}x{scaledHeight}@{left},{top} in {targetWidth}x{targetHeight}";
        return canvas;
    }
}

/// <summary>离线回放：真实样本验证识别，合成帧验证几何；无样本时明确报告未验证。@author liujunjie</summary>
public sealed class QuestReplayTests
{
    /// <summary>回放真实截图并输出尺寸、期望值、耗时与错误；真实样本按类别分别汇总。</summary>
    [Fact]
    public void ReplayScreenshots()
    {
        var root = Environment.GetEnvironmentVariable("AUTOQUEST_DATA");
        if (string.IsNullOrEmpty(root))
        {
            Console.WriteLine("AUTOQUEST_DATA 未设置：真实样本识别未验证，本次不执行回放");
            return;
        }

        using var ocr = new PaddleFixture().Get();
        var vision = new QuestVision("zh-Hans");
        var talkRule = RecognitionAssets.Get("AutoSkip", "DisabledUiButton", 1920, 1080).Clone();
        using var pen = talkRule.DrawOnWindowPen;
        talkRule.DrawOnWindow = false;
        var output = Directory.CreateDirectory(Path.Combine(root, "Reports"));
        var files = Directory.GetFiles(Path.Combine(root, "Screenshots"))
            .Where(path => Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".png" or ".jpeg").Order().ToArray();
        Assert.NotEmpty(files);
        var declared = ReadManifest(Path.Combine(root, "manifest.tsv"));
        var labels = ReadLabels(Path.Combine(root, "labels.tsv"));

        using var report = new StreamWriter(Path.Combine(output.FullName, "replay.tsv"));
        report.AutoFlush = true;
        report.WriteLine("name\tkind\tsource\tframe\taspect\texecutable\tmain\ttalk\tobjective\tnpc\tf\tinteraction\tmarkers\texpect_talk\texpect_prompt\texpect_npc\tmatch\tms\tnote\terror");
        var rows = new List<ReplayRow>();
        foreach (var path in files)
        {
            var name = Path.GetFileName(path);
            var row = new ReplayRow { Name = name };
            var timer = Stopwatch.StartNew();
            try
            {
                using var src = Cv2.ImRead(path);
                Assert.False(src.Empty(), name);
                row.Source = $"{src.Width}x{src.Height}";
                row.Kind = QuestReplay.Classify(src.Width, src.Height, declared.GetValueOrDefault(name));
                using var prepared = QuestReplay.Prepare(src, row.Kind, out var note);
                row.Note = note;
                row.Frame = $"{prepared.Width}x{prepared.Height}";
                if (!QuestLayout.TryCreate(prepared.Width, prepared.Height, prepared.Width, prepared.Height,
                        out var layout, out var reasonCode, out var message))
                {
                    row.Error = $"{reasonCode}: {message}";
                }
                else
                {
                    row.Aspect = layout.Aspect.ToString();
                    row.Executable = layout.Executable;
                    using var frame = new ImageRegion(prepared.Clone(), 0, 0);
                    using var main = frame.Find(ElementRecognition.Get("PaimonMenu", frame));
                    using var talkMatch = frame.Find(talkRule);
                    row.Main = main.IsExist();
                    row.Talk = talkMatch.IsExist();
                    Assert.True(QuestRegions.TryObjective(layout, out var tracker, out _));
                    using var quest = new Mat(frame.SrcMat, tracker);
                    row.Objective = string.Concat(ocr.OcrResult(quest).Regions.Select(r => r.Text)).Replace(" ", "");
                    row.Npc = vision.ParseObjective(row.Objective);
                    var markers = QuestVision.LocateMarkers(frame, layout, out var promptY);
                    row.FoundPrompt = promptY.HasValue;
                    row.Markers = string.Join(";", markers.Select(p => $"({p.X},{p.Y})"));
                    row.Interaction = promptY is > 0 ? QuestVision.ReadInteraction(frame, layout, promptY.Value, ocr) : "";
                    if (promptY.HasValue) Assert.Empty(markers);
                }
            }
            catch (Exception ex)
            {
                row.Error = ex.GetType().Name + ": " + ex.Message.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
            }

            row.Milliseconds = timer.ElapsedMilliseconds;
            if (row.Error.Length > 0)
            {
                row.Match = "error";
            }
            else if (labels.TryGetValue(Path.GetFileNameWithoutExtension(name), out var label))
            {
                row.ExpectTalk = label.Talk.ToString();
                row.ExpectPrompt = label.Prompt.ToString();
                row.ExpectNpc = label.Npc;
                row.Match = Judge(row);
            }
            else
            {
                row.Match = "unlabeled";
            }

            report.WriteLine(row.ToLine());
            rows.Add(row);
        }

        WriteRealSummary(output, rows);
        Assert.DoesNotContain(rows, row => row.Error.Length > 0);
    }

    /// <summary>原生 16:10 原样保留，缩放样本保持原始宽高比并居中留边，不拉伸成其他画幅。</summary>
    [Fact]
    public void KeepsOriginalAspectWhenPreparingFrames()
    {
        using var tall = new Mat(1200, 1920, MatType.CV_8UC3, Scalar.Black);
        using var tallFrame = QuestReplay.Prepare(tall, QuestSampleKind.Native, out var tallNote);
        Assert.Equal((1920, 1200), (tallFrame.Width, tallFrame.Height));
        Assert.Equal("native", tallNote);
        Assert.True(QuestLayout.TryCreate(tallFrame.Width, tallFrame.Height, tallFrame.Width, tallFrame.Height,
            out var tallLayout, out _, out _));
        Assert.Equal(QuestAspect.Tall16x10, tallLayout.Aspect);
        Assert.False(tallLayout.Executable);

        using var wide = new Mat(1080, 1920, MatType.CV_8UC3, Scalar.Black);
        using var wideFrame = QuestReplay.Prepare(wide, QuestSampleKind.Native, out _);
        Assert.Equal((1920, 1080), (wideFrame.Width, wideFrame.Height));

        // 1598×877 的公开攻略图：等比缩放到 1920×1054 并上下各留 13 像素，不横向拉伸。
        using var guide = new Mat(877, 1598, MatType.CV_8UC3, Scalar.Black);
        using var scaled = QuestReplay.Prepare(guide, QuestSampleKind.Scaled, out var scaledNote);
        Assert.Equal((1920, 1080), (scaled.Width, scaled.Height));
        Assert.Contains("1920x1054@0,13", scaledNote);
        Assert.Equal(1598d / 877d, 1920d / 1054d, 2);
        Assert.True(QuestLayout.TryCreate(scaled.Width, scaled.Height, scaled.Width, scaled.Height, out var wideLayout, out _, out _));
        Assert.Equal(QuestAspect.Wide16x9, wideLayout.Aspect);

        // 16:10 来源的缩放图归入 16:10 目标画幅，不被压成 16:9。
        using var tallSource = new Mat(999, 1598, MatType.CV_8UC3, Scalar.Black);
        using var tallScaled = QuestReplay.Prepare(tallSource, QuestSampleKind.Scaled, out var tallScaledNote);
        Assert.Equal((1920, 1200), (tallScaled.Width, tallScaled.Height));
        Assert.Contains("1920x1200@0,0", tallScaledNote);
        Assert.True(QuestLayout.TryCreate(tallScaled.Width, tallScaled.Height, tallScaled.Width, tallScaled.Height,
            out var scaledTallLayout, out _, out _));
        Assert.Equal(QuestAspect.Tall16x10, scaledTallLayout.Aspect);

        Assert.Equal(QuestSampleKind.Native, QuestReplay.Classify(1920, 1200));
        Assert.Equal(QuestSampleKind.Native, QuestReplay.Classify(1920, 1080));
        Assert.Equal(QuestSampleKind.Scaled, QuestReplay.Classify(1598, 877));
        Assert.Equal(QuestSampleKind.Scaled, QuestReplay.Classify(1920, 1200, "scaled"));
        Assert.Equal(QuestSampleKind.Synthetic, QuestReplay.Classify(1920, 1200, "synthetic"));
    }

    /// <summary>合成帧验证几何：两种画幅下各区域都在帧内、语义相对位置一致，标记与交互提示按锚点命中且互不混淆。</summary>
    [Fact]
    public void VerifiesGeometryWithSyntheticFrames()
    {
        using var yellow = Cv2.ImRead(Path.Combine(AppContext.BaseDirectory, "GameTask", "Common", "Element",
            "Assets", "1920x1080", "yellow_track_point_28x.png"), ImreadModes.Color);
        using var f = Cv2.ImRead(Path.Combine(AppContext.BaseDirectory, "GameTask", "AutoPick", "Assets",
            "1920x1080", "F.png"), ImreadModes.Color);
        Assert.False(yellow.Empty());
        Assert.False(f.Empty());

        var checks = new List<(string Name, string Frame, string Region, string Expected, string Actual, bool Ok)>();
        foreach (var (label, clientWidth, clientHeight, frameWidth, frameHeight) in new[]
                 {
                     ("wide", 1920, 1080, 1920, 1080), ("tall", 2560, 1600, 1920, 1200)
                 })
        {
            Assert.True(QuestLayout.TryCreate(clientWidth, clientHeight, frameWidth, frameHeight,
                out var layout, out _, out _));
            Assert.True(QuestRegions.TryObjective(layout, out var objective, out _));
            Assert.True(QuestRegions.TryPrompt(layout, out var prompt, out _));
            Assert.True(QuestRegions.TryMarkerSearch(layout, out var markers, out _));
            Assert.True(QuestRegions.TryOptions(layout, layout.CenterY, out var options, out _));
            Assert.True(QuestRegions.TryDistance(layout, layout.CenterX, layout.CenterY, out var distance, out _));

            // 每个区域都必须落在帧内。
            foreach (var (name, region) in new[]
                     {
                         ("objective", objective), ("prompt", prompt), ("markers", markers),
                         ("options", options), ("distance", distance)
                     })
            {
                var inside = region.X >= 0 && region.Y >= 0 && region.X + region.Width <= frameWidth
                             && region.Y + region.Height <= frameHeight;
                checks.Add((label + "-inside", $"{frameWidth}x{frameHeight}", name, "in-frame",
                    $"{region.X},{region.Y},{region.Width},{region.Height}", inside));
                Assert.True(inside, $"{label} {name} {region}");
            }

            // 同一语义相对锚点的偏移在两种画幅下一致：F 提示中心相对画面中心 (160, 0)。
            var offsetX = prompt.X + prompt.Width / 2 - layout.CenterX;
            var offsetY = prompt.Y + prompt.Height / 2 - layout.CenterY;
            var samePromptOffset = offsetX == 160 && offsetY == 0;
            checks.Add((label + "-prompt-anchor", $"{frameWidth}x{frameHeight}", "prompt-anchor",
                "center offset (160,0)", $"({offsetX},{offsetY})", samePromptOffset));
            Assert.True(samePromptOffset, $"{label} prompt offset ({offsetX},{offsetY})");
            Assert.Equal(QuestRegions.MarkerInsetLeft, markers.X);
            Assert.Equal(QuestRegions.MarkerInsetBottom, frameHeight - markers.Y - markers.Height);

            // 目标标记贴在搜索区内的下边缘，按布局仍能命中，且两种画幅的偏移各自按中心计算。
            using var markerCanvas = new Mat(frameHeight, frameWidth, MatType.CV_8UC3, Scalar.Black);
            var markerTop = markers.Y + markers.Height - yellow.Height - 6;
            var markerLeft = layout.CenterX - yellow.Width / 2;
            using (var patch = new Mat(markerCanvas, new Rect(markerLeft, markerTop, yellow.Width, yellow.Height)))
            {
                yellow.CopyTo(patch);
            }

            using var markerFrame = new ImageRegion(markerCanvas.Clone(), 0, 0);
            var found = QuestVision.LocateMarkers(markerFrame, layout);
            var hit = found.Length == 1 && Math.Abs(found[0].X - layout.CenterX) <= 1
                      && Math.Abs(found[0].Y - (markerTop + yellow.Height / 2)) <= 1;
            checks.Add((label + "-marker", $"{frameWidth}x{frameHeight}", "markers",
                $"({layout.CenterX},{markerTop + yellow.Height / 2})", string.Join(";", found), hit));
            Assert.True(hit, $"{label} markers {string.Join(";", found)}");

            // 交互提示贴在中心锚定的 F 区域内：识别为提示，且整帧不产生导航标记（交互图标不当导航目标）。
            using var promptCanvas = new Mat(frameHeight, frameWidth, MatType.CV_8UC3, Scalar.Black);
            var promptLeft = prompt.X + (prompt.Width - f.Width) / 2;
            var promptTop = prompt.Y + (prompt.Height - f.Height) / 2;
            using (var patch = new Mat(promptCanvas, new Rect(promptLeft, promptTop, f.Width, f.Height)))
            {
                f.CopyTo(patch);
            }

            using var promptFrame = new ImageRegion(promptCanvas.Clone(), 0, 0);
            var promptMarkers = QuestVision.LocateMarkers(promptFrame, layout, out var promptY);
            var promptOk = promptMarkers.Length == 0 && promptY == promptTop + f.Height / 2;
            checks.Add((label + "-prompt", $"{frameWidth}x{frameHeight}", "prompt",
                $"y={promptTop + f.Height / 2}", $"promptY={promptY},markers={promptMarkers.Length}", promptOk));
            Assert.True(promptOk, $"{label} promptY={promptY} markers={promptMarkers.Length}");
        }

        Assert.Equal(new Rect(0, 220, 650, 235), Map(1920, 1080, 1920, 1080, QuestAnchor.TopLeft, QuestRegions.Objective));
        Assert.Equal(new Rect(1090, 390, 60, 420), Map(2560, 1600, 1920, 1200, QuestAnchor.Center, QuestRegions.Prompt));

        Console.WriteLine($"合成帧几何校验：{checks.Count(c => c.Ok)}/{checks.Count} 通过");
        var root = Environment.GetEnvironmentVariable("AUTOQUEST_DATA");
        if (!string.IsNullOrEmpty(root))
        {
            var output = Directory.CreateDirectory(Path.Combine(root, "Reports"));
            using var writer = new StreamWriter(Path.Combine(output.FullName, "replay-geometry.tsv"));
            writer.WriteLine("sample\tframe\tregion\texpected\tactual\tok");
            foreach (var check in checks)
            {
                writer.WriteLine($"{check.Name}\t{check.Frame}\t{check.Region}\t{check.Expected}\t{check.Actual}\t{check.Ok}");
            }
        }
    }

    /// <summary>按指定画幅把 1080p 参考矩形换算到识别帧，仅供合成几何校验取值。</summary>
    private static Rect Map(int clientWidth, int clientHeight, int frameWidth, int frameHeight, QuestAnchor anchor,
        Rect reference)
    {
        Assert.True(QuestLayout.TryCreate(clientWidth, clientHeight, frameWidth, frameHeight, out var layout, out _, out _));
        Assert.True(layout.TryMapRect(reference, anchor, out var mapped, out _));
        return mapped;
    }

    /// <summary>真实样本按类别分别汇总：数量、识别命中、中位耗时、错误与未验证项。</summary>
    private static void WriteRealSummary(DirectoryInfo output, List<ReplayRow> rows)
    {
        var lines = new List<string> { "真实样本回放汇总（kind、数量、期望命中、中位耗时、错误）" };
        foreach (var kind in new[] { QuestSampleKind.Native, QuestSampleKind.Scaled })
        {
            var group = rows.Where(r => r.Kind == kind).ToList();
            if (group.Count == 0)
            {
                lines.Add($"{kind}: 0 张，未验证");
                continue;
            }

            var labeled = group.Where(r => r.Match != "unlabeled").ToList();
            var judged = labeled.Where(r => r.Match != "ok").ToList();
            var times = group.Select(r => r.Milliseconds).Order().ToList();
            var median = times.Count == 0 ? 0 : times[times.Count / 2];
            lines.Add($"{kind}: {group.Count} 张，标注 {labeled.Count} 张，不一致 {judged.Count} 张" +
                      $"（{string.Join(",", judged.Select(r => r.Name + ":" + r.Match))}），错误 {group.Count(r => r.Error.Length > 0)} 张，中位耗时 {median}ms");
            var aspects = group.GroupBy(r => r.Aspect).Select(g => $"{g.Key ?? "未知"}={g.Count()}");
            lines.Add($"  画幅分布: {string.Join(", ", aspects)}");
        }

        var missing = rows.Count == 0 ? "无样本" : "原生 16:10 样本数=" + rows.Count(r => r.Kind == QuestSampleKind.Native && r.Aspect == nameof(QuestAspect.Tall16x10));
        lines.Add(missing + "；合成帧几何结果见 replay-geometry.tsv，与真实样本识别分开统计");
        File.WriteAllLines(Path.Combine(output.FullName, "replay-summary.txt"), lines);
        foreach (var line in lines) Console.WriteLine(line);
    }

    /// <summary>逐项比较识别结果与人工标注，便于直接看出哪一列不一致。</summary>
    private static string Judge(ReplayRow row)
    {
        var mismatch = new List<string>();
        if (row.ExpectTalk.Length > 0 && row.ExpectTalk != row.Talk.ToString()) mismatch.Add("talk");
        if (row.ExpectPrompt.Length > 0 && row.ExpectPrompt != row.FoundPrompt.ToString()) mismatch.Add("prompt");
        if (row.ExpectNpc.Length > 0 && row.ExpectNpc != row.Npc) mismatch.Add("npc");
        return mismatch.Count == 0 ? "ok" : "mismatch:" + string.Join(",", mismatch);
    }

    /// <summary>读取自动标注表：name、talk、prompt、npc。</summary>
    private static Dictionary<string, ReplayLabel> ReadLabels(string path)
    {
        var result = new Dictionary<string, ReplayLabel>(StringComparer.Ordinal);
        if (!File.Exists(path)) return result;
        var lines = File.ReadAllLines(path);
        if (lines.Length == 0) return result;
        var header = lines[0].TrimStart('\uFEFF').Split('\t');
        int Column(string name) => Array.FindIndex(header, h => string.Equals(h, name, StringComparison.OrdinalIgnoreCase));
        int nameIndex = Column("name"), talk = Column("talk"), prompt = Column("prompt"), npc = Column("npc");
        if (nameIndex < 0) return result;
        foreach (var line in lines.Skip(1))
        {
            var cells = line.Split('\t');
            if (cells.Length <= nameIndex || string.IsNullOrWhiteSpace(cells[nameIndex])) continue;
            string Cell(int index) => index >= 0 && index < cells.Length ? cells[index] : "";
            result[Path.GetFileNameWithoutExtension(cells[nameIndex])] = new ReplayLabel(
                talk >= 0 && Cell(talk) == "True", prompt >= 0 && Cell(prompt) == "True", npc >= 0 ? Cell(npc) : "");
        }

        return result;
    }

    /// <summary>读取可选的 manifest.tsv：name、kind（native、scaled、synthetic）。</summary>
    private static Dictionary<string, string> ReadManifest(string path)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path)) return result;
        foreach (var line in File.ReadAllLines(path).Skip(1))
        {
            var cells = line.Split('\t');
            if (cells.Length >= 2 && cells[0].Trim().Length > 0) result[cells[0].Trim()] = cells[1].Trim().ToLowerInvariant();
        }

        return result;
    }

    /// <summary>人工标注的一行期望值。</summary>
    private sealed record ReplayLabel(bool Talk, bool Prompt, string Npc);

    /// <summary>回放输出的一行：既写入 TSV，也用于汇总。</summary>
    private sealed class ReplayRow
    {
        public string Name = "";
        public QuestSampleKind Kind = QuestSampleKind.Scaled;
        public string Source = "", Frame = "", Aspect = "", Note = "", Error = "";
        public bool Executable, Main, Talk, FoundPrompt;
        public string Objective = "", Npc = "", Interaction = "", Markers = "";
        public string ExpectTalk = "", ExpectPrompt = "", ExpectNpc = "", Match = "";
        public long Milliseconds;

        public string ToLine() => string.Join("\t", Name, Kind.ToString().ToLowerInvariant(), Source, Frame, Aspect,
            Executable, Main, Talk, Objective, Npc, FoundPrompt, Interaction, Markers, ExpectTalk, ExpectPrompt,
            ExpectNpc, Match, Milliseconds, Note, Error);
    }
}
