using System.IO;
using MapleOverlay.Capture.Video;

namespace MapleOverlay.Capture.Tests.Video;

public class VideoFileTests
{
    // Made up: 3 s at 30 fps, 320 x 180, dark grey on the left and white on the right.
    private static readonly string Clip = Fixture("half-white-3s.mp4");

    private static string Fixture(string name)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "MapleOverlay.sln")))
        {
            folder = folder.Parent ?? throw new DirectoryNotFoundException("The repo wasn't found.");
        }
        return Path.Combine(folder.FullName, "tests", "fixtures", "video", name);
    }

    // Windows Server and the N editions come without Media Foundation; there is nothing to test there.
    private static VideoFile? Open()
    {
        try
        {
            return new VideoFile(Clip);
        }
        catch (VideoException ex) when (ex.InnerException is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    [Fact]
    public void Decodes_a_video_and_goes_back_in_it()
    {
        using var video = Open();
        if (video is null)
        {
            return;
        }
        Assert.Equal((320, 180), (video.Width, video.Height));
        Assert.InRange(video.Duration!.Value.TotalSeconds, 2.9, 3.2);

        var times = new List<double>();
        video.Read(picture =>
        {
            times.Add(picture.Time.TotalSeconds);
            var row = picture.Data.Slice(((picture.Top + 90) * picture.Stride) + picture.Left, picture.Width);
            Assert.InRange(row[40], 60, 82);
            Assert.InRange(row[280], 230, 240);
            return true;
        }, 15);
        Assert.InRange(times.Count, 43, 47);
        Assert.Equal(times.Order(), times);
        Assert.InRange(times[^1], 2.8, 3.1);

        Assert.True(video.GoTo(TimeSpan.FromSeconds(1.5)));
        var first = -1.0;
        video.Read(picture =>
        {
            first = picture.Time.TotalSeconds;
            return false;
        }, 15);
        Assert.InRange(first, 0.5, 1.6);
    }

    [Fact]
    public void A_file_that_is_no_video_says_so()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".mp4");
        File.WriteAllText(path, "not a video");
        try
        {
            Assert.Throws<VideoException>(() => new VideoFile(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
