using System.Diagnostics;
using MapleOverlay.Core.Settings;
using MapleOverlay.Vision.CharacterName;

namespace MapleOverlay.App.Characters;

/// <summary>The player's answer in the chooser for a name the app doesn't know.</summary>
internal abstract record NameChoice
{
    /// <summary>It is this existing character.</summary>
    public sealed record Existing(string Id) : NameChoice;

    /// <summary>Make a new character with this name.</summary>
    public sealed record New(string Name) : NameChoice;

    /// <summary>Never ask about this name again, and change nothing.</summary>
    public sealed record DontAsk : NameChoice;
}

/// <summary>How a detection ended.</summary>
internal enum DetectOutcome
{
    Switched,
    AlreadyActive,
    Created,

    /// <summary>The name is one the player chose not to be asked about.</summary>
    Ignored,

    /// <summary>The chooser was cancelled.</summary>
    Declined,

    /// <summary>No game picture to read.</summary>
    NoGame,

    /// <summary>The picture had no readable name (loading screen, character select, a cutscene).</summary>
    Unreadable,
}

internal sealed record DetectResult(DetectOutcome Outcome, string? CharacterName = null, string? ReadName = null)
{
    /// <summary>The line to show, or null when nothing needs saying.</summary>
    public string? Message => Outcome switch
    {
        DetectOutcome.Switched or DetectOutcome.Created => $"Switched to {CharacterName}",
        DetectOutcome.AlreadyActive => $"Already {CharacterName}",
        DetectOutcome.NoGame => "Character not detected: the game isn't in view",
        DetectOutcome.Unreadable => "Character not detected: couldn't read a name",
        _ => null,
    };
}

/// <summary>
/// Reads the character's name from the game when asked and switches to that character. Nothing here runs by itself and
/// nothing is sent to the game. A name the app has not seen goes to the chooser once; the answer is remembered.
/// </summary>
internal sealed class CharacterDetection
{
    private readonly CharacterStore _characters;
    private readonly ISettingsSection _section;
    private readonly Func<CancellationToken, Task<(int Width, int Height, byte[] Bgra)?>> _grab;
    private readonly CharacterNameReader _reader;
    private readonly Func<string, NameChoice?> _choose;
    private readonly Action<int, int, byte[]>? _onUnreadable;
    private int _running;

    /// <param name="grab">One game picture (BGRA), or null when the game can't be seen.</param>
    /// <param name="choose">Asks about a name the app doesn't know; null when cancelled. Runs on the caller's thread.</param>
    public CharacterDetection(
        CharacterStore characters, ISettingsSection section,
        Func<CancellationToken, Task<(int Width, int Height, byte[] Bgra)?>> grab,
        CharacterNameReader reader, Func<string, NameChoice?> choose, Action<int, int, byte[]>? onUnreadable = null)
    {
        _onUnreadable = onUnreadable;
        _characters = characters ?? throw new ArgumentNullException(nameof(characters));
        _section = section ?? throw new ArgumentNullException(nameof(section));
        _grab = grab ?? throw new ArgumentNullException(nameof(grab));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _choose = choose ?? throw new ArgumentNullException(nameof(choose));
    }

    /// <summary>Reads, matches and switches. Null when a detection is already running. Call from the UI thread.</summary>
    public async Task<DetectResult?> DetectAsync()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            return null;
        }
        try
        {
            (int Width, int Height, byte[] Bgra)? frame;
            try
            {
                frame = await _grab(CancellationToken.None);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Character detection couldn't get a game picture: {ex.Message}");
                frame = null;
            }
            if (frame is not { } picture)
            {
                return new DetectResult(DetectOutcome.NoGame);
            }
            // OCR on a worker thread: it can take a good part of a second the first time.
            var watch = Stopwatch.StartNew();
            var reading = await Task.Run(() => _reader.Read(picture.Width, picture.Height, picture.Bgra));
            watch.Stop();
            var result = Apply(reading);
            Trace.TraceInformation(
                $"Character detection {picture.Width}x{picture.Height}: {result.Outcome} in {watch.ElapsedMilliseconds} ms, "
                + $"read [{string.Join(" | ", reading.Lines)}] guesses [{string.Join(", ", reading.Guesses)}]");
            if (result.Outcome == DetectOutcome.Unreadable)
            {
                _onUnreadable?.Invoke(picture.Width, picture.Height, picture.Bgra);
            }
            return result;
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    internal DetectResult Apply(NameReading reading)
    {
        if (reading.Consensus() is not { } read)
        {
            return new DetectResult(DetectOutcome.Unreadable);
        }
        var settings = _section.Get<CharacterDetectSettings>();
        var known = _characters.Characters.Select(c => (c.Id, c.Name))
            .Concat(settings.Answers.Select(a => (a.Value, Name: a.Key)))
            .ToList();
        if (CharacterNameMatcher.Match(reading, known) is { } key)
        {
            return key == CharacterDetectSettings.Ignored
                ? new DetectResult(DetectOutcome.Ignored, ReadName: read)
                : Switch(key, read) ?? new DetectResult(DetectOutcome.Unreadable); // an answer for a character since deleted
        }

        switch (_choose(read))
        {
            case NameChoice.Existing existing when Switch(existing.Id, read, remember: true) is { } done:
                return done;
            case NameChoice.New created:
            {
                var character = _characters.Create(created.Name);
                Remember(read, character.Id);
                return new DetectResult(DetectOutcome.Created, character.Name, read);
            }
            case NameChoice.DontAsk:
                Remember(read, CharacterDetectSettings.Ignored);
                return new DetectResult(DetectOutcome.Ignored, ReadName: read);
            default:
                return new DetectResult(DetectOutcome.Declined, ReadName: read);
        }
    }

    private DetectResult? Switch(string id, string read, bool remember = false)
    {
        if (_characters.Characters.FirstOrDefault(c => c.Id == id) is not { } character)
        {
            return null;
        }
        if (remember)
        {
            Remember(read, id);
        }
        var already = _characters.Active.Id == id;
        _characters.Select(id);
        return new DetectResult(already ? DetectOutcome.AlreadyActive : DetectOutcome.Switched, character.Name, read);
    }

    private void Remember(string name, string answer)
    {
        var settings = _section.Get<CharacterDetectSettings>();
        settings.Remember(name, answer);
        _section.Set(settings);
    }
}
