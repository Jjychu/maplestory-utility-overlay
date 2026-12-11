using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.Calibration.Tests.Wizard;

public class FrameRecordingTests
{
    private static readonly PixelSize Client = new(200, 100);

    private static CapturedFrame Frame(byte shade, double seconds, int width = 200, int height = 100)
    {
        var pixels = new byte[width * height * 4];
        Array.Fill(pixels, shade);
        return new CapturedFrame(width, height, width * 4, pixels, TimeSpan.FromSeconds(seconds));
    }

    private static RecordedFrame Small(double seconds, int side = 10) =>
        new(TimeSpan.FromSeconds(seconds), [new RecordedCrop(new PixelRect(0, 0, side, side), new TemplateImage(side, side, new byte[side * side * 4]))]);

    [Fact]
    public void Recorder_keeps_only_the_region_crops_not_whole_frames()
    {
        var recorder = new FrameRecorder(Client, [new PixelRect(20, 10, 50, 8), new PixelRect(100, 40, 30, 30)]);

        Assert.True(recorder.Record(Frame(7, 0)));

        var clip = recorder.Freeze();
        var kept = Assert.Single(clip.Frames);
        Assert.Equal(50 * 8 * 4 + 30 * 30 * 4, kept.ByteSize);
        Assert.Equal(new PixelRect(20, 10, 50, 8), kept.Crops[0].Origin);
        Assert.Equal(7, kept.Crops[0].Image.Pixels.Span[0]);
    }

    [Fact]
    public void Recorder_ignores_frames_of_another_size_and_frames_after_it_was_stopped()
    {
        var recorder = new FrameRecorder(Client, [new PixelRect(0, 0, 10, 10)]);

        Assert.False(recorder.Record(Frame(1, 0, width: 100, height: 50)));
        Assert.True(recorder.Record(Frame(1, 0.1)));
        var clip = recorder.Freeze();
        Assert.False(recorder.Record(Frame(1, 0.2)));

        Assert.Equal(1, clip.Count);
    }

    [Fact]
    public void Regions_outside_the_client_are_dropped()
    {
        var recorder = new FrameRecorder(Client, [new PixelRect(190, 0, 50, 10), new PixelRect(0, 0, 10, 10)]);

        Assert.Equal(1, recorder.RegionCount);
    }

    [Fact]
    public void Buffer_drops_frames_older_than_the_duration()
    {
        var buffer = new FrameRingBuffer(TimeSpan.FromSeconds(10));
        for (var i = 0; i <= 30; i++)
        {
            buffer.Add(Small(i)); // one frame per second
        }

        var frames = buffer.Snapshot();
        Assert.Equal(11, frames.Count); // 20..30
        Assert.Equal(TimeSpan.FromSeconds(20), frames[0].Time);
    }

    [Fact]
    public void Memory_cap_drops_the_oldest_frames_first()
    {
        // 10x10 frames are 400 bytes each; room for 5.
        var buffer = new FrameRingBuffer(TimeSpan.FromMinutes(5), maxBytes: 2000);
        for (var i = 0; i < 12; i++)
        {
            buffer.Add(Small(i));
        }

        var frames = buffer.Snapshot();
        Assert.Equal(5, frames.Count);
        Assert.Equal(TimeSpan.FromSeconds(7), frames[0].Time);
        Assert.Equal(TimeSpan.FromSeconds(11), frames[^1].Time);
        Assert.Equal(2000, buffer.TotalBytes);
    }

    [Fact]
    public void Memory_cap_always_keeps_the_newest_frame_even_if_it_alone_is_too_big()
    {
        var buffer = new FrameRingBuffer(TimeSpan.FromSeconds(10), maxBytes: 100);
        buffer.Add(Small(0));
        buffer.Add(Small(1));

        Assert.Equal(TimeSpan.FromSeconds(1), Assert.Single(buffer.Snapshot()).Time);
    }

