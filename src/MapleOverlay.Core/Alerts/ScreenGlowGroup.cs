using System.ComponentModel;

namespace MapleOverlay.Core.Alerts;

/// <summary>Stands for several things edited together. What differs between them is mixed, and the controls say so.</summary>
public interface IMixedValues
{
    /// <summary>Whether <paramref name="property"/> differs between the things it stands for.</summary>
    bool IsMixed(string property);
}

/// <summary>
/// The layers of a screen glow as the settings show them: layer 1 and 2 are the patterned ones in the order they are kept,
/// and the plain glow (<see cref="ScreenGlowLimits.IsBasic"/>) has a place of its own.
/// </summary>
public static class ScreenGlowLayers
{
    /// <summary>The plain glow's place, after the two patterned layers (0 and 1).</summary>
    public const int Glow = 2;

    public const int Count = 3;

    /// <summary>The first layer and those switched on besides it.</summary>
    public static IReadOnlyList<IScreenGlowChoice> Active(IScreenGlowChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        return [choice, .. new[] { choice.Second, choice.Second?.Third }.OfType<ScreenGlowOptions>().Where(l => l.Enabled)];
    }

    /// <summary>The layer at <paramref name="place"/>, or null where there is none.</summary>
    public static IScreenGlowChoice? At(IScreenGlowChoice choice, int place) => Active(choice)
        .Where(l => ScreenGlowLimits.IsBasic(l.Pattern) == (place == Glow))
        .ElementAtOrDefault(place == Glow ? 0 : place);

    /// <summary>
    /// Switches the layer at <paramref name="place"/> on or off. A screen glow keeps at least one; taking the first away moves
    /// another into its place. A layer that is off keeps its settings until it is on again, whatever the others do meanwhile.
    /// </summary>
    public static void Use(IScreenGlowChoice choice, int place, bool on)
    {
        ArgumentNullException.ThrowIfNull(choice);
        if (choice.Second is not { } second)
        {
            return;
        }
        var layer = At(choice, place);
        if (on && layer is null && !(place == 1 && At(choice, 0) is null))
        {
            var basic = place == Glow;
            // One of its own kind; else one never set up, as another holds a layer that is only switched off.
            var unused = new ScreenGlowOptions();
            var free = new[] { second, second.EnsureThird() }.Where(l => !l.Enabled)
                .OrderByDescending(l => ScreenGlowLimits.IsBasic(l.Pattern) == basic && !IsUnused(l))
                .ThenByDescending(IsUnused).FirstOrDefault();
            bool IsUnused(ScreenGlowOptions l) => l.SameAs(unused) && l.LeadSeconds == unused.LeadSeconds;
            if (free is not null)
            {
                if (ScreenGlowLimits.IsBasic(free.Pattern) != basic)
                {
                    free.Pattern = basic ? ScreenGlowPattern.Edges : ScreenGlowPattern.Rain;
                }
                free.Enabled = true;
            }
        }
        else if (!on && layer is ScreenGlowOptions extra && !ReferenceEquals(extra, choice))
        {
            extra.Enabled = false;
        }
        else if (!on && ReferenceEquals(layer, choice) && Active(choice).ElementAtOrDefault(1) is ScreenGlowOptions next)
        {
            // They trade places, so that the one switched off is still there.
            var moved = new ScreenGlowOptions();
            ScreenGlowLimits.CopyLayer(next, moved);
            next.Enabled = false;
            ScreenGlowLimits.CopyLayer(choice, next);
            ScreenGlowLimits.CopyLayer(moved, choice);
        }
    }
}

