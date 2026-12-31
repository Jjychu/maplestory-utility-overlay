using System.Net.Http;
using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.App.Updates;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Updates;

public class UpdateCheckTests
{
    private static readonly ReleaseVersion Current = ReleaseVersion.Parse("1.0.0");
    private readonly List<string> _log = [];

    [Theory]
    [InlineData("v1.1.0", true)]
    [InlineData("1.0.1", true)]
    [InlineData("v1.0.0", false)]
    [InlineData("v0.9.0", false)]
    [InlineData("v1.1.0-beta.1", false)]
    [InlineData("nightly", false)]
    public void Offers_only_newer_stable_versions(string tag, bool offered)
    {
        var update = UpdateChecker.Evaluate(Release(tag), Current, _log.Add);

        Assert.Equal(offered, update is not null);
        if (update is not null)
        {
            Assert.Equal(ReleaseVersion.Parse(tag), update.Latest);
            Assert.Same(Current, update.Current);
        }
    }

    [Fact]
    public void Ignores_releases_flagged_prerelease_or_draft()
    {
        Assert.Null(UpdateChecker.Evaluate(Release("v2.0.0") with { IsPrerelease = true }, Current));
        Assert.Null(UpdateChecker.Evaluate(Release("v2.0.0") with { IsDraft = true }, Current));
        Assert.Null(UpdateChecker.Evaluate(null, Current));
    }

    [Fact]
    public void A_prerelease_build_is_offered_the_matching_stable_release()
    {
        Assert.NotNull(UpdateChecker.Evaluate(Release("v1.0.0"), ReleaseVersion.Parse("1.0.0-rc.1")));
    }

    [Fact]
    public async Task Calls_back_once_with_the_newer_release()
    {
        var updates = new List<AvailableUpdate>();

        await UpdateCheck.RunAsync(new InMemorySettingsSection("updates"), new FakeSource(Release("v1.2.0")), Current, updates.Add, log: _log.Add);

        var update = Assert.Single(updates);
        Assert.Equal("1.2.0", update.Latest.ToString());
        Assert.Equal("https://github.com/Jjychu/maplestory-utility-overlay/releases/tag/v1.2.0", update.PageUrl);
        Assert.Empty(_log);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_newer_beta_is_offered_unless_betas_are_turned_off(bool betas)
    {
        var settings = new InMemorySettingsSection("updates");
        if (!betas)
        {
            settings.Set(new UpdateSettings { IncludeBetas = false });
        }
        var source = new FakeSource(Release("v1.1.0-beta.2") with { IsPrerelease = true });
        var updates = new List<AvailableUpdate>();

        await UpdateCheck.RunAsync(settings, source, Current, updates.Add, log: _log.Add);

        Assert.Equal(betas, source.AskedForBetas);
        Assert.Equal(betas ? 1 : 0, updates.Count);
    }

    [Fact]
    public async Task Turned_off_means_no_network_call_and_no_prompt()
    {
        var settings = new InMemorySettingsSection("updates");
        settings.Set(new UpdateSettings { CheckOnLaunch = false });
        var source = new FakeSource(Release("v9.0.0"));
        var updates = new List<AvailableUpdate>();

        await UpdateCheck.RunAsync(settings, source, Current, updates.Add, log: _log.Add);

        Assert.Equal(0, source.Calls);
        Assert.Empty(updates);
    }

    [Fact]
    public void Check_is_on_by_default()
    {
        Assert.True(new InMemorySettingsSection().Get<UpdateSettings>().CheckOnLaunch);
    }

    [Fact]
    public async Task Offline_fails_quietly_with_a_log_line()
    {
        var updates = new List<AvailableUpdate>();
        var source = new FakeSource(_ => throw new HttpRequestException("No such host is known."));

        await UpdateCheck.RunAsync(new InMemorySettingsSection(), source, Current, updates.Add, log: _log.Add);

        Assert.Empty(updates);
        Assert.Contains(_log, l => l.Contains("No such host"));
    }

    [Fact]
    public async Task Gives_up_after_the_timeout()
    {
        var updates = new List<AvailableUpdate>();
        var source = new FakeSource(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Release("v2.0.0");
        });

        var run = UpdateCheck.RunAsync(new InMemorySettingsSection(), source, Current, updates.Add, TimeSpan.FromMilliseconds(50), _log.Add);

        Assert.Same(run, await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(10))));
        Assert.Empty(updates);
        Assert.Single(_log);
    }

    [Fact]
    public async Task A_throwing_callback_doesnt_escape()
    {
        await UpdateCheck.RunAsync(
            new InMemorySettingsSection(), new FakeSource(Release("v2.0.0")), Current,
            _ => throw new InvalidOperationException("ui gone"), log: _log.Add);

        Assert.Contains(_log, l => l.Contains("ui gone"));
    }

    [Fact]
    public void Prompt_names_both_versions_and_promises_no_download()
    {
        var text = UpdateCheck.PromptText(new AvailableUpdate(Current, ReleaseVersion.Parse("1.2.0"), "https://example"));

        Assert.Contains("1.2.0", text);
        Assert.Contains("1.0.0", text);
        Assert.Contains("won't download or install", text);
    }

    [Fact]
    public void Settings_page_toggle_reads_and_saves_the_updates_section()
    {
        var settings = new InMemorySettingsSection("updates");
        RunOnSta(() =>
        {
            var view = new UpdatesSettingsView(settings, Current);
            Assert.True(view.CheckOnLaunch.IsChecked);

            view.CheckOnLaunch.IsChecked = false;
            Assert.False(settings.Get<UpdateSettings>().CheckOnLaunch);

            view.CheckOnLaunch.IsChecked = true;
            Assert.True(settings.Get<UpdateSettings>().CheckOnLaunch);
        });
    }

    [Fact]
    public void Settings_window_shows_app_pages_after_module_pages()
    {
        var appPages = new AppSettingsPages();
        appPages.Register("Updates", () => new TextBlock { Text = "updates" });
        appPages.Register("Broken", () => throw new InvalidOperationException("boom"));
        RunOnSta(() =>
        {
            var window = new SettingsWindow([new SettingsPage("Module", "text page")], appPages);
            var list = (ListBox)window.FindName("PageList");

            Assert.Equal(new[] { "Module", "Updates", "Broken" }, list.Items.Cast<SettingsPage>().Select(p => p.Title));
            Assert.Contains("boom", Assert.IsType<string>(list.Items.Cast<SettingsPage>().Last().Content));
            Assert.Equal(0, list.SelectedIndex);
            window.Close();
        });
    }

    [Fact]
    public void Registering_a_page_twice_replaces_it()
    {
        var appPages = new AppSettingsPages();
        appPages.Register("Updates", () => "first");
        appPages.Register("Updates", () => "second");

        var page = Assert.Single(appPages.CreatePages());
        Assert.Equal("second", page.Content);
    }

    private static ReleaseInfo Release(string tag) =>
        new(tag, GitHubReleaseSource.SafePageUrl(null, tag), IsPrerelease: false, IsDraft: false);

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    private sealed class FakeSource(Func<CancellationToken, Task<ReleaseInfo?>> respond) : IReleaseSource
    {
        public FakeSource(ReleaseInfo? release)
            : this(_ => Task.FromResult(release))
        {
        }

        public int Calls { get; private set; }

        public bool? AskedForBetas { get; private set; }

        public Task<ReleaseInfo?> GetLatestAsync(bool includePrereleases, CancellationToken cancellationToken)
        {
            AskedForBetas = includePrereleases;
            Calls++;
            return respond(cancellationToken);
        }
    }
}
