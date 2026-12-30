using System.Windows.Input;
using MapleOverlay.Features.Common;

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
    public string Describe() => HotkeyText.Describe(VirtualKey, Modifiers);
}
