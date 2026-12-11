using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core.Detection;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Capture.Tests;

public sealed class FolderFrameSourceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("maple-frames-").FullName;
    private readonly FakeClock _clock = new();

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Plays_pngs_in_file_name_order_and_ignores_other_files()
    {
        WritePng("b.png", Colors.Lime);
        WritePng("a.png", Colors.Red);
        WritePng("C.PNG", Colors.Blue);
        File.WriteAllText(Path.Combine(_folder, "notes.txt"), "not a frame");
        using var source = new FolderFrameSource(_folder, _clock, loop: false);

        Assert.Equal(["a.png", "b.png", "C.PNG"], source.Files.Select(Path.GetFileName));
        Assert.Equal(Colors.Red, PixelAt(source.TryGetFrame()!, 0, 0));
        Assert.Equal(Colors.Lime, PixelAt(source.TryGetFrame()!, 0, 0));
        Assert.Equal(Colors.Blue, PixelAt(source.TryGetFrame()!, 0, 0));
        Assert.Null(source.TryGetFrame());
    }

    [Fact]
    public void Loops_back_to_the_first_file_by_default()
    {
        WritePng("1.png", Colors.Red);
        WritePng("2.png", Colors.Blue);
        using var source = new FolderFrameSource(_folder, _clock);

        var colors = Enumerable.Range(0, 5).Select(_ => PixelAt(source.TryGetFrame()!, 0, 0)).ToList();

        Assert.Equal([Colors.Red, Colors.Blue, Colors.Red, Colors.Blue, Colors.Red], colors);
    }

    [Fact]
    public void Frames_are_bgra_with_size_and_clock_timestamp()
    {
        WritePng("frame.png", Colors.Black, width: 3, height: 2, (2, 1, Color.FromRgb(10, 20, 30)));
        _clock.AdvanceSeconds(7.5);
        using var source = new FolderFrameSource(_folder, _clock);

        var frame = source.TryGetFrame()!;

        Assert.Equal(3, frame.Width);
        Assert.Equal(2, frame.Height);
        Assert.Equal(12, frame.Stride);
        Assert.Equal(TimeSpan.FromSeconds(7.5), frame.Timestamp);
        var offset = 1 * frame.Stride + 2 * CapturedFrame.BytesPerPixel;
        Assert.Equal(new byte[] { 30, 20, 10, 255 }, frame.Pixels.Slice(offset, 4).ToArray()); // B, G, R, A
    }

    [Fact]
    public void An_empty_folder_gives_no_frames()
    {
        using var source = new FolderFrameSource(_folder, _clock);

        Assert.Empty(source.Files);
        Assert.Null(source.TryGetFrame());
    }

    [Fact]
    public void A_missing_folder_throws()
    {
        Assert.Throws<DirectoryNotFoundException>(
            () => new FolderFrameSource(Path.Combine(_folder, "nope"), _clock));
    }

    [Fact]
    public void Works_with_CaptureService()
    {
        WritePng("1.png", Colors.Red);
        using var source = new FolderFrameSource(_folder, _clock, loop: false);
        using var service = new CaptureService(source);
        Color? seen = null;
        service.FrameCaptured += (_, f) => seen = PixelAt(f, 0, 0);

        Assert.True(service.CaptureOnce());
        Assert.False(service.CaptureOnce());

        Assert.Equal(Colors.Red, seen);
    }

    [Theory]
    [InlineData("01_720p_quickslot-white-flash-R_no-boss-bar.png", 1280, 720)]
    [InlineData("09_1440p_boss-bar_buff-timers.png", 2560, 1440)]
    public void Loads_the_golden_screenshots(string file, int width, int height)
    {
        var frame = FolderFrameSource.LoadPng(Path.Combine(FixturesFolder(), file), TimeSpan.Zero);

        Assert.Equal(width, frame.Width);
        Assert.Equal(height, frame.Height);
    }

    internal static string FixturesFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "MapleOverlay.sln")))
        {
            dir = dir.Parent;
        }
        return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("Repo root not found."),
            "tests", "fixtures", "screenshots");
    }

    internal static Color PixelAt(CapturedFrame frame, int x, int y)
    {
        var p = frame.Pixels.Span.Slice(y * frame.Stride + x * CapturedFrame.BytesPerPixel, 4);
        return Color.FromArgb(p[3], p[2], p[1], p[0]);
    }

    private void WritePng(string name, Color fill, int width = 2, int height = 2, params (int X, int Y, Color Color)[] dots)
    {
        var stride = width * 4;
        var pixels = new byte[stride * height];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = fill.B;
            pixels[i + 1] = fill.G;
            pixels[i + 2] = fill.R;
            pixels[i + 3] = 255;
        }
        foreach (var (x, y, color) in dots)
        {
            var i = y * stride + x * 4;
            pixels[i] = color.B;
            pixels[i + 1] = color.G;
            pixels[i + 2] = color.R;
        }

        // Saved as 24-bit RGB, like real screenshots, so the loader's format conversion is exercised too.
        var bgra = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bgra, PixelFormats.Rgb24, null, 0)));
        using var stream = File.Create(Path.Combine(_folder, name));
        encoder.Save(stream);
    }
}
