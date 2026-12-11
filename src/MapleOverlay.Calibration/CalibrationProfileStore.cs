namespace MapleOverlay.Calibration;

/// <summary>
/// Keeps one calibration profile per resolution + UI scale under a root folder:
/// <c>&lt;root&gt;/&lt;width&gt;x&lt;height&gt;_&lt;ui-scale&gt;/profile.json</c> plus its <c>templates/</c>.
/// The root is passed in so tests (and the dev profile tool) never touch the real AppData folder.
/// </summary>
public sealed class CalibrationProfileStore
{
    private const string TempPrefix = ".tmp-";
    private const string OldPrefix = ".old-";

    public CalibrationProfileStore(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(rootDirectory);
        RootDirectory = Path.GetFullPath(rootDirectory);
    }

    public string RootDirectory { get; }

    /// <summary>Where the app keeps profiles: <c>%AppData%/MapleOverlay/calibration</c>.</summary>
    public static string DefaultRootDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MapleOverlay", "calibration");

    /// <summary>The folder a profile with <paramref name="key"/> lives in.</summary>
    public string DirectoryFor(ProfileKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return Path.Combine(RootDirectory, key.FileName);
    }

    public bool Exists(ProfileKey key) => File.Exists(Path.Combine(DirectoryFor(key), CalibrationProfileFiles.ProfileFileName));

    /// <summary>Keys of all saved profiles, sorted by name.</summary>
    public IReadOnlyList<ProfileKey> ListKeys()
    {
        if (!Directory.Exists(RootDirectory))
        {
            return [];
        }
        return Directory.EnumerateDirectories(RootDirectory)
            .Select(Path.GetFileName)
            .Select(name => ProfileKey.TryParse(name, out var key) ? key : null)
            .OfType<ProfileKey>()
            .Where(Exists)
            .OrderBy(k => k.FileName, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Saved profiles for a client size, any UI scale (to suggest one or prompt to recalibrate).</summary>
    public IReadOnlyList<ProfileKey> KeysForClientSize(PixelSize clientSize) =>
        ListKeys().Where(k => k.ClientSize == clientSize).ToArray();

    /// <summary>Loads the profile for <paramref name="key"/>, or returns null if none is saved.</summary>
    /// <exception cref="CalibrationProfileException">A profile exists but is corrupt or invalid.</exception>
    public CalibrationProfile? Load(ProfileKey key)
    {
        if (!Exists(key))
        {
            return null;
        }
        var profile = CalibrationProfileFiles.Load(DirectoryFor(key));
        if (profile.Key != key)
        {
            throw new CalibrationProfileException(
                $"The profile in folder '{key.FileName}' says it is for '{profile.Key.FileName}'.");
        }
        return profile;
    }

    /// <summary>
    /// Saves <paramref name="profile"/> under its key, replacing any previous one. The new profile is
    /// written to a temporary folder first, so a failed save leaves the previous profile intact.
    /// </summary>
    public void Save(CalibrationProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Directory.CreateDirectory(RootDirectory);

        var target = DirectoryFor(profile.Key);
        var temp = Path.Combine(RootDirectory, TempPrefix + profile.Key.FileName + "-" + Guid.NewGuid().ToString("N"));
        try
        {
            CalibrationProfileFiles.Save(profile, temp);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }

        string? old = null;
        if (Directory.Exists(target))
        {
            old = Path.Combine(RootDirectory, OldPrefix + profile.Key.FileName + "-" + Guid.NewGuid().ToString("N"));
            Directory.Move(target, old);
        }
        try
        {
            Directory.Move(temp, target);
        }
        catch
        {
            if (old is not null)
            {
                Directory.Move(old, target);
            }
            TryDelete(temp);
            throw;
        }
        if (old is not null)
        {
            TryDelete(old);
        }
    }

    /// <summary>Deletes the profile for <paramref name="key"/>. Returns false if there was none.</summary>
    public bool Delete(ProfileKey key)
    {
        var directory = DirectoryFor(key);
        if (!Directory.Exists(directory))
        {
            return false;
        }
        Directory.Delete(directory, recursive: true);
        return true;
    }

    private static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Leftover temp folders are ignored by ListKeys and harmless.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
