using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Tests.Wizard;

public class ProfileResolverTests
{
    private static readonly PixelSize P720 = new(1280, 720);
    private static readonly PixelSize P1080 = new(1920, 1080);

    private static CalibrationProfile ProfileFor(PixelSize size, string uiScale, bool withIcon = true)
    {
        var bar = new PixelRect(10, 10, 300, 40);
        var icon = new PixelRect(12, 12, 20, 20);
        var templates = withIcon
            ? [new IconTemplate("fatal", "Fatal", [KnownRegions.BuffBar], icon, Images.Gradient(20, 20))]
            : Array.Empty<IconTemplate>();
        return new CalibrationProfile(new ProfileKey(size, uiScale), new PixelSize(20, 20),
            new Dictionary<string, PixelRect> { [KnownRegions.BuffBar] = bar }, templates);
    }

    private static CalibrationCheck Resolve(CalibrationProfileStore store, PixelSize size, string uiScale) =>
        ProfileResolver.Resolve(store, size, uiScale, CalibrationSessionTests.Fatal);

    [Fact]
    public void First_run_needs_calibration()
    {
        using var temp = new TempDirectory();

        var check = Resolve(new CalibrationProfileStore(temp.Path), P1080, "default");

        Assert.True(check.NeedsCalibration);
        Assert.Equal(CalibrationReason.FirstTime, check.Reason);
    }

    [Fact]
    public void A_matching_complete_profile_is_ready()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        store.Save(ProfileFor(P1080, "ideal"));

        var check = Resolve(store, P1080, "ideal");

        Assert.Equal(CalibrationStatus.Ready, check.Status);
        Assert.NotNull(check.Profile);
    }

    [Fact]
    public void Changing_resolution_needs_calibration()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        store.Save(ProfileFor(P720, "default"));

        var check = Resolve(store, P1080, "default");

        Assert.Equal(CalibrationStatus.NoProfile, check.Status);
        Assert.Equal(CalibrationReason.ResolutionChanged, check.Reason);
    }

    [Fact]
    public void Changing_ui_size_above_720p_needs_calibration()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        store.Save(ProfileFor(P1080, "default"));

        var check = Resolve(store, P1080, "ideal");

        Assert.Equal(CalibrationReason.UiScaleChanged, check.Reason);
    }

    [Theory]
    [InlineData("default", "default-filtered")]
    [InlineData("default", "ideal")]
    [InlineData("ideal", "default")]
    [InlineData("default-filtered", "ideal")]
    public void At_720p_switching_between_the_ui_sizes_does_not_need_calibration(string saved, string selected)
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        store.Save(ProfileFor(P720, saved));

        var check = Resolve(store, P720, selected);

        Assert.Equal(CalibrationStatus.Ready, check.Status);
    }

    [Fact]
    public void A_profile_saved_as_filtered_counts_as_default()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        store.Save(ProfileFor(P1080, "default-filtered"));

        Assert.Equal(CalibrationStatus.Ready, Resolve(store, P1080, "default").Status);
        Assert.Equal(CalibrationStatus.NoProfile, Resolve(store, P1080, "ideal").Status);
        Assert.Equal("default", ProfileResolver.Normalize("default-filtered"));
    }

    [Fact]
    public void A_profile_missing_something_a_module_needs_is_incomplete()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        store.Save(ProfileFor(P1080, "default", withIcon: false));

        var check = Resolve(store, P1080, "default");

        Assert.Equal(CalibrationStatus.Incomplete, check.Status);
        Assert.Equal(["fatal"], check.Gaps!.MissingIcons.Select(i => i.IconId));
        Assert.NotNull(check.Profile);
    }

    [Fact]
    public void A_corrupt_profile_needs_calibration_instead_of_throwing()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        store.Save(ProfileFor(P1080, "default"));
        File.WriteAllText(Path.Combine(store.DirectoryFor(new ProfileKey(P1080, "default")), "profile.json"), "{ not json");

        var check = Resolve(store, P1080, "default");

        Assert.Equal(CalibrationReason.Corrupt, check.Reason);
    }
}