/// <summary>
/// The same layer of several screen glows: it reads as the first one's, and a change is written to all of them, only that
/// one setting.
/// </summary>
public class SharedScreenGlow : IScreenGlowChoice, IMixedValues
{
    private static readonly Dictionary<string, Func<IScreenGlowChoice, object>> Readers = new(StringComparer.Ordinal)
    {
        [nameof(GlowColor)] = l => l.GlowColor,
        [nameof(Pattern)] = l => l.Pattern,
        [nameof(Motion)] = l => l.Motion,
        [nameof(Intensity)] = l => l.Intensity,
        [nameof(Milliseconds)] = l => l.Milliseconds,
        [nameof(FadeMilliseconds)] = l => l.FadeMilliseconds,
        [nameof(FadeInMilliseconds)] = l => l.FadeInMilliseconds,
        [nameof(PatternSpeed)] = l => l.PatternSpeed,
        [nameof(MotionSpeed)] = l => l.MotionSpeed,
        [nameof(Cycles)] = l => l.Cycles,
        [nameof(After)] = l => l.After,
        [nameof(RampMilliseconds)] = l => l.RampMilliseconds,
        [nameof(BarPercent)] = l => l.BarPercent,
        [nameof(Repeat)] = l => l.Repeat,
        [nameof(Corners)] = l => l.Corners,
        [nameof(SizePercent)] = l => l.SizePercent,
        [nameof(Sides)] = l => l.Sides,
        [nameof(Area)] = l => l.Area,
        [nameof(Choppy)] = l => l.Choppy,
        [nameof(LeadSeconds)] = l => l.LeadSeconds,
    };

    private readonly Func<IReadOnlyList<IScreenGlowChoice>> _layers;
    private readonly Action<Action> _edit;

    /// <param name="layers">The layers it stands for as they are now; those that don't have it are left out.</param>
    /// <param name="edit">Runs a change to them, so that it is told of once.</param>
    private protected SharedScreenGlow(Func<IReadOnlyList<IScreenGlowChoice>> layers, Action<Action> edit) => (_layers, _edit) = (layers, edit);

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The layers it stands for, one for each screen glow that has it.</summary>
    public IReadOnlyList<IScreenGlowChoice> Layers => _layers();

    private IScreenGlowChoice? _lastFirst;

    public string GlowColor { get => First.GlowColor; set => Edit(l => l.GlowColor = value); }

    public ScreenGlowPattern Pattern { get => First.Pattern; set => Edit(l => l.Pattern = value); }

    public ScreenGlowMotion Motion { get => First.Motion; set => Edit(l => l.Motion = value); }

    public double Intensity { get => First.Intensity; set => Edit(l => l.Intensity = value); }

    public int Milliseconds { get => First.Milliseconds; set => Edit(l => l.Milliseconds = value); }

    public int FadeMilliseconds { get => First.FadeMilliseconds; set => Edit(l => l.FadeMilliseconds = value); }

    public int FadeInMilliseconds { get => First.FadeInMilliseconds; set => Edit(l => l.FadeInMilliseconds = value); }

    public int PatternSpeed { get => First.PatternSpeed; set => Edit(l => l.PatternSpeed = value); }

    public int MotionSpeed { get => First.MotionSpeed; set => Edit(l => l.MotionSpeed = value); }

    public int Cycles { get => First.Cycles; set => Edit(l => l.Cycles = value); }

    public ScreenGlowAfter After { get => First.After; set => Edit(l => l.After = value); }

    public int RampMilliseconds { get => First.RampMilliseconds; set => Edit(l => l.RampMilliseconds = value); }

    public int BarPercent { get => First.BarPercent; set => Edit(l => l.BarPercent = value); }

    public bool Repeat { get => First.Repeat; set => Edit(l => l.Repeat = value); }

    public int Corners { get => First.Corners; set => Edit(l => l.Corners = value); }

    public int SizePercent { get => First.SizePercent; set => Edit(l => l.SizePercent = value); }

    public int Sides { get => First.Sides; set => Edit(l => l.Sides = value); }

    public ScreenGlowArea Area { get => First.Area; set => Edit(l => l.Area = value); }

    public bool Choppy { get => First.Choppy; set => Edit(l => l.Choppy = value); }

