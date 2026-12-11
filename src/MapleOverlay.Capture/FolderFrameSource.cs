using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.Capture;

/// <summary>
/// Plays back a folder of PNG screenshots as frames, in file-name order, one file per <see cref="TryGetFrame"/>.
/// For tests and for working on detectors without the game running.
/// </summary>
public sealed class FolderFrameSource : IFrameSource
{
    private readonly IClock _clock;
    private readonly bool _loop;
    private int _next;

    /// <param name="folder">Folder holding the *.png files (subfolders are ignored).</param>
    /// <param name="clock">Stamps each frame with <see cref="IClock.Now"/>.</param>
    /// <param name="loop">Start again from the first file after the last; otherwise return null from then on.</param>
    public FolderFrameSource(string folder, IClock clock, bool loop = true)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(clock);
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"Frame folder not found: {folder}");
        }
        _clock = clock;
        _loop = loop;
        Files = Directory.EnumerateFiles(folder, "*.png", SearchOption.TopDirectoryOnly)
            .Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>The PNG files that will be played, in order.</summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>Index into <see cref="Files"/> of the next frame.</summary>
    public int NextIndex => _next;

    public CapturedFrame? TryGetFrame()
    {
        if (Files.Count == 0)
        {
            return null;
        }
        if (_next >= Files.Count)
        {
            if (!_loop)
            {
                return null;
            }
            _next = 0;
        }
        return LoadPng(Files[_next++], _clock.Now);
    }

    public void Dispose()
    {
    }

    /// <summary>Decodes an image file (PNG, or anything else WIC can read) into a 32-bit BGRA frame.</summary>
    public static CapturedFrame LoadPng(string path, TimeSpan timestamp)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var stream = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapSource bitmap = decoder.Frames[0];
        if (bitmap.Format != PixelFormats.Bgra32)
        {
            bitmap = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        }

        var stride = bitmap.PixelWidth * CapturedFrame.BytesPerPixel;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        return new CapturedFrame(bitmap.PixelWidth, bitmap.PixelHeight, stride, pixels, timestamp);
    }
}
