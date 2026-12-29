using System.IO;
using System.Text.RegularExpressions;

namespace MapleOverlay.App.Tests;

public class SwitchLabelTests
{
    [Fact]
    public void No_control_is_labelled_just_On()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "MapleOverlay.sln")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }
        // A switch shows its state itself; "On" beside it is noise. Matches XAML attributes, object initialisers and Switch("On", ...).
        var label = new Regex(@"(Content|Text)\s*=\s*""On""|Switch\(\s*""On""");
        var found = Directory.EnumerateFiles(Path.Combine(folder, "src"), "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => label.IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName);

        Assert.Empty(found);
    }
}
