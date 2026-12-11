using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MapleOverlay.Calibration;

/// <summary>
/// Reads and writes a calibration profile as a folder: <c>profile.json</c> (hand-readable, see
/// <c>dev/calibration-profiles/README.md</c> for the format) plus one PNG per template under <c>templates/</c>.
/// </summary>
public static class CalibrationProfileFiles
{
    public const string ProfileFileName = "profile.json";
    public const string TemplatesFolderName = "templates";

    /// <summary>The <c>schemaVersion</c> written to new files. Files with a newer version are refused.</summary>
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Loads a profile folder written by <see cref="Save"/> (or by the dev profile tool).</summary>
    /// <exception cref="CalibrationProfileException">The folder is missing, unreadable or invalid.</exception>
    public static CalibrationProfile Load(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        var document = ReadDocument(Path.Combine(directory, ProfileFileName));
        return ToProfile(document, template =>
        {
            if (string.IsNullOrWhiteSpace(template.ImageFile))
            {
                throw new CalibrationProfileException($"Template '{template.Id}' has no imageFile.");
            }
            var imagePath = ResolveInside(directory, template.ImageFile);
            try
            {
                return TemplateImage.LoadPng(imagePath);
            }
            catch (Exception ex)
            {
                // The PNG decoder throws plain Exceptions for corrupt files.
                throw new CalibrationProfileException($"Can't read template image '{template.ImageFile}': {ex.Message}", ex);
            }
        });
    }

    /// <summary>
    /// Loads a hand-written profile definition (the same JSON format; <c>imageFile</c> is ignored) and
    /// crops every template from <paramref name="screenshot"/> at its <c>sourceRect</c>. This is how the
    /// dev profile is built before the calibration wizard exists.
    /// </summary>
    /// <param name="screenshot">A capture of the client area; must match the definition's client size.</param>
    /// <exception cref="CalibrationProfileException">The definition is invalid or doesn't match the screenshot.</exception>
    public static CalibrationProfile LoadDefinition(string definitionPath, TemplateImage screenshot)
    {
        ArgumentException.ThrowIfNullOrEmpty(definitionPath);
        ArgumentNullException.ThrowIfNull(screenshot);
        var document = ReadDocument(definitionPath);
        var clientSize = ReadSize(document.ClientSize, "clientSize");
        if (clientSize != screenshot.Size)
        {
            throw new CalibrationProfileException(
                $"The definition is for a {clientSize} client area but the screenshot is {screenshot.Size}.");
        }
        return ToProfile(document, template =>
        {
            var rect = ReadRect(template.SourceRect, $"templates['{template.Id}'].sourceRect");
            if (!rect.FitsInside(screenshot.Size))
            {
                throw new CalibrationProfileException(
                    $"Template '{template.Id}' source {rect} must lie inside the {screenshot.Size} screenshot.");
            }
            return screenshot.Crop(rect);
        });
    }

    /// <summary>
    /// Writes <paramref name="profile"/> into <paramref name="directory"/> (created if needed), replacing
    /// <c>profile.json</c> and the <c>templates/</c> folder. Not atomic on its own; see
    /// <see cref="CalibrationProfileStore"/> for safe replacement.
    /// </summary>
    public static void Save(CalibrationProfile profile, string directory)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrEmpty(directory);

        Directory.CreateDirectory(directory);
        var templatesDir = Path.Combine(directory, TemplatesFolderName);
        if (Directory.Exists(templatesDir))
        {
            Directory.Delete(templatesDir, recursive: true);
        }
        Directory.CreateDirectory(templatesDir);

        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var templates = new List<TemplateDocument?>();
        foreach (var template in profile.Templates)
        {
            var fileName = UniqueFileName(template.Id, usedNames);
            template.Image.SavePng(Path.Combine(templatesDir, fileName));
            templates.Add(new TemplateDocument
            {
                Id = template.Id,
                Name = template.Name,
                SearchRegionIds = [.. template.SearchRegionIds],
                SourceRect = RectDocument.From(template.SourceRect),
                ImageFile = $"{TemplatesFolderName}/{fileName}",
            });
        }

