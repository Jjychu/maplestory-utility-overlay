using System.Windows.Input;

namespace MapleOverlay.App.QuickMenu;

/// <summary>The global <c>quick-menu</c> settings section: which key opens the menu over the game.</summary>
public sealed class QuickMenuSettings
{
    public const string SectionKey = "quick-menu";

    /// <summary>The <c>/ ?</c> key (VK_OEM_2).</summary>
    public const int DefaultVirtualKey = 0xBF;

    /// <summary>A Windows virtual-key code; 0 turns the hotkey off.</summary>
    public int VirtualKey { get; set; } = DefaultVirtualKey;

    /// <summary>Ctrl by default: it reaches the app without administrator rights, while plain and Shift keys don't.</summary>
    public ModifierKeys Modifiers { get; set; } = ModifierKeys.Control;

    /// <summary>Picking a character closes the menu. Off: it stays open.</summary>
    public bool CloseAfterCharacter { get; set; } = true;

    /// <summary>Off unless the player turns it on; see <see cref="IElevation"/>.</summary>
    public bool AlwaysRunAsAdmin { get; set; }

    /// <summary>Ask at each start whether to run as administrator. Ignored with <see cref="AlwaysRunAsAdmin"/>.</summary>
    public bool AskToRunAsAdmin { get; set; }

    /// <summary>The hotkey as the player reads it, e.g. "Ctrl + /".</summary>
    public string Describe()
    {
        if (VirtualKey == 0)
        {
            return "Off";
        }
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control))
        {
            parts.Add("Ctrl");
        }
        if (Modifiers.HasFlag(ModifierKeys.Alt))
        {
            parts.Add("Alt");
        }
        if (Modifiers.HasFlag(ModifierKeys.Shift))
        {
            parts.Add("Shift");
        }
        if (Modifiers.HasFlag(ModifierKeys.Windows))
        {
            parts.Add("Win");
        }
        parts.Add(KeyName(KeyInterop.KeyFromVirtualKey(VirtualKey)));
        return string.Join(" + ", parts);
    }

    private static string KeyName(Key key) => key switch
    {
        Key.OemQuestion => "/",
        Key.OemTilde => "`",
        Key.OemMinus => "-",
        Key.OemPlus => "=",
        Key.OemOpenBrackets => "[",
        Key.OemCloseBrackets => "]",
        Key.OemPipe => "\\",
        Key.OemSemicolon => ";",
        Key.OemQuotes => "'",
        Key.OemComma => ",",
        Key.OemPeriod => ".",
        >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
        _ => key.ToString(),
    };
}
