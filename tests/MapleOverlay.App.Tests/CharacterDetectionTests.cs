using System.IO;
using MapleOverlay.App.Characters;
using MapleOverlay.Core.Settings;
using MapleOverlay.TestSupport;
using MapleOverlay.Vision.CharacterName;

namespace MapleOverlay.App.Tests;

/// <summary>Reading a name, matching it to a character and switching. Names here are made up.</summary>
public sealed class CharacterDetectionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mapleoverlay-detect-" + Guid.NewGuid().ToString("N"));
    private readonly SettingsStore _store;
    private readonly CharacterStore _characters;
    private readonly ISettingsSection _section;
    private readonly List<string> _asked = [];
    private NameChoice? _answer;
    private (int, int, byte[])? _frame = (1280, 720, new byte[1280 * 720 * 4]);

    public CharacterDetectionTests()
    {
        _store = new SettingsStore(Path.Combine(_root, "settings.json"), new FakeClock());
        _characters = new CharacterStore(_store, ["skills"]);
        _characters.Rename(_characters.Active.Id, "Moonbeam");
        _characters.Create("Starfall");
        _characters.Select(_characters.Characters[0].Id);
        _section = _store.Global(CharacterDetectSettings.SectionKey);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class FakeRecognizer(params string[] lines) : ITextRecognizer
    {
        public IReadOnlyList<string> Recognize(int width, int height, byte[] bgra) => lines;
    }

    private CharacterDetection Detection(params string[] lines) => new(
        _characters, _section, _ => Task.FromResult(_frame), new CharacterNameReader(new FakeRecognizer(lines)),
        name =>
        {
            _asked.Add(name);
            return _answer;
        });

    private string Active => _characters.Active.Name;

    [Fact]
    public async Task A_known_name_switches_to_that_character()
    {
        var result = await Detection("Lv.294 Starfall").DetectAsync();

        Assert.Equal("Starfall", Active);
        Assert.Equal(DetectOutcome.Switched, result!.Outcome);
        Assert.Equal("Switched to Starfall", result.Message);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task A_name_read_a_little_wrong_still_matches_and_case_does_not_matter()
    {
        await Detection("LV.ZS4 Starfal1").DetectAsync();

        Assert.Equal("Starfall", Active);
    }

    [Fact]
    public async Task The_active_character_is_reported_as_already_active()
    {
        var result = await Detection("Lv.30 Moonbeam").DetectAsync();

        Assert.Equal(DetectOutcome.AlreadyActive, result!.Outcome);
        Assert.Equal("Already Moonbeam", result.Message);
    }

    [Fact]
    public async Task An_unknown_name_asks_once_and_the_answer_is_remembered()
    {
        _answer = new NameChoice.Existing(_characters.Characters[1].Id);

        await Detection("Lv.12 Zephyrine").DetectAsync();
        _characters.Select(_characters.Characters[0].Id);
        var again = await Detection("Lv.12 Zephyrine").DetectAsync();

        Assert.Single(_asked);
        Assert.Equal("Zephyrine", _asked[0]);
        Assert.Equal("Starfall", Active);
        Assert.Equal(DetectOutcome.Switched, again!.Outcome);
    }

    [Fact]
    public async Task Choosing_new_creates_a_character_with_the_name()
    {
        _answer = new NameChoice.New("Zephyrine");

        var result = await Detection("Lv.12 Zephyrine").DetectAsync();

        Assert.Equal(DetectOutcome.Created, result!.Outcome);
        Assert.Equal("Zephyrine", Active);
        Assert.Equal(3, _characters.Characters.Count);
        await Detection("Lv.12 Zephyrine").DetectAsync();
        Assert.Single(_asked);
    }

    [Fact]
    public async Task Dont_ask_again_changes_nothing_now_or_later()
    {
        _answer = new NameChoice.DontAsk();

        var first = await Detection("Lv.12 Zephyrine").DetectAsync();
        var second = await Detection("Lv.12 Zephyrine").DetectAsync();

        Assert.Equal("Moonbeam", Active);
        Assert.Equal(DetectOutcome.Ignored, first!.Outcome);
        Assert.Equal(DetectOutcome.Ignored, second!.Outcome);
        Assert.Null(second.Message);
        Assert.Single(_asked);
    }

    [Fact]
    public async Task Cancelling_the_chooser_changes_nothing_and_asks_again_next_time()
    {
        _answer = null;

        var result = await Detection("Lv.12 Zephyrine").DetectAsync();
        await Detection("Lv.12 Zephyrine").DetectAsync();

        Assert.Equal(DetectOutcome.Declined, result!.Outcome);
        Assert.Equal("Moonbeam", Active);
        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public async Task Nothing_readable_changes_nothing_and_says_so()
    {
        var result = await Detection("..", "Lv.12", "I").DetectAsync();

        Assert.Equal(DetectOutcome.Unreadable, result!.Outcome);
        Assert.Contains("couldn't read", result.Message);
        Assert.Equal("Moonbeam", Active);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task No_game_picture_says_so()
    {
        _frame = null;

        var result = await Detection("Lv.294 Starfall").DetectAsync();

        Assert.Equal(DetectOutcome.NoGame, result!.Outcome);
        Assert.Equal("Moonbeam", Active);
    }

    [Fact]
    public async Task A_second_press_while_one_is_running_is_ignored()
    {
        var release = new TaskCompletionSource<(int, int, byte[])?>();
        var detection = new CharacterDetection(
            _characters, _section, _ => release.Task, new CharacterNameReader(new FakeRecognizer("Lv.1 Starfall")), _ => null);

        var first = detection.DetectAsync();
        var second = await detection.DetectAsync();
        release.SetResult(_frame);
        await first;

        Assert.Null(second);
        Assert.Equal("Starfall", Active);
    }

    [Fact]
    public void The_keybind_is_off_by_default_and_feedback_is_a_banner()
    {
        var settings = _section.Get<CharacterDetectSettings>();

        Assert.Equal(0, settings.VirtualKey);
        Assert.Equal(DetectFeedback.Banner, settings.Feedback);
    }
}

public sealed class CharacterDetectNamesTests
{
    [Fact]
    public void A_name_added_by_hand_replaces_the_remembered_one_for_the_same_name()
    {
        var settings = new CharacterDetectSettings();

        settings.Remember("Zephyrine", "character-1");
        settings.Remember("zephyrine ", "character-2");

        Assert.Equal(new KeyValuePair<string, string>("zephyrine", "character-2"), Assert.Single(settings.Answers));
    }

    [Fact]
    public void A_name_set_by_hand_is_matched_before_the_chooser_opens()
    {
        var root = Path.Combine(Path.GetTempPath(), "mapleoverlay-names-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(Path.Combine(root, "settings.json"), new FakeClock());
            var characters = new CharacterStore(store, ["skills"]);
            var main = characters.Active.Id;
            characters.Create("Other");
            var section = store.Global(CharacterDetectSettings.SectionKey);
            var settings = new CharacterDetectSettings();
            settings.Remember("Zephyrine", main);
            section.Set(settings);
            var asked = 0;
            var detection = new CharacterDetection(
                characters, section, _ => Task.FromResult<(int, int, byte[])?>(null),
                new CharacterNameReader(new NoText()), _ => { asked++; return null; });

            var result = detection.Apply(new NameReading(["Lv.9 Zephyrine"], ["Zephyrine"]));

            Assert.Equal(DetectOutcome.Switched, result.Outcome);
            Assert.Equal(main, characters.Active.Id);
            Assert.Equal(0, asked);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private sealed class NoText : ITextRecognizer
    {
        public IReadOnlyList<string> Recognize(int width, int height, byte[] bgra) => [];
    }
}