    public double LeadSeconds { get => First.LeadSeconds; set => Edit(l => l.LeadSeconds = value); }

    public bool HasLead => First.HasLead;

    // Once the layer is off everywhere, controls that haven't gone yet still read what was there.
    private IScreenGlowChoice First => _lastFirst = Layers.FirstOrDefault() ?? _lastFirst ?? new ScreenGlowOptions();

    public bool IsMixed(string property) => Readers.TryGetValue(property, out var read) && Layers.Select(read).Distinct().Skip(1).Any();

    /// <summary>Changes each of the layers it stands for.</summary>
    public void Edit(Action<IScreenGlowChoice> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var layers = Layers; // before the first change, which may move the layers
        _edit(() =>
        {
            foreach (var layer in layers)
            {
                change(layer);
            }
        });
    }

    private protected void RaiseChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Several screen glows edited together, layer by layer. Dispose it when they no longer are.</summary>
public sealed class ScreenGlowGroup : SharedScreenGlow, IDisposable
{
    private readonly IReadOnlyList<IScreenGlowChoice> _members;
    private readonly Place[] _places;
    private readonly Editing _editing;

    public ScreenGlowGroup(IReadOnlyList<IScreenGlowChoice> members)
        : this(members, new Editing())
    {
    }

    private ScreenGlowGroup(IReadOnlyList<IScreenGlowChoice> members, Editing editing)
        : base(() => members, editing.Run)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentOutOfRangeException.ThrowIfZero(members.Count);
        _members = members;
        _editing = editing;
        _places = [.. Enumerable.Range(0, ScreenGlowLayers.Count).Select(place => new Place(
            () => [.. _members.Select(m => ScreenGlowLayers.At(m, place)).OfType<IScreenGlowChoice>()], editing.Run))];
        editing.Done = Tell;
        Subscribe(true);
    }

    /// <summary>The layer at <paramref name="place"/> of those that have one; null where none has.</summary>
    public SharedScreenGlow? At(int place) => _places[place] is { Layers.Count: > 0 } shared ? shared : null;

    /// <summary>Whether they have a layer at <paramref name="place"/>; null when only some do.</summary>
    public bool? Uses(int place)
    {
        var count = _places[place].Layers.Count;
        return count == 0 ? false : count == _members.Count ? true : null;
    }

    /// <summary>A change to them is part way through.</summary>
    public bool Writing => _editing.Busy;

    public void Dispose() => Subscribe(false);

    private void Subscribe(bool on)
    {
        foreach (var member in _members.SelectMany(m => new INotifyPropertyChanged?[] { m, m.Second }).OfType<INotifyPropertyChanged>())
        {
            member.PropertyChanged -= OnMemberChanged;
            if (on)
            {
                member.PropertyChanged += OnMemberChanged;
            }
        }
    }

    private void OnMemberChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_editing.Busy)
        {
            Tell();
        }
    }

    // Any change can move the layers, so every place is read again: the colour is what its controls listen for.
    private void Tell()
    {
        foreach (var place in _places)
        {
            place.Tell();
        }
        RaiseChanged(nameof(GlowColor));
    }

    private sealed class Place(Func<IReadOnlyList<IScreenGlowChoice>> layers, Action<Action> edit) : SharedScreenGlow(layers, edit)
    {
        public void Tell()
        {
            if (Layers.Count > 0)
            {
                RaiseChanged(nameof(GlowColor));
            }
        }
    }

    /// <summary>A change to all of them is told of once, at its end.</summary>
    private sealed class Editing
    {
        public bool Busy { get; private set; }

        public Action? Done { get; set; }

        public void Run(Action change)
        {
            var outer = Busy;
            Busy = true;
            try
            {
                ChangesTogether.Make(change);
            }
            finally
            {
                Busy = outer;
            }
            if (!outer)
            {
                Done?.Invoke();
            }
        }
    }
}
