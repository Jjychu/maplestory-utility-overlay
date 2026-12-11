using System.Globalization;
using MapleOverlay.Calibration;

// Dev-only helper for building calibration profiles by hand before the wizard (T12) exists.
// See dev/calibration-profiles/README.md.

const string Usage = """
    Usage:
      build <definition.json> <screenshot.png> [--out <root> | --install]
          Crops every template in the definition from the screenshot at its sourceRect and saves the
          profile under <root>/<width>x<height>_<ui-scale>/. Default root: artifacts/dev-profiles.
          --install saves into the app's profile folder (%AppData%/MapleOverlay/calibration) instead.
      crop <screenshot.png> <x> <y> <width> <height> <out.png>
          Crops one rectangle (client-area pixels) to a PNG, e.g. to find an icon's exact box.
    """;

try
{
    return args switch
    {
        ["build", var definition, var screenshot, .. var rest] => Build(definition, screenshot, rest),
        ["crop", var screenshot, var x, var y, var w, var h, var output] => Crop(screenshot, x, y, w, h, output),
        _ => Fail(Usage),
    };
}
catch (CalibrationProfileException ex)
{
    return Fail($"Invalid profile: {ex.Message}");
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or FormatException)
{
    return Fail(ex.Message);
}

static int Build(string definitionPath, string screenshotPath, string[] options)
{
    string root;
    switch (options)
    {
        case []:
            root = Path.Combine("artifacts", "dev-profiles");
            break;
        case ["--out", var outRoot]:
            root = outRoot;
            break;
        case ["--install"]:
            root = CalibrationProfileStore.DefaultRootDirectory;
            break;
        default:
            return Fail(Usage);
    }

    var screenshot = TemplateImage.LoadPng(screenshotPath);
    var profile = CalibrationProfileFiles.LoadDefinition(definitionPath, screenshot);
    var store = new CalibrationProfileStore(root);
    store.Save(profile);

    Console.WriteLine($"Saved profile {profile.Key} to {store.DirectoryFor(profile.Key)}");
    Console.WriteLine($"  icon size {profile.IconSize}");
    foreach (var (id, rect) in profile.Regions)
    {
        Console.WriteLine($"  region   {id,-16} {rect}");
    }
    foreach (var template in profile.Templates)
    {
        Console.WriteLine($"  template {template.Id,-16} {template.SourceRect} in [{string.Join(", ", template.SearchRegionIds)}]");
    }
    return 0;
}

static int Crop(string screenshotPath, string x, string y, string width, string height, string outputPath)
{
    var rect = new PixelRect(ParseInt(x), ParseInt(y), ParseInt(width), ParseInt(height));
    var image = TemplateImage.LoadPng(screenshotPath).Crop(rect);
    var directory = Path.GetDirectoryName(Path.GetFullPath(outputPath));
    if (directory is not null)
    {
        Directory.CreateDirectory(directory);
    }
    image.SavePng(outputPath);
    Console.WriteLine($"Wrote {rect} to {outputPath}");
    return 0;
}

static int ParseInt(string value) => int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
