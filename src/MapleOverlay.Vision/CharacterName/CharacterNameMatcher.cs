namespace MapleOverlay.Vision.CharacterName;

/// <summary>Works out which known character a (possibly slightly misread) name is.</summary>
public static class CharacterNameMatcher
{
    /// <summary>
    /// The key of the one known name that the reading matches, or null when none does or two do equally well.
    /// OCR confuses a few letters and drops others, so short names must match exactly and longer ones may be off
    /// by one or two letters (case, and I / l / 1 and O / 0, don't count).
    /// </summary>
    public static string? Match(NameReading reading, IEnumerable<(string Key, string Name)> known)
    {
        ArgumentNullException.ThrowIfNull(reading);
        string? best = null;
        var bestDistance = int.MaxValue;
        var tied = false;
        var guesses = reading.Guesses.Select(Canonical).Where(g => g.Length > 0).Distinct().ToList();
        var glued = Canonical(string.Concat(reading.Lines));
        foreach (var (key, name) in known)
        {
            var target = Canonical(name);
            if (target.Length < 2)
            {
                continue;
            }
            var allowed = Allowed(target.Length);
            var distance = guesses.Count == 0 ? int.MaxValue : guesses.Min(g => Distance(g, target));
            // The name may also sit unseparated inside a line.
            if (target.Length >= 4 && glued.Contains(target, StringComparison.Ordinal))
            {
                distance = Math.Min(distance, 0);
            }
            if (distance > allowed)
            {
                continue;
            }
            if (distance < bestDistance)
            {
                (best, bestDistance, tied) = (key, distance, false);
            }
            else if (distance == bestDistance && best != key)
            {
                tied = true;
            }
        }
        return tied ? null : best;
    }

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
