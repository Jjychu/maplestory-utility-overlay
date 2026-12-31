using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using MapleOverlay.Core;

namespace MapleOverlay.App.Pipeline;

/// <summary>
/// Remembers what the detectors were last built from and says when it has changed. Everything of a
/// <see cref="QuickslotWatch"/> that building them uses counts (see <see cref="DetectorFactory"/>), pictures by their
/// pixels. Nothing else may: a rename or another colour must not rebuild, because that stops running glows.
/// Asked on every settings change, so a picture is hashed once per pixel array; the arrays are replaced, never written
/// into, when a picture changes. UI thread only.
/// </summary>
internal sealed class DetectorInputs
{
    private readonly Func<string> _bar;
    private readonly Func<IReadOnlyList<QuickslotWatch>> _watches;
    private readonly Func<IEnumerable<string>> _countdownIds;
    private readonly Func<IReadOnlyList<ChargeWatch>> _charges;
    private readonly Func<bool> _fightReadings;
    private readonly Func<string?> _character;
    private readonly ConditionalWeakTable<byte[], string> _hashes = [];
    private string _last;

    /// <param name="bar">The quickslot bar as it now is: its setup, the UI size and where its cells are.</param>
    /// <param name="watches">The cells the modules want watched.</param>
    /// <param name="countdownIds">The calibrated icons whose countdown is read, in any order.</param>
    /// <param name="fightReadings">Whether the Battle Analysis panel and the boss's HP % are read.</param>
    /// <param name="character">The id of the character whose burst icons are looked for.</param>
    public DetectorInputs(
        Func<string> bar, Func<IReadOnlyList<QuickslotWatch>> watches, Func<IEnumerable<string>> countdownIds,
        Func<IReadOnlyList<ChargeWatch>>? charges = null, Func<bool>? fightReadings = null, Func<string?>? character = null)
    {
        _character = character ?? (() => null);
        _fightReadings = fightReadings ?? (() => false);
        _charges = charges ?? (() => []);
        _bar = bar ?? throw new ArgumentNullException(nameof(bar));
        _watches = watches ?? throw new ArgumentNullException(nameof(watches));
        _countdownIds = countdownIds ?? throw new ArgumentNullException(nameof(countdownIds));
        _last = Signature();
    }

    /// <summary>True when something differs from the last time this was asked, or from when it was made.</summary>
    public bool Changed()
    {
        var next = Signature();
        if (next == _last)
        {
            return false;
        }
        _last = next;
        return true;
    }

    private string Signature()
    {
        var text = new StringBuilder(_bar());
        foreach (var watch in _watches())
        {
            text.Append(';').Append(watch.SkillId).Append(':').Append(watch.Slot)
                .Append(':').Append(watch.NoFlash).Append(':').Append(watch.ReadsCooldown).Append(':').Append(watch.RecordOnly).Append(':');
            Append(text, watch.Icon);
            foreach (var look in watch.Looks ?? [])
            {
                text.Append(',').Append(look.SkillId).Append('/');
                Append(text, look.Icon);
            }
        }
        text.Append('|').AppendJoin(';', _countdownIds().Order(StringComparer.Ordinal));
        text.Append('|').Append(_fightReadings());
        text.Append('|').Append(_character());
        return text.Append('|').AppendJoin(';', _charges().Select(c => $"{c.Id}:{c.Slot}").Order(StringComparer.Ordinal)).ToString();
    }

    private void Append(StringBuilder text, TemplateImageData? icon)
    {
        if (icon is not null)
        {
            text.Append(icon.Width).Append('x').Append(icon.Height).Append('#').Append(Hash(icon.Bgra));
        }
    }

    // Each call of a module's QuickslotWatches makes new image objects over the same array, so the array is the key.
    private string Hash(ReadOnlyMemory<byte> pixels) =>
        MemoryMarshal.TryGetArray(pixels, out var segment) && segment.Array is { } array && segment.Count == array.Length
            ? _hashes.GetValue(array, static all => Convert.ToHexString(SHA256.HashData(all)))
            : Convert.ToHexString(SHA256.HashData(pixels.Span));
}
