using RC3PO.Barcode.Core;
using SkiaSharp;

namespace RC3PO.Barcode.SkiaSharp;

/// <summary>SkiaSharp outputs for <see cref="BarcodeBuilder"/>: <c>builder.ToSkiaPng()</c>.</summary>
public static class BarcodeBuilderExtensions
{
    /// <summary>Renders to a new bitmap. The caller owns it and must dispose it.</summary>
    /// <param name="builder">The configured barcode builder.</param>
    /// <param name="typeface">Font for the human-readable text; <see langword="null"/> looks up <see cref="BarcodeOptions.FontFamily"/>.</param>
    /// <returns>A new RGBA bitmap of the rendered barcode.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static SKBitmap ToSkiaBitmap(this BarcodeBuilder builder, SKTypeface? typeface = null) =>
        Builder(builder).Render(new SkiaRenderer(typeface));

    /// <summary>Renders to PNG bytes (lossless, keeps transparency).</summary>
    /// <param name="builder">The configured barcode builder.</param>
    /// <param name="typeface">Font for the human-readable text; <see langword="null"/> looks up <see cref="BarcodeOptions.FontFamily"/>.</param>
    /// <returns>The encoded PNG image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">SkiaSharp could not encode the image.</exception>
    public static byte[] ToSkiaPng(this BarcodeBuilder builder, SKTypeface? typeface = null) =>
        Encode(builder, SKEncodedImageFormat.Png, 100, typeface);

    /// <summary>JPEG has no alpha channel: use an opaque background.</summary>
    /// <param name="builder">The configured barcode builder.</param>
    /// <param name="quality">0 (smallest) to 100 (best).</param>
    /// <param name="typeface">Font for the human-readable text; <see langword="null"/> looks up <see cref="BarcodeOptions.FontFamily"/>.</param>
    /// <returns>The encoded JPEG image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="quality"/> is outside 0 to 100.</exception>
    /// <exception cref="InvalidOperationException">SkiaSharp could not encode the image.</exception>
    public static byte[] ToSkiaJpeg(this BarcodeBuilder builder, int quality = 90, SKTypeface? typeface = null) =>
        Encode(builder, SKEncodedImageFormat.Jpeg, Quality(quality), typeface);

    /// <summary>Renders to lossy WebP bytes.</summary>
    /// <param name="builder">The configured barcode builder.</param>
    /// <param name="quality">0 (smallest) to 100 (best, still lossy).</param>
    /// <param name="typeface">Font for the human-readable text; <see langword="null"/> looks up <see cref="BarcodeOptions.FontFamily"/>.</param>
    /// <returns>The encoded WebP image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="quality"/> is outside 0 to 100.</exception>
    /// <exception cref="InvalidOperationException">SkiaSharp could not encode the image.</exception>
    public static byte[] ToSkiaWebp(this BarcodeBuilder builder, int quality = 90, SKTypeface? typeface = null) =>
        Encode(builder, SKEncodedImageFormat.Webp, Quality(quality), typeface);

    private static byte[] Encode(BarcodeBuilder builder, SKEncodedImageFormat format, int quality, SKTypeface? typeface)
    {
        using var bitmap = builder.ToSkiaBitmap(typeface);
        using var data = bitmap.Encode(format, quality)
                         ?? throw new InvalidOperationException($"SkiaSharp could not encode {format}.");
        return data.ToArray();
    }

    private static BarcodeBuilder Builder(BarcodeBuilder builder) =>
        builder ?? throw new ArgumentNullException(nameof(builder));

    private static int Quality(int quality) => quality is >= 0 and <= 100
        ? quality
        : throw new ArgumentOutOfRangeException(nameof(quality), quality, "Quality must be between 0 and 100.");
}
