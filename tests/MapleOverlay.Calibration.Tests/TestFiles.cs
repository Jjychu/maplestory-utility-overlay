namespace MapleOverlay.Calibration.Tests;

/// <summary>A fresh temp folder per test, deleted on dispose. Tests never touch the real AppData.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

/// <summary>Paths to files checked into the repo (golden screenshots, dev profile definitions).</summary>
internal static class RepoFiles
{
    private static readonly Lazy<string> RootPath = new(() =>
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MapleOverlay.sln")))
            {
                return dir.FullName;
            }
        }
        throw new InvalidOperationException("Can't find the repo root (MapleOverlay.sln) above the test output folder.");
    });

    public static string Root => RootPath.Value;

    public static string Screenshot(string fileName) => Path.Combine(RootPath.Value, "tests", "fixtures", "screenshots", fileName);

    public static string DevProfile(string fileName) => Path.Combine(RootPath.Value, "dev", "calibration-profiles", fileName);
}

/// <summary>Small synthetic images for tests.</summary>
internal static class Images
{
    /// <summary>An image where each pixel's B,G,R,A bytes encode its position, so crops are easy to check.</summary>
    public static TemplateImage Gradient(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                pixels[i] = (byte)x;
                pixels[i + 1] = (byte)y;
                pixels[i + 2] = (byte)(x + y);
                pixels[i + 3] = 255;
            }
        }
        return new TemplateImage(width, height, pixels);
    }
}
