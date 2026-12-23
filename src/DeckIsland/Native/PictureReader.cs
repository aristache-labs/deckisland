using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeckIsland.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using ZXing;
using ZXing.Common;

namespace DeckIsland.Native;

// Reads the text (Windows' own OCR) and the QR code (ZXing) in a picture. Both on this PC, both slow: callers run them off the UI
// thread, with a frozen picture.
internal static class PictureReader
{
    private const long MaxQrPixels = 24_000_000;

    /// <summary>Whether Windows can read any language; if not, one has to be added in its language settings.</summary>
    public static bool CanReadText => OcrEngine.AvailableRecognizerLanguages.Count > 0;

    // The user's first language that Windows can read. The English reader turns ș and ă into other letters, while those of other
    // languages in Latin script read English as well: an installed one is taken before it.
    private static OcrEngine? Engine()
    {
        var installed = OcrEngine.AvailableRecognizerLanguages;
        if (OcrEngine.TryCreateFromUserProfileLanguages() is { } own && !English(own.RecognizerLanguage)) return own;
        var language = installed.FirstOrDefault(l => l.Script == "Latn" && !English(l)) ?? installed.FirstOrDefault();
        return language is null ? null : OcrEngine.TryCreateFromLanguage(language);

        static bool English(Windows.Globalization.Language l) => l.LanguageTag.StartsWith("en", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The text, empty when there is none; null when it could not be read.</summary>
    public static async Task<string?> ReadText(BitmapSource picture)
    {
        try
        {
            if (Engine() is not { } engine) return null;
            double scale = Math.Min(1, OcrEngine.MaxImageDimension / (double)Math.Max(picture.PixelWidth, picture.PixelHeight));
            var (pixels, width, height) = Pixels(scale < 1 ? new TransformedBitmap(picture, new ScaleTransform(scale, scale)) : picture);
            using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore);
            return PictureText.Join((await engine.RecognizeAsync(bitmap)).Lines.Select(line => line.Text));
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException or NotSupportedException or OutOfMemoryException) { return null; }
    }

    public static string? ReadQr(BitmapSource picture)
    {
        if ((long)picture.PixelWidth * picture.PixelHeight > MaxQrPixels) return null;
        var (pixels, width, height) = Pixels(picture);
        var reader = new BarcodeReaderGeneric
        {
            AutoRotate = true,
            Options = new DecodingOptions { TryHarder = true, PossibleFormats = [BarcodeFormat.QR_CODE] }
        };
        return reader.Decode(pixels, width, height, RGBLuminanceSource.BitmapFormat.BGRA32)?.Text;
    }

    private static (byte[] Pixels, int Width, int Height) Pixels(BitmapSource picture)
    {
        var bitmap = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        int stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        return (pixels, bitmap.PixelWidth, bitmap.PixelHeight);
    }
}
