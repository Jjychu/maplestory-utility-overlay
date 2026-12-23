using System.Text.RegularExpressions;

namespace MapleOverlay.Vision.CharacterName;

/// <summary>Works out which known character a (possibly slightly misread) name is.</summary>
public static class CharacterNameMatcher
{
    /// <summary>
    /// The key of the one known name that the reading matches, or null when none does or two do equally well.
    /// OCR confuses a few letters and drops others, so short names must match exactly and longer ones may be off
    /// by one or two letters (case, and I / l / 1, O / 0 and rn / m, don't count). Names that differ only by rn / m
    /// are told apart by which of the two the guesses spell more often.
    /// </summary>
    public static string? Match(NameReading reading, IEnumerable<(string Key, string Name)> known)
    {
        ArgumentNullException.ThrowIfNull(reading);
        var guesses = reading.Guesses.Select(Canonical).Where(g => g.Length > 0).ToList();
        var close = new List<(string Key, string Merged, int Distance, int Spelling)>();
        foreach (var (key, name) in known)
        {
            var spelled = Canonical(name);
            var target = Merge(spelled);
            if (spelled.Length < 2 || guesses.Count == 0)
            {
                continue;
            }
            var distance = guesses.Min(g => Distance(Merge(g), target));
            // The name may also be stuck to the level ("Lv.294Name").
            if (target.Length >= 4 && guesses.Any(g => FollowsLevel(Merge(g), target)))
            {
                distance = 0;
            }
            if (distance <= Allowed(target.Length))
            {
                close.Add((key, target, distance, guesses.Sum(g => Distance(g, spelled))));
            }
        }
        if (close.Count == 0)
        {
            return null;
        }
        var least = close.Min(c => c.Distance);
        var best = close.Where(c => c.Distance == least).ToList();
        if (best.Select(c => c.Merged).Distinct().Count() == 1)
        {
            var spelling = best.Min(c => c.Spelling);
            best = best.Where(c => c.Spelling == spelling).ToList();
        }
        var keys = best.Select(c => c.Key).Distinct().ToList();
        return keys.Count == 1 ? keys[0] : null;
    }

    // "rn" and "m" look the same to text recognition at the game's size.
    private static string Merge(string canonical) => canonical.Replace("rn", "m", StringComparison.Ordinal);

    // Only a level may stand before the name: a longer name that merely ends in a known one is someone else.
    private static bool FollowsLevel(string guess, string target) =>
        guess.EndsWith(target, StringComparison.Ordinal) && GluedLevel.IsMatch(guess[..^target.Length]);

    // "Lv" and up to three digits, as they come out of Canonical (and the letters digits are misread as).
    private static readonly Regex GluedLevel = new("^iv[0-9iozsj]{1,3}$", RegexOptions.Compiled);

    /// <summary>The name, in the form compared: lower case, letters and digits only, look-alikes merged.</summary>
    public static string Canonical(string name)
    {
        var text = new System.Text.StringBuilder();
        foreach (var c in name)
        {
            if (!char.IsLetterOrDigit(c))
            {
                continue;
            }
            text.Append(char.ToLowerInvariant(c) switch { 'l' or '1' => 'i', '0' => 'o', var x => x });
        }
        return text.ToString();
    }

    private static int Allowed(int length) => length switch { <= 3 => 0, <= 6 => 1, _ => 2 };

    private static int Distance(string a, string b)
    {
        var previous = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var current = new int[b.Length + 1];
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }
            previous = current;
        }
        return previous[b.Length];
    }
}
