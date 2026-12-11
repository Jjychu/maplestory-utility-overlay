using MapleOverlay.Core;

namespace MapleOverlay.TestSupport;

/// <summary>In-memory template images; <see cref="Set"/> and <see cref="Clear"/> raise <see cref="Changed"/> like a profile reload.</summary>
public sealed class FakeTemplateImages : ITemplateImages
{
    private readonly Dictionary<string, TemplateImageData> _images = [];

    public event EventHandler? Changed;

    public TemplateImageData? Get(string templateId) => _images.GetValueOrDefault(templateId);

    public void Set(string templateId, TemplateImageData image)
    {
        _images[templateId] = image;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        _images.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A solid-colour BGRA image.</summary>
    public static TemplateImageData Solid(int width, int height, byte b, byte g, byte r, byte a = 255)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = b;
            pixels[i + 1] = g;
            pixels[i + 2] = r;
            pixels[i + 3] = a;
        }
        return new TemplateImageData(width, height, pixels);
    }
}