        var document = new ProfileDocument
        {
            SchemaVersion = CurrentSchemaVersion,
            ClientSize = SizeDocument.From(profile.Key.ClientSize),
            UiScale = profile.Key.UiScale,
            IconSize = SizeDocument.From(profile.IconSize),
            Regions = profile.Regions
                .OrderBy(r => r.Key, StringComparer.Ordinal)
                .ToDictionary(r => r.Key, r => (RectDocument?)RectDocument.From(r.Value)),
            Templates = templates,
        };
        File.WriteAllText(Path.Combine(directory, ProfileFileName), JsonSerializer.Serialize(document, JsonOptions), Encoding.UTF8);
    }

    private static ProfileDocument ReadDocument(string path)
    {
        ProfileDocument? document;
        try
        {
            using var stream = File.OpenRead(path);
            document = JsonSerializer.Deserialize<ProfileDocument>(stream, JsonOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new CalibrationProfileException($"Can't read '{path}': {ex.Message}", ex);
        }
        catch (JsonException ex)
        {
            throw new CalibrationProfileException($"'{path}' is not valid profile JSON: {ex.Message}", ex);
        }

        if (document is null)
        {
            throw new CalibrationProfileException($"'{path}' is empty.");
        }
        if (document.SchemaVersion is not { } version || version < 1)
        {
            throw new CalibrationProfileException($"'{path}' has no valid schemaVersion.");
        }
        if (version > CurrentSchemaVersion)
        {
            throw new CalibrationProfileException(
                $"'{path}' uses schema version {version}; this version of the app reads up to {CurrentSchemaVersion}.");
        }
        return document;
    }

    private static CalibrationProfile ToProfile(ProfileDocument document, Func<TemplateDocument, TemplateImage> imageFor)
    {
        try
        {
            var key = new ProfileKey(ReadSize(document.ClientSize, "clientSize"), document.UiScale ?? "");
            var iconSize = ReadSize(document.IconSize, "iconSize");
            var regions = (document.Regions ?? []).ToDictionary(
                r => r.Key, r => ReadRect(r.Value, $"regions['{r.Key}']"), StringComparer.Ordinal);

            var templates = new List<IconTemplate>();
            foreach (var template in document.Templates ?? [])
            {
                if (template is null || string.IsNullOrWhiteSpace(template.Id))
                {
                    throw new CalibrationProfileException("Every template needs an id.");
                }
                templates.Add(new IconTemplate(
                    template.Id,
                    template.Name ?? template.Id,
                    template.SearchRegionIds ?? [],
                    ReadRect(template.SourceRect, $"templates['{template.Id}'].sourceRect"),
                    imageFor(template)));
            }

            return new CalibrationProfile(key, iconSize, regions, templates);
        }
        catch (ArgumentException ex)
        {
            throw new CalibrationProfileException(ex.Message, ex);
        }
    }

    private static PixelSize ReadSize(SizeDocument? size, string name) =>
        size is { Width: { } w, Height: { } h }
            ? new PixelSize(w, h)
            : throw new CalibrationProfileException($"'{name}' needs width and height.");

    private static PixelRect ReadRect(RectDocument? rect, string name) =>
        rect is { X: { } x, Y: { } y, Width: { } w, Height: { } h }
            ? new PixelRect(x, y, w, h)
            : throw new CalibrationProfileException($"'{name}' needs x, y, width and height.");

    private static string ResolveInside(string directory, string relativePath)
    {
        var root = Path.GetFullPath(directory);
        var full = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new CalibrationProfileException($"Template image '{relativePath}' must be inside the profile folder.");
        }
        return full;
    }

    private static string UniqueFileName(string id, HashSet<string> usedNames)
    {
        var safe = new string(id.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray());
        var name = safe + ".png";
        for (var n = 2; !usedNames.Add(name); n++)
        {
            name = $"{safe}-{n}.png";
        }
        return name;
    }

    private sealed class ProfileDocument
    {
        public int? SchemaVersion { get; set; }
        public SizeDocument? ClientSize { get; set; }
        public string? UiScale { get; set; }
        public SizeDocument? IconSize { get; set; }
        public Dictionary<string, RectDocument?>? Regions { get; set; }
        public List<TemplateDocument?>? Templates { get; set; }
    }

    private sealed class TemplateDocument
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public List<string>? SearchRegionIds { get; set; }
        public RectDocument? SourceRect { get; set; }
        public string? ImageFile { get; set; }
    }

    private sealed class SizeDocument
    {
        public int? Width { get; set; }
        public int? Height { get; set; }

        public static SizeDocument From(PixelSize size) => new() { Width = size.Width, Height = size.Height };
    }

    private sealed class RectDocument
    {
        public int? X { get; set; }
        public int? Y { get; set; }
        public int? Width { get; set; }
        public int? Height { get; set; }

        public static RectDocument From(PixelRect rect) => new() { X = rect.X, Y = rect.Y, Width = rect.Width, Height = rect.Height };
    }
}
