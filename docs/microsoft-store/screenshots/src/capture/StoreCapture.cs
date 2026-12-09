using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.App.Tests.Import;
using Miploo.App.Views.Import;
using Miploo.Core;

namespace Miploo.App.Tests;

/// <summary>Captures the app's own views for the Microsoft Store screenshots (docs/microsoft-store/screenshots/src).
/// Runs only when MIPLOO_CAPTURE_OUT names an output folder and MIPLOO_REPO the repository root; otherwise it does
/// nothing. Everything is drawn by the app's real code on Avalonia's headless platform with Skia.</summary>
public sealed class StoreCapture
{
    private static readonly string? Out = Environment.GetEnvironmentVariable("MIPLOO_CAPTURE_OUT");
    private static readonly string? Repo = Environment.GetEnvironmentVariable("MIPLOO_REPO");

    private const double Scale = 2;

    /// <summary>The speech lines the screenshots show, each from the core's own pools (SpeechLines.Pools.cs:
    /// landed, petted, fell asleep; GreetingExchanges.*.cs: the "hi" greeting), by the file name they are written to.
    /// Only one bubble is ever on screen at a time (SpeechFloor), so each frame shows one.</summary>
    private static readonly Dictionary<string, (string Name, string Text)[]> Lines = new()
    {
        ["en"] = [("landed", "Oof. Landed."), ("petted", "Purr… don't stop"), ("greeting", "Oh, hi there!"), ("asleep", "Zzz…")],
        ["tr"] = [("landed", "Of! İndim."), ("petted", "Mırr… devam et"), ("greeting", "Naber, nasılsın?"), ("asleep", "Zzz…")],
    };

    [Fact]
    public void ImportWindow()
    {
        if (Out is null || Repo is null)
        {
            return;
        }
        foreach (var language in new[] { "en", "tr" })
        {
            HeadlessApp.Run(() => CaptureImport(language));
        }
    }

