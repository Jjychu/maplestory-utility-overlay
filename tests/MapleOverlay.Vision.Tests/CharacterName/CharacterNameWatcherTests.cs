using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.CharacterName;

namespace MapleOverlay.Vision.Tests.CharacterName;

/// <summary>Noticing that the name changed. The "names" here are blocks of the name's colour.</summary>
public sealed class CharacterNameWatcherTests
{
    private const int Width = 1280;
    private const int Height = 720;

    private readonly CharacterNameWatcher _watcher = new();
    private int _second;

    // One look a second: a block of name-coloured pixels starting at x (none when null), plus moving specks.
    private NameChange? Look(int? x, int speck = -1)
    {
        var pixels = new byte[Width * Height * 4];
        void Paint(int px, int py)
        {
            var i = (py * Width + px) * 4;
            (pixels[i], pixels[i + 1], pixels[i + 2]) = (225, 218, 196);
        }
        var (_, top, _, _) = CharacterNameReader.Region(Width, Height);
        for (var row = 0; x is { } left && row < 10; row++)
        {
            for (var column = 0; column < 30; column++)
            {
                Paint(left + column, top + 20 + row);
            }
        }
        for (var i = 0; speck >= 0 && i < 40; i++)
        {
            Paint((speck * 41 + i * 3) % 300, top + 2 + i % 3);
        }
        return _watcher.Sample(new CapturedFrame(Width, Height, Width * 4, pixels, TimeSpan.FromSeconds(++_second)));
    }

    private List<bool> Looks(int count, int? x) => Enumerable.Range(0, count).Select(_ => Look(x) is not null).ToList();

    [Fact]
    public void A_name_that_holds_still_is_handed_out_once() =>
        Assert.Equal([false, false, true, false, false, false], Looks(6, 70));

    [Fact]
    public void Another_name_is_handed_out_within_three_looks()
    {
        Looks(5, 70);

        Assert.Equal([false, false, true, false], Looks(4, 120));
    }

    [Fact]
    public void The_two_pictures_are_of_the_name_area()
    {
        Look(70);
        Look(70);
        var change = Look(70)!;

        var (_, _, w, h) = CharacterNameReader.Region(Width, Height);
        Assert.Equal(w * h * 4, change.First.Length);
        Assert.Equal(w * h * 4, change.Second.Length);
    }

    [Fact]
    public void A_hidden_name_that_comes_back_the_same_is_not_handed_out_again()
    {
        Looks(5, 70);

        Assert.DoesNotContain(true, Looks(5, null));
        Assert.DoesNotContain(true, Looks(5, 70));
    }

    [Fact]
    public void Map_pixels_moving_behind_the_bar_change_nothing()
    {
        var handedOut = Enumerable.Range(0, 20).Count(i => Look(70, speck: i) is not null);

        Assert.Equal(1, handedOut);
    }

    [Fact]
    public void A_name_that_could_not_be_read_is_handed_out_again_a_few_times()
    {
        var handedOut = 0;
        for (var i = 0; i < 100; i++)
        {
            if (Look(70) is not null)
            {
                handedOut++;
                _watcher.Retry();
            }
        }

        Assert.Equal(1 + CharacterNameWatcher.Retries, handedOut);
    }

    [Fact]
    public void Looks_are_a_second_apart()
    {
        var pixels = new byte[Width * Height * 4];
        for (var i = 0; i < 30; i++)
        {
            Assert.Null(_watcher.Sample(new CapturedFrame(Width, Height, Width * 4, pixels, TimeSpan.FromMilliseconds(i * 66))));
        }
    }

    [Fact]
    public void A_longer_interval_looks_less_often()
    {
        _watcher.Every = TimeSpan.FromSeconds(2);

        // One frame a second, so only every second one is looked at: the third look is the fifth frame.
        Assert.Equal([false, false, false, false, true, false], Looks(6, 70));
    }

    [Fact]
    public void A_frame_not_read_at_the_name_area_is_ignored()
    {
        var pixels = new byte[Width * Height * 4];
        var frame = new CapturedFrame(Width, Height, Width * 4, pixels, TimeSpan.FromSeconds(1), [new Core.ClientRect(0, 0, 10, 10)]);

        Assert.Null(_watcher.Sample(frame));
    }
}
