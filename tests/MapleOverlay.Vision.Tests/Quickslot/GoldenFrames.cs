using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Compression;
using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Tests.Quickslot;

/// <summary>
/// Loads golden screenshots from <c>tests/fixtures/screenshots</c> as BGRA <see cref="CapturedFrame"/>s.
/// Uses a tiny PNG decoder (8-bit RGB/RGBA, non-interlaced, which is what the fixtures are) so the Vision
/// tests need no image package.
/// </summary>
internal static class GoldenFrames
{
    private static readonly ConcurrentDictionary<string, (int Width, int Height, byte[] Bgra)> Cache = new();

    private static readonly Lazy<string> ScreenshotDir = new(() =>
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MapleOverlay.sln")))
            {
                return Path.Combine(dir.FullName, "tests", "fixtures", "screenshots");
            }
        }
        throw new InvalidOperationException("Can't find the repo root (MapleOverlay.sln) above the test output folder.");
    });

    /// <summary>A golden screenshot as a frame stamped with <paramref name="timestamp"/>.</summary>
    public static CapturedFrame Load(string fileName, TimeSpan timestamp = default)
    {
        var (width, height, bgra) = Cache.GetOrAdd(fileName, name => DecodePng(File.ReadAllBytes(Path.Combine(ScreenshotDir.Value, name))));
        return new CapturedFrame(width, height, width * CapturedFrame.BytesPerPixel, bgra, timestamp);
    }

    /// <summary>The files as a sequence of frames, <paramref name="frameInterval"/> apart (default 15 fps).</summary>
    public static IEnumerable<CapturedFrame> Sequence(IEnumerable<string> fileNames, TimeSpan? frameInterval = null)
    {
        var interval = frameInterval ?? TimeSpan.FromSeconds(1.0 / 15);
        var t = TimeSpan.Zero;
        foreach (var name in fileNames)
        {
            yield return Load(name, t);
            t += interval;
        }
    }

    internal static (int Width, int Height, byte[] Bgra) DecodePng(byte[] file)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (file.Length < 8 || !file.AsSpan(0, 8).SequenceEqual(signature))
        {
            throw new InvalidDataException("Not a PNG file.");
        }

        int width = 0, height = 0, channels = 0;
        using var idat = new MemoryStream();
        var pos = 8;
        while (pos + 8 <= file.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(pos));
            var type = System.Text.Encoding.ASCII.GetString(file, pos + 4, 4);
            var data = file.AsSpan(pos + 8, length);
            if (type == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(data);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                var bitDepth = data[8];
                var colorType = data[9];
                var interlace = data[12];
                channels = colorType switch { 2 => 3, 6 => 4, _ => 0 };
                if (bitDepth != 8 || channels == 0 || interlace != 0)
                {
                    throw new NotSupportedException("Only 8-bit, non-interlaced RGB/RGBA PNGs are supported.");
                }
            }
            else if (type == "IDAT")
            {
                idat.Write(data);
            }
            else if (type == "IEND")
            {
                break;
            }
            pos += 12 + length;
        }

        var rowBytes = width * channels;
        var raw = new byte[(rowBytes + 1) * height];
        idat.Position = 0;
        using (var z = new ZLibStream(idat, CompressionMode.Decompress))
        {
            z.ReadExactly(raw);
        }

        var bgra = new byte[width * height * 4];
        var prev = new byte[rowBytes];
        var cur = new byte[rowBytes];
        for (var y = 0; y < height; y++)
        {
            var filter = raw[y * (rowBytes + 1)];
            raw.AsSpan(y * (rowBytes + 1) + 1, rowBytes).CopyTo(cur);
            Unfilter(filter, cur, prev, channels);
            for (var x = 0; x < width; x++)
            {
                var s = x * channels;
                var d = (y * width + x) * 4;
                bgra[d] = cur[s + 2];
                bgra[d + 1] = cur[s + 1];
                bgra[d + 2] = cur[s];
                bgra[d + 3] = channels == 4 ? cur[s + 3] : (byte)255;
            }
            (prev, cur) = (cur, prev);
        }
        return (width, height, bgra);
    }

    private static void Unfilter(byte filter, byte[] cur, byte[] prev, int bpp)
    {
        for (var i = 0; i < cur.Length; i++)
        {
            int a = i >= bpp ? cur[i - bpp] : 0;
            int b = prev[i];
            int c = i >= bpp ? prev[i - bpp] : 0;
            cur[i] = filter switch
            {
                0 => cur[i],
                1 => (byte)(cur[i] + a),
                2 => (byte)(cur[i] + b),
                3 => (byte)(cur[i] + ((a + b) >> 1)),
                4 => (byte)(cur[i] + Paeth(a, b, c)),
                _ => throw new InvalidDataException($"Unknown PNG filter {filter}."),
            };
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}

/// <summary>Quickslot cell boxes in the golden screenshots (cell including its 1 px dark border).</summary>
internal static class GoldenCells
{
    // 720p default UI: 32 px cells on a 35 px pitch; first column at x 709, rows at y 640 and 675.
    public static readonly QuickslotBox E720 = new(779, 640, 32, 32);
    public static readonly QuickslotBox R720 = new(814, 640, 32, 32);
    public static readonly QuickslotBox F720 = new(814, 675, 32, 32);

    // 1440p ideal UI: 64 px cells on a 70 px pitch; first column at x 1420, rows at y 1280 and 1350.
    public static readonly QuickslotBox E1440 = new(1560, 1280, 64, 64);
    public static readonly QuickslotBox R1440 = new(1630, 1280, 64, 64);
    public static readonly QuickslotBox F1440 = new(1630, 1350, 64, 64);
}

/// <summary>Collects published events.</summary>
internal sealed class RecordingPublisher : Core.Events.IEventPublisher
{
    public List<Core.Events.IOverlayEvent> Events { get; } = [];

    public void Publish(Core.Events.IOverlayEvent evt) => Events.Add(evt);
}
