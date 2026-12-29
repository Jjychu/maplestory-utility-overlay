using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The picture kept with a fight: a JPEG no wider than <see cref="Widest"/>.</summary>
internal static class FightPicture
{
    public const int Widest = 1280;

    private const int Quality = 80;

    public static byte[] Encode(TemplateImageData picture)
    {
        BitmapSource source = BitmapSource.Create(
            picture.Width, picture.Height, 96, 96, PixelFormats.Bgr32, null, picture.Bgra.ToArray(), picture.Width * 4);
        if (picture.Width > Widest)
        {
            var scale = (double)Widest / picture.Width;
            source = new TransformedBitmap(source, new ScaleTransform(scale, scale));
        }
        var jpeg = new JpegBitmapEncoder { QualityLevel = Quality };
        jpeg.Frames.Add(BitmapFrame.Create(source));
        using var file = new MemoryStream();
        jpeg.Save(file);
        return file.ToArray();
    }

    /// <summary>Null if it isn't a picture that can be read.</summary>
    /// <param name="width">Read at this width, for a small picture; 0 reads it as it is.</param>
    public static ImageSource? Decode(byte[]? file, int width = 0)
    {
        if (file is null)
        {
            return null;
        }
        try
        {
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.DecodePixelWidth = width;
            picture.StreamSource = new MemoryStream(file);
            picture.EndInit();
            picture.Freeze();
            return picture;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
