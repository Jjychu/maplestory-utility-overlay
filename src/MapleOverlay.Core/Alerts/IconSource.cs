using System.ComponentModel;

namespace MapleOverlay.Core.Alerts;

/// <summary>Something with an icon whose colour the colour controls can offer; raises a change when the icon may have changed.</summary>
public interface IIconSource : INotifyPropertyChanged
{
    /// <summary>The icon as it is now; null without one.</summary>
    TemplateImageData? IconImage { get; }
}

/// <summary>An <see cref="IIconSource"/> that looks the icon up when asked; its owner calls <see cref="Refresh"/> when it may have changed.</summary>
public sealed class IconSource(Func<TemplateImageData?> icon) : IIconSource
{
    private readonly Func<TemplateImageData?> _icon = icon ?? throw new ArgumentNullException(nameof(icon));

    public event PropertyChangedEventHandler? PropertyChanged;

    public TemplateImageData? IconImage => _icon();

    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconImage)));
}
