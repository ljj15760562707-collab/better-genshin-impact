using BetterGenshinImpact.Core.Recognition;
using BetterGenshinImpact.GameTask.AutoQuest;
using BetterGenshinImpact.GameTask.Common.Element.Assets;
using BetterGenshinImpact.GameTask.Model.Area;
using BetterGenshinImpact.UnitTest.CoreTests.RecognitionTests.OCRTests;
using OpenCvSharp;
using System.Diagnostics;

namespace BetterGenshinImpact.UnitTest.GameTaskTests;

/// <summary>只在离线样本目录已指定时加载模型。@author liujunjie</summary>
public sealed class QuestReplayTests
{
    /// <summary>检查截图的识别情况，不接入运行时输入。</summary>
    [Fact]
    public void ReplayScreenshots()
    {
        var root = Environment.GetEnvironmentVariable("AUTOQUEST_DATA");
        if (string.IsNullOrEmpty(root)) return;
        using var ocr = new PaddleFixture().Get();
        var vision = new QuestVision("zh-Hans");
        var talkRule = RecognitionAssets.Get("AutoSkip", "DisabledUiButton", 1920, 1080).Clone();
        using var pen = talkRule.DrawOnWindowPen;
        talkRule.DrawOnWindow = false;
        var output = Directory.CreateDirectory(Path.Combine(root, "Reports"));
        var files = Directory.GetFiles(Path.Combine(root, "Screenshots"))
            .Where(path => Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".png" or ".jpeg").Order().ToArray();
        Assert.NotEmpty(files);
        using var report = new StreamWriter(Path.Combine(output.FullName, "after.tsv"));
        report.AutoFlush = true;
        report.WriteLine("name\tmain\ttalk\tobjective\tnpc\tf\tinteraction\tmarkers\tms");
        foreach (var path in files)
        {
            using var src = Cv2.ImRead(path);
            Assert.False(src.Empty(), Path.GetFileName(path));
            using var frame = new ImageRegion(src.Resize(new Size(1920, 1080)), 0, 0);
            Assert.True(QuestLayout.TryCreate(frame.Width, frame.Height, frame.Width, frame.Height,
                out var layout, out _, out _));
            Assert.True(QuestRegions.TryObjective(layout, out var tracker, out _));
            var timer = Stopwatch.StartNew();
            using var main = frame.Find(ElementRecognition.Get("PaimonMenu", frame));
            using var talkMatch = frame.Find(talkRule);
            var talk = talkMatch.IsExist();
            var markers = QuestVision.LocateMarkers(frame, layout, out var promptY);
            using var quest = new Mat(frame.SrcMat, tracker);
            var text = string.Concat(ocr.OcrResult(quest).Regions.Select(r => r.Text)).Replace(" ", "");
            var name = promptY is > 0 ? QuestVision.ReadInteraction(frame, layout, promptY.Value, ocr) : "";
            if (promptY.HasValue) Assert.Empty(markers);
            report.WriteLine(string.Join("\t", Path.GetFileName(path), main.IsExist(), talk, text,
                vision.ParseObjective(text), promptY.HasValue, name, string.Join(";", markers), timer.ElapsedMilliseconds));
        }
    }
}