    private static void CaptureImport(string language)
    {
        using var harness = new ImportHarness();
        using var sheetFolder = new TempDirectory("miploo-capture-sheet");
        Directory.CreateDirectory(sheetFolder.Path);
        var sheet = Path.Combine(sheetFolder.Path, "sample-grid8-chatgpt.png");
        File.Copy(Path.Combine(Repo!, "docs", "prototype", "sample-grid8-chatgpt.png"), sheet);
        var rows = GridSheetProcessor.Process(new SkiaImageFile().Read(sheet));
        var rex = harness.Library.AddPet("Rex").Id;
        var mia = harness.Library.AddPet("Mia").Id;
        harness.Library.Writing(mia, store => GridImporter.Save(rows, new Dictionary<PetAction, IReadOnlyCollection<int>>(), store));
        harness.Library.Writing(rex, store => GridImporter.Save(rows, new Dictionary<PetAction, IReadOnlyCollection<int>>(), store));

        ImportWindow? window = null;
        var controller = harness.Controller(actions =>
            window = new ImportWindow(actions, new NoPicker(), () => language, _ => { }));
        controller.Open();
        harness.Work.RunAll();
        Dispatcher.UIThread.RunJobs();
        controller.Select(rex);
        harness.Work.RunAll();
        Dispatcher.UIThread.RunJobs();
        controller.FileChosen(sheet);
        harness.Work.RunAll();
        Dispatcher.UIThread.RunJobs();

        ReplaceIconGlyphs(window!);
        window!.Width = Miploo.App.Shell.Import.ImportWindowFit.IdealWidth;
        window.Height = Miploo.App.Shell.Import.ImportWindowFit.IdealHeight;
        HeadlessWindowExtensions.SetRenderScaling(window, Scale);
        Dispatcher.UIThread.RunJobs();
        using (HeadlessWindowExtensions.CaptureRenderedFrame(window))
        {
        }
        Dispatcher.UIThread.RunJobs();
        using var frame = HeadlessWindowExtensions.CaptureRenderedFrame(window)
            ?? throw new InvalidOperationException("no frame");
        Directory.CreateDirectory(Out!);
        frame.Save(Path.Combine(Out!, $"import-window-{language}@2x.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        File.WriteAllText(Path.Combine(Out!, $"import-window-{language}.title.txt"), window.Title);
        window.Close();
    }

    [Fact]
    public void Bubbles()
    {
        if (Out is null)
        {
            return;
        }
        var folder = Path.Combine(Out, "bubbles");
        Directory.CreateDirectory(folder);
        foreach (var (language, lines) in Lines)
        {
            foreach (var (name, text) in lines)
            {
                // Display scale 1, small pet: one physical pixel per bubble pixel, the bubble's own pixel grid. The
                // pages scale it up by whole numbers, nearest neighbour, as the app does at higher scales.
                var path = Path.Combine(folder, $"{language}-{name}.png");
                var code = BubbleDump.Write(text, path, 1, PetSize.Small, TextWriter.Null, Console.Error);
                Assert.Equal(0, code);
            }
        }
    }

    [Fact]
    public void Sprites()
    {
        if (Out is null || Repo is null)
        {
            return;
        }
        var folder = Path.Combine(Out, "sprites");
        Directory.CreateDirectory(folder);
        PawIcon.CreateImage().WritePng(Path.Combine(Out, "paw-icon.png"));
        var images = new SkiaImageFile();
        var dog = GridSheetProcessor.Process(images.Read(Path.Combine(Repo, "Sources", "ScreenPet", "Resources", "sample-pet.webp")));
        foreach (var row in dog)
        {
            var frames = row.Result.Sheet?.Frames ?? [];
            for (var index = 0; index < frames.Count; index++)
            {
                frames[index].WritePng(Path.Combine(folder, $"dog-{row.Action.RawValue}-{index + 1}.png"));
            }
        }
        var cat = SpriteSheetProcessor.Process(images.Read(Path.Combine(Repo, "docs", "prototype", "sample-walk-chatgpt.png")));
        for (var index = 0; index < cat.Frames.Count; index++)
        {
            cat.Frames[index].WritePng(Path.Combine(folder, $"cat-walk-{index + 1}.png"));
        }
    }

    /// <summary>Outlines for the Windows icon-font glyphs this state shows (Segoe Fluent Icons is not on macOS, where
    /// the glyphs would draw as empty boxes), on a 16-unit square, drawn in the glyph's own colour and size.</summary>
    private static readonly Dictionary<string, string> GlyphPaths = new()
    {
        [""] = "M8,1.5 V14.5 M1.5,8 H14.5",
        [""] = "M11,2 L14,5 L5,14 L1.8,14.2 L2,11 Z M9.5,3.5 L12.5,6.5",
        [""] = "M1.5,3.5 H14.5 M6,3.5 V1.8 H10 V3.5 M3,3.5 L3.9,14.5 H12.1 L13,3.5 M6.5,6.5 V11.8 M9.5,6.5 V11.8",
    };

    private static void ReplaceIconGlyphs(Avalonia.Controls.Window window)
    {
        Dispatcher.UIThread.RunJobs();
        var blocks = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window)
            .OfType<Avalonia.Controls.TextBlock>()
            .Where(block => block.Text is { Length: 1 } text && text[0] is >= '' and <= '')
            .ToList();
        foreach (var block in blocks)
        {
            if (!block.IsEffectivelyVisible)
            {
                continue;
            }
            if (!GlyphPaths.TryGetValue(block.Text!, out var data))
            {
                throw new InvalidOperationException($"no outline for glyph U+{(int)block.Text![0]:X4}");
            }
            var side = block.FontSize;
            var path = new Avalonia.Controls.Shapes.Path
            {
                Data = Avalonia.Media.Geometry.Parse(data),
                Stroke = block.Foreground,
                StrokeThickness = 1.1,
                StrokeLineCap = Avalonia.Media.PenLineCap.Round,
                StrokeJoin = Avalonia.Media.PenLineJoin.Round,
                Stretch = Avalonia.Media.Stretch.None,
                RenderTransform = new Avalonia.Media.ScaleTransform(side / 16, side / 16),
                RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative),
            };
            var holder = new Avalonia.Controls.Panel
            {
                Width = side,
                Height = side,
                Margin = block.Margin,
                HorizontalAlignment = block.HorizontalAlignment,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Children = { path },
            };
            switch (Avalonia.VisualTree.VisualExtensions.GetVisualParent(block))
            {
                case Avalonia.Controls.Panel panel when panel.Children.IndexOf(block) is >= 0 and var at:
                    panel.Children[at] = holder;
                    break;
                default:
                    if (block.Parent is Avalonia.Controls.ContentControl content)
                    {
                        content.Content = holder;
                        break;
                    }
                    if (Avalonia.LogicalTree.LogicalExtensions.GetLogicalParent(block) is Avalonia.Controls.ContentControl logical)
                    {
                        logical.Content = holder;
                        break;
                    }
                    throw new InvalidOperationException("glyph in an unknown parent");
            }
        }
    }

    private sealed class NoPicker : IImageFilePicker
    {
        public Task<string?> Pick(Avalonia.Controls.TopLevel owner, string language) => Task.FromResult<string?>(null);
    }
}
