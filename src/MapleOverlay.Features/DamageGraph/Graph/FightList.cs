using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// The saved fights by day, newest first, to pick one from. They are read one by one while the window has nothing else to
/// do, so a full folder doesn't hold it up.
/// </summary>
internal sealed class FightList : ScrollViewer
{
    private readonly StackPanel _rows = new();
    private readonly Action<string> _pick;
    private readonly string? _current;
    private readonly Func<string, string?>? _characterName;
    private DateTime? _day;

    /// <param name="read">Keeps the lines of fights read before; a saved fight never changes.</param>
    /// <param name="pick">Called with the name of the fight that was clicked.</param>
    /// <param name="characterName">The name of a character by its id. Null: no column for it.</param>
    public FightList(FightBrowser browser, Dictionary<string, FightLine?> read, Action<string> pick, Func<string, string?>? characterName = null)
    {
        (_pick, _current, _characterName) = (pick, browser.Name, characterName);
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        MaxHeight = 460;
        Focusable = false;
        Content = _rows;
        Next(browser, read, new Queue<string>(browser.Names));
    }

    /// <summary>What was put in the card, if the list is only a part of it.</summary>
    public FrameworkElement? Whole { get; set; }

    internal static string Day(DateTime day, DateTime today) => (today - day).Days switch
    {
        0 => "Today",
        1 => "Yesterday",
        _ => day.ToString(day.Year == today.Year ? "ddd d MMM" : "ddd d MMM yyyy", CultureInfo.InvariantCulture),
    };

    private void Next(FightBrowser browser, Dictionary<string, FightLine?> read, Queue<string> names)
    {
        // What was read before is there at once.
        while (names.TryPeek(out var known) && read.TryGetValue(known, out var line))
        {
            Add(names.Dequeue(), line);
        }
        if (names.Count == 0)
        {
            return;
        }
        Dispatcher.InvokeAsync(() =>
        {
            if ((Whole ?? this).Parent is not null) // closed: the rest isn't read
            {
                var name = names.Peek();
                read[name] = browser.Read(name) is { } fight
                    ? FightLine.Of(fight, fight.Character is { } id ? _characterName?.Invoke(id) : null)
                    : null;
                Next(browser, read, names);
            }
        }, DispatcherPriority.Background);
    }

    private void Add(string name, FightLine? line)
    {
        if (line is null)
        {
            return; // can't be read
        }
        if (line.Made.Date != _day)
        {
            _day = line.Made.Date;
            var day = new TextBlock { Text = Day(line.Made.Date, DateTime.Today), FontSize = 12, Margin = new Thickness(6, _rows.Children.Count == 0 ? 0 : 10, 0, 2) };
            day.SetResourceReference(ForegroundProperty, "Theme.Muted");
            _rows.Children.Add(day);
        }
        var cells = new Grid();
        List<(string Text, int Width)> texts = [(line.Made.ToString("HH:mm", CultureInfo.InvariantCulture), 52), (line.Kind, 84), (line.Length, 52), (line.Damage, 84)];
        if (_characterName is not null)
        {
            texts.Add((line.Character ?? "", 90));
        }
        texts.Add((string.Join(", ", new[] { line.Temporary ? "temporary" : null, line.VideoDate, line.BossHp }.Where(t => !string.IsNullOrEmpty(t))), 0));
        for (var i = 0; i < texts.Count; i++)
        {
            var (text, width) = texts[i];
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = width > 0 ? new GridLength(width) : new GridLength(1, GridUnitType.Star) });
            var cell = new TextBlock { Text = text, ToolTip = i == 1 ? line.Title : null, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 6, 0), FontWeight = name == _current ? FontWeights.SemiBold : FontWeights.Normal };
            Grid.SetColumn(cell, i);
            cells.Children.Add(cell);
        }
        var row = new Button { Content = cells, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 8, 0) };
        row.SetResourceReference(StyleProperty, "Plain");
        if (name == _current)
        {
            row.SetResourceReference(BackgroundProperty, "Theme.AccentSoft");
        }
        AutomationProperties.SetName(row, string.Join(", ", texts.Select(t => t.Text).Append(line.Boss ?? "").Where(t => t.Length > 0)));
        row.Click += (_, _) => _pick(name);
        _rows.Children.Add(row);
    }
}

/// <summary>A saved fight as one line of the list.</summary>
internal sealed record FightLine(DateTime Made, string Kind, string Length, string Damage, string BossHp, string? Title = null, string? Group = null, string? Notes = null, string? Character = null, string? Boss = null, DateTime? Video = null, bool Temporary = false, bool IsRun = false)
{
    /// <param name="character">The name of the character it was recorded on; null where that isn't known.</param>
    public static FightLine Of(SavedFight fight, string? character = null) => new(
        fight.Made.ToLocalTime().DateTime, fight.Title ?? (fight.Kind == FightKind.Boss ? "Boss Fight" : "Dummy"), GraphText.Time(fight.Seconds),
        fight.Damage.Count > 0 ? GraphText.Damage(fight.Damage[^1].Damage) : "not read",
        fight.BossHp.Count > 0 ? $"HP {GraphText.Percent(fight.BossHp[0].Percent)} to {GraphText.Percent(fight.BossHp[^1].Percent)}" : "", fight.Title, fight.Group, fight.Notes, character, fight.Boss,
        fight.MadeUtc is null ? null : fight.StartedUtc.ToLocalTime().DateTime, fight.Temporary, fight.Kind == FightKind.Run);

    /// <summary>The date of the video it was read from; null if it wasn't.</summary>
    public string? VideoDate => Video is { } day ? $"video of {day.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}" : null;
}
