using System.IO;
using MapleOverlay.Calibration;
using MapleOverlay.Capture.Video;

namespace MapleOverlay.App.Tests.FightVideos;

/// <summary>A video drawn from the screenshots: a boss fight at 720p with Battle Analysis open, going through its totals.</summary>
internal sealed class DrawnVideo : IVideoSource, IDisposable
{
    internal const string BossBar = "screenshots/03_720p_boss-bar_buff-timers.png", NoUi = "screenshots/33_1080p-ideal_cutscene-a_no-ui.png",
        NoBossBar = "screenshots/01_720p_quickslot-white-flash-R_no-boss-bar.png";

    private readonly TemplateImage _scene;
    private readonly List<(double From, int X, int Y, TemplateImage Picture)> _parts = [];
    private TimeSpan _at;

    public DrawnVideo(double seconds, string scene = BossBar)
    {
        Duration = TimeSpan.FromSeconds(seconds);
        _scene = Load(scene);
    }

    public int Width => _scene.Width;

    public int Height => _scene.Height;

    public TimeSpan? Duration { get; }

    /// <summary>Called for each picture handed over.</summary>
    public Action<TimeSpan>? Shown { get; set; }

    public bool IsClosed { get; private set; }

    /// <summary>Draws a picture over the scene from a moment on.</summary>
    public DrawnVideo Put(double from, int x, int y, string file)
    {
        _parts.Add((from, x, y, Load(file)));
        return this;
    }

    /// <summary>The Battle Analysis panel, with a new total every <paramref name="every"/> seconds.</summary>
    public DrawnVideo WithDamage(double every = 1)
    {
        var from = 0.0;
        foreach (var file in Directory.GetFiles(Folder("battle-analysis"), "*.png").Order(StringComparer.Ordinal))
        {
            _parts.Add((from, 236, 343, TemplateImage.LoadPng(file)));
            from += every;
        }
        return this;
    }

    /// <summary>False for a file that can only be gone through from its start.</summary>
    public bool CanJump { get; init; } = true;

    /// <summary>How many seconds before the moment asked for a jump lands.</summary>
    public double JumpsShort { get; init; }

    public bool GoTo(TimeSpan time)
    {
        if (!CanJump && time > TimeSpan.Zero)
        {
            return false;
        }
        _at = time > TimeSpan.FromSeconds(JumpsShort) ? time - TimeSpan.FromSeconds(JumpsShort) : TimeSpan.Zero;
        return true;
    }

    public void Read(OnPicture picture, double perSecond, CancellationToken cancel = default)
    {
        var step = TimeSpan.FromSeconds(1 / perSecond);
        byte[]? drawn = null;
        var shown = -1;
        for (; _at < Duration && !cancel.IsCancellationRequested; _at += step)
        {
            var count = _parts.Count(p => p.From <= _at.TotalSeconds);
            if (drawn is null || count != shown)
            {
                (drawn, shown) = (Draw(_at.TotalSeconds), count);
            }
            Shown?.Invoke(_at);
            if (!picture(new VideoPicture(drawn, Width, Height, 0, 0, Width, Height, _at, false, false)))
            {
                _at += step;
                return;
            }
        }
    }

    public void Dispose() => IsClosed = true;

    private byte[] Draw(double seconds)
    {
        var bgra = _scene.Pixels.ToArray();
        foreach (var (_, left, top, picture) in _parts.Where(p => p.From <= seconds))
        {
            for (var y = 0; y < picture.Height; y++)
            {
                picture.Pixels.Slice(y * picture.Width * 4, picture.Width * 4).CopyTo(bgra.AsMemory((((top + y) * Width) + left) * 4));
            }
        }
        // To NV12 by BT.709, one colour for each 2 x 2.
        var nv12 = new byte[Width * Height * 3 / 2];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var i = ((y * Width) + x) * 4;
                var level = (0.0722 * bgra[i]) + (0.7152 * bgra[i + 1]) + (0.2126 * bgra[i + 2]);
                nv12[(y * Width) + x] = (byte)(16.5 + (level * 219 / 255));
                if (((x | y) & 1) == 0)
                {
                    var colours = ((Height + (y / 2)) * Width) + x;
                    nv12[colours] = (byte)(128.5 + ((bgra[i] - level) / 1.8556 * 224 / 255));
                    nv12[colours + 1] = (byte)(128.5 + ((bgra[i + 2] - level) / 1.5748 * 224 / 255));
                }
            }
        }
        return nv12;
    }

    private static TemplateImage Load(string file) => TemplateImage.LoadPng(Folder(file));

    private static string Folder(string name)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "MapleOverlay.sln")))
        {
            folder = folder.Parent ?? throw new DirectoryNotFoundException("The repo wasn't found.");
        }
        return Path.Combine(folder.FullName, "tests", "fixtures", name);
    }
}
