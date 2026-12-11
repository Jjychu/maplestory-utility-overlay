using System.Globalization;

namespace MapleOverlay.App.Updates;

/// <summary>
/// A release version such as <c>v1.2.3</c> or <c>1.2.3-beta.1</c>, compared the semantic-versioning way:
/// numbers first (missing parts count as 0), then a release beats any prerelease of the same numbers.
/// A leading <c>v</c> and any build metadata after <c>+</c> (e.g. a commit hash) are ignored.
/// </summary>
internal sealed class ReleaseVersion : IComparable<ReleaseVersion>, IEquatable<ReleaseVersion>
{
    private readonly int[] _numbers;
    private readonly string[] _prerelease;

    private ReleaseVersion(int[] numbers, string[] prerelease)
    {
        _numbers = numbers;
        _prerelease = prerelease;
    }

    /// <summary>True for versions like <c>1.2.0-beta.1</c>.</summary>
    public bool IsPrerelease => _prerelease.Length > 0;

    /// <summary>Parses a tag or version string; returns false for anything that isn't a version.</summary>
    public static bool TryParse(string? text, out ReleaseVersion version)
    {
        version = null!;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var s = text.Trim();
        if (s.StartsWith('v') || s.StartsWith('V'))
        {
            s = s[1..];
        }
        var plus = s.IndexOf('+');
        if (plus >= 0)
        {
            s = s[..plus];
        }

        string[] prerelease = [];
        var dash = s.IndexOf('-');
        if (dash >= 0)
        {
            prerelease = s[(dash + 1)..].Split('.');
            s = s[..dash];
            if (prerelease.Any(p => p.Length == 0 || !p.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')))
            {
                return false;
            }
        }

        var parts = s.Split('.');
        if (parts.Length is < 1 or > 4)
        {
            return false;
        }
        var numbers = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0 || !parts[i].All(char.IsAsciiDigit)
                || !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return false;
            }
        }

        version = new ReleaseVersion(numbers, prerelease);
        return true;
    }

    /// <summary>Parses or throws <see cref="FormatException"/>.</summary>
    public static ReleaseVersion Parse(string text) =>
        TryParse(text, out var version) ? version : throw new FormatException($"'{text}' is not a version.");

    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var length = Math.Max(_numbers.Length, other._numbers.Length);
        for (var i = 0; i < length; i++)
        {
            var c = Number(_numbers, i).CompareTo(Number(other._numbers, i));
            if (c != 0)
            {
                return c;
            }
        }

        // Same numbers: a release is newer than any of its prereleases.
        if (IsPrerelease != other.IsPrerelease)
        {
            return IsPrerelease ? -1 : 1;
        }

        for (var i = 0; i < Math.Min(_prerelease.Length, other._prerelease.Length); i++)
        {
            var c = CompareIdentifier(_prerelease[i], other._prerelease[i]);
            if (c != 0)
            {
                return c;
            }
        }
        return _prerelease.Length.CompareTo(other._prerelease.Length);
    }

    public bool Equals(ReleaseVersion? other) => CompareTo(other) == 0;

    public override bool Equals(object? obj) => obj is ReleaseVersion other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        var length = _numbers.Length;
        while (length > 1 && _numbers[length - 1] == 0)
        {
            length--;
        }
        for (var i = 0; i < length; i++)
        {
            hash.Add(_numbers[i]);
        }
        foreach (var p in _prerelease)
        {
            hash.Add(p, StringComparer.Ordinal);
        }
        return hash.ToHashCode();
    }

    public override string ToString() =>
        string.Join('.', _numbers) + (IsPrerelease ? "-" + string.Join('.', _prerelease) : "");

    public static bool operator >(ReleaseVersion left, ReleaseVersion right) => left.CompareTo(right) > 0;

    public static bool operator <(ReleaseVersion left, ReleaseVersion right) => left.CompareTo(right) < 0;

    private static int Number(int[] numbers, int i) => i < numbers.Length ? numbers[i] : 0;

    // Semver: numeric identifiers compare as numbers and sort before alphanumeric ones.
    private static int CompareIdentifier(string a, string b)
    {
        var aNumeric = long.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out var an);
        var bNumeric = long.TryParse(b, NumberStyles.None, CultureInfo.InvariantCulture, out var bn);
        if (aNumeric && bNumeric)
        {
            return an.CompareTo(bn);
        }
        if (aNumeric != bNumeric)
        {
            return aNumeric ? -1 : 1;
        }
        return string.CompareOrdinal(a, b);
    }
}
