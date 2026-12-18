using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using MapleOverlay.Vision.CharacterName;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace MapleOverlay.App.Characters;

/// <summary>
/// Windows' built-in text recognition (<c>Windows.Media.Ocr</c>), run on the player's own PC: no new library and nothing
/// is uploaded. Uses the profile languages, falling back to English; null engine when Windows has neither.
/// </summary>
internal sealed class WindowsTextRecognizer : ITextRecognizer
{
    private readonly OcrEngine? _engine =
        OcrEngine.TryCreateFromUserProfileLanguages() ?? OcrEngine.TryCreateFromLanguage(new Language("en-US"));

    public bool Available => _engine is not null;

    public IReadOnlyList<string> Recognize(int width, int height, byte[] bgra)
    {
        if (_engine is null)
        {
            return [];
        }
        try
        {
            using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
                bgra.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore);
            // Called from a worker thread: the wait can't deadlock on the UI thread.
            var result = _engine.RecognizeAsync(bitmap).AsTask().GetAwaiter().GetResult();
            return result.Lines.Select(l => l.Text).ToList();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Text recognition failed: {ex.Message}");
            return [];
        }
    }
}