    [Fact]
    public void Default_cap_holds_ten_seconds_at_fifteen_fps_of_a_wide_buff_bar_well_under_200_MB()
    {
        // 1440p buff bar region, say 800x80: 256 KB a frame; 150 frames is about 38 MB.
        var buffer = new FrameRingBuffer();
        var crop = new RecordedCrop(new PixelRect(0, 0, 800, 80), new TemplateImage(800, 80, new byte[800 * 80 * 4]));
        for (var i = 0; i < 300; i++)
        {
            buffer.Add(new RecordedFrame(TimeSpan.FromSeconds(i / 15.0), [crop]));
        }

        Assert.InRange(buffer.Count, 150, 151);
        Assert.True(buffer.TotalBytes < FrameRingBuffer.DefaultMaxBytes);
    }

    [Fact]
    public void Compose_pastes_the_crops_back_at_their_client_positions_over_the_background()
    {
        var background = Images.Gradient(200, 100);
        var recorder = new FrameRecorder(Client, [new PixelRect(30, 20, 40, 10)]);
        recorder.Record(Frame(9, 0));
        var clip = recorder.Freeze();

        var composed = clip.Compose(0, background);

        Assert.Equal(Client, composed.Size);
        // Inside the crop: recorded pixels. Outside: the background.
        Assert.Equal(new byte[] { 9, 9, 9, 9 }, composed.Crop(new PixelRect(30, 20, 1, 1)).Pixels.ToArray());
        Assert.Equal(new byte[] { 9, 9, 9, 9 }, composed.Crop(new PixelRect(69, 29, 1, 1)).Pixels.ToArray());
        Assert.True(background.Crop(new PixelRect(29, 20, 1, 1)).PixelsEqual(composed.Crop(new PixelRect(29, 20, 1, 1))));
        Assert.True(background.Crop(new PixelRect(70, 30, 1, 1)).PixelsEqual(composed.Crop(new PixelRect(70, 30, 1, 1))));
    }

    [Fact]
    public void Compose_rejects_a_background_of_another_size()
    {
        var clip = new FrameRecorder(Client, [new PixelRect(0, 0, 10, 10)]).Freeze();

        Assert.Throws<ArgumentException>(() => clip.Compose(0, Images.Gradient(10, 10)));
    }

    [Fact]
    public void Scrubber_starts_at_the_newest_frame_and_clamps_at_both_ends()
    {
        var clip = new RecordedClip(Client, [Small(0), Small(0.5), Small(1), Small(1.5)]);
        var scrubber = new FrameScrubber(clip);

        Assert.Equal(3, scrubber.Index);
        Assert.False(scrubber.CanStepForward);
        scrubber.Step(1);
        Assert.Equal(3, scrubber.Index);
        scrubber.Step(-2);
        Assert.Equal(1, scrubber.Index);
        scrubber.Step(-10);
        Assert.Equal(0, scrubber.Index);
        Assert.False(scrubber.CanStepBack);
        scrubber.Seek(99);
        Assert.Equal(3, scrubber.Index);
    }

    [Fact]
    public void Scrubber_labels_the_offset_from_the_end()
    {
        var clip = new RecordedClip(Client, [Small(0), Small(0.5), Small(1), Small(1.5)]);
        var scrubber = new FrameScrubber(clip);

        Assert.Equal("Frame 4 of 4, the last one", scrubber.Label);
        scrubber.Seek(1);
        Assert.Equal("Frame 2 of 4, 1.0 s before the end", scrubber.Label);
    }

    [Fact]
    public void Scrubber_copes_with_an_empty_recording()
    {
        var scrubber = new FrameScrubber(new RecordedClip(Client, []));

        Assert.False(scrubber.HasFrames);
        scrubber.Step(1);
        Assert.Equal(0, scrubber.Index);
        Assert.Equal("No frames were recorded.", scrubber.Label);
    }
}
