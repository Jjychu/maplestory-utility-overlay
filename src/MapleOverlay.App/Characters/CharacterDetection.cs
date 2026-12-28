using System.Diagnostics;
using MapleOverlay.Core.Settings;
using MapleOverlay.Vision.CharacterName;

namespace MapleOverlay.App.Characters;

/// <summary>The player's answer in the chooser for a name the app doesn't know.</summary>
internal abstract record NameChoice
{
    /// <summary>It is this existing character. <paramref name="Name"/> is the name as the player corrected it.</summary>
    public sealed record Existing(string Id, string? Name = null) : NameChoice;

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
    // What the last detection found, so an automatic one only acts when the character in game is another.
    private string? _lastDetected;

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

    /// <summary>
    /// The automatic detection: reads both pictures of a changed name and switches only when both are the same known
    /// character and it isn't the one found last time, so a manual pick stays until the character in game changes.
    /// Never asks or keeps pictures. Returns false when the name couldn't be made out and is worth another look.
    /// </summary>
    /// <param name="switched">Called with the result when the active character changed.</param>
    public async Task<bool> DetectChangeAsync(NameChange change, Action<DetectResult> switched)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(switched);
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            return false;
        }
        try
        {
            var watch = Stopwatch.StartNew();
            var (first, second) = await Task.Run(() => (
                _reader.ReadRegion(change.ClientWidth, change.ClientHeight, change.First),
                _reader.ReadRegion(change.ClientWidth, change.ClientHeight, change.Second)));
            watch.Stop();
            Trace.TraceInformation(
                $"Automatic character detection {change.ClientWidth}x{change.ClientHeight}: read in {watch.ElapsedMilliseconds} ms, "
                + $"guesses [{string.Join(", ", first.Guesses)}] [{string.Join(", ", second.Guesses)}]");
            if (first.Consensus() is not { } read || second.Consensus() is not { } again)
            {
                return false;
            }
            var known = Known();
            var key = CharacterNameMatcher.Match(first, known);
            if (key != CharacterNameMatcher.Match(second, known))
            {
                return false;
            }
            if (key is null)
            {
                if (read != again)
                {
                    return false;
                }
                _lastDetected = null; // a character the app doesn't know: coming back from it counts as a change
                return true;
            }
            if (key == _lastDetected)
            {
                return true;
            }
            _lastDetected = key;
            if (key != CharacterDetectSettings.Ignored && Switch(key, read) is { Outcome: DetectOutcome.Switched } result)
            {
                switched(result);
            }
            return true;
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    // Every name that stands for a character: their own, and the chooser's answers.
    // Names kept for a deleted character are dropped first, so the chooser asks about them again.
    private List<(string, string)> Known()
    {
        var settings = _section.Get<CharacterDetectSettings>();
        if (settings.ForgetDeleted(_characters.Characters.Select(c => c.Id)))
        {
            _section.Set(settings);
        }
        return _characters.Characters.Select(c => (c.Id, c.Name))
            .Concat(settings.Answers.Select(a => (a.Value, Name: a.Key)))
            .ToList();
    }

    internal DetectResult Apply(NameReading reading)
    {
        if (reading.Consensus() is not { } read)
        {
            return new DetectResult(DetectOutcome.Unreadable);
        }
        if (CharacterNameMatcher.Match(reading, Known()) is { } key)
        {
            _lastDetected = key;
            return key == CharacterDetectSettings.Ignored
                ? new DetectResult(DetectOutcome.Ignored, ReadName: read)
                : Switch(key, read) ?? new DetectResult(DetectOutcome.Unreadable);
        }

        switch (_choose(read))
        {
            case NameChoice.Existing existing when Switch(existing.Id, read, remember: true) is { } done:
                // The corrected spelling is kept beside the misread one, so either reading finds the character.
                if (CharacterNameMatcher.Canonical(existing.Name ?? "").Length > 0)
                {
                    Remember(existing.Name!, existing.Id);
                }
                return done;
            case NameChoice.New created:
            {
                var character = _characters.Create(created.Name);
                Remember(read, character.Id);
                _lastDetected = character.Id;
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
        _lastDetected = id;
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
