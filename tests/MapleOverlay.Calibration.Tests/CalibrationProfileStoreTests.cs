namespace MapleOverlay.Calibration.Tests;

public class CalibrationProfileStoreTests
{
    [Fact]
    public void Load_returns_null_when_nothing_is_saved()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Combine("missing-root"));

        Assert.Null(store.Load(CalibrationProfileTests.Key720));
        Assert.Empty(store.ListKeys());
    }

    [Fact]
    public void Save_and_Load_by_key()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);

        store.Save(CalibrationProfileTests.Sample());

        Assert.True(store.Exists(CalibrationProfileTests.Key720));
        Assert.True(Directory.Exists(temp.Combine("1280x720_default", "templates")));
        var loaded = store.Load(CalibrationProfileTests.Key720);
        Assert.NotNull(loaded);
        Assert.Equal("fatal", Assert.Single(loaded.Templates).Id);
    }

    [Fact]
    public void Save_replaces_the_previous_profile_and_leaves_no_temp_folders()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        store.Save(CalibrationProfileTests.Sample());

        var replacement = new CalibrationProfile(
            CalibrationProfileTests.Key720, new PixelSize(30, 30), CalibrationProfileTests.Regions720(), []);
        store.Save(replacement);

        var loaded = store.Load(CalibrationProfileTests.Key720)!;
        Assert.Equal(new PixelSize(30, 30), loaded.IconSize);
        Assert.Empty(loaded.Templates);
        Assert.False(File.Exists(temp.Combine("1280x720_default", "templates", "fatal.png")));
        Assert.Equal(["1280x720_default"], Directory.GetDirectories(temp.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void Keeps_one_profile_per_resolution_and_ui_scale()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        var large720 = new ProfileKey(new PixelSize(1280, 720), "large");
        var key1440 = new ProfileKey(new PixelSize(2560, 1440), "default");
        store.Save(CalibrationProfileTests.Sample());
        store.Save(new CalibrationProfile(large720, new PixelSize(40, 40), CalibrationProfileTests.Regions720(), []));
        store.Save(new CalibrationProfile(key1440, new PixelSize(64, 64), new Dictionary<string, PixelRect>(), []));
        Directory.CreateDirectory(temp.Combine("not-a-profile"));
        Directory.CreateDirectory(temp.Combine("800x600_default")); // no profile.json

        Assert.Equal(
            ["1280x720_default", "1280x720_large", "2560x1440_default"],
            store.ListKeys().Select(k => k.FileName));
        Assert.Equal(
            ["1280x720_default", "1280x720_large"],
            store.KeysForClientSize(new PixelSize(1280, 720)).Select(k => k.FileName));
        Assert.Equal(new PixelSize(40, 40), store.Load(large720)!.IconSize);
    }

    [Fact]
    public void Load_rejects_a_profile_in_the_wrong_folder()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        store.Save(CalibrationProfileTests.Sample());
        Directory.Move(temp.Combine("1280x720_default"), temp.Combine("1280x720_large"));

        Assert.Throws<CalibrationProfileException>(() => store.Load(new ProfileKey(new PixelSize(1280, 720), "large")));
    }

    [Fact]
    public void Delete_removes_the_profile()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        store.Save(CalibrationProfileTests.Sample());

        Assert.True(store.Delete(CalibrationProfileTests.Key720));
        Assert.False(store.Delete(CalibrationProfileTests.Key720));
        Assert.Null(store.Load(CalibrationProfileTests.Key720));
    }

    [Fact]
    public void Default_root_is_under_AppData()
    {
        var root = CalibrationProfileStore.DefaultRootDirectory;

        Assert.EndsWith(Path.Combine("MapleOverlay", "calibration"), root);
        Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), root);
    }
}
