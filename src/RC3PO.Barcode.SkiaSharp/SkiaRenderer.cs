using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using SkiaSharp;

namespace RC3PO.Barcode.SkiaSharp;

/// <summary>
/// Raster renderer: draws <see cref="BarcodeLayout"/> into a new RGBA <see cref="SKBitmap"/> of
/// <c>round(layout size * Scale)</c> pixels. Bar edges are snapped to whole pixels with antialiasing off,
/// so scanners see hard edges; text is antialiased.
/// </summary>
/// <remarks>
/// The returned bitmap is owned by the caller, who must dispose it. A typeface passed to the constructor is
/// not disposed by the renderer; keep it alive while rendering. Without one, <see cref="BarcodeOptions.FontFamily"/>
/// is looked up with <see cref="SKTypeface.FromFamilyName(string)"/>, except the default "monospace", which keeps
/// <see cref="SKTypeface.Default"/>. Both are empty where no system fonts exist (e.g. Linux with
/// SkiaSharp.NativeAssets.Linux.NoDependencies).
/// </remarks>
public sealed class SkiaRenderer : IBarcodeRenderer<SKBitmap>
{
    private readonly SKTypeface? _typeface;

    /// <summary>Creates a renderer, optionally with a fixed typeface for the human-readable text.</summary>
    /// <param name="typeface">Font for the human-readable text, e.g. <c>SKTypeface.FromFile("font.ttf")</c>.</param>
    public SkiaRenderer(SKTypeface? typeface = null) => _typeface = typeface;

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The logo is an SVG image, which this renderer cannot draw.</exception>
    /// <exception cref="ArgumentException">The logo image could not be decoded.</exception>
    public SKBitmap Render(BarcodeSymbol symbol, BarcodeOptions options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        var layout = BarcodeLayout.Compute(symbol, options);
        var scale = options.Scale;

        var bitmap = new SKBitmap(new SKImageInfo(
            Math.Max(1, Px(layout.Width, scale)), Math.Max(1, Px(layout.Height, scale)),
            SKColorType.Rgba8888, SKAlphaType.Premul));
        try
        {
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(ToSkColor(options.Background));

            using var paint = new SKPaint { Color = ToSkColor(options.Foreground), IsAntialias = false, Style = SKPaintStyle.Fill };
            foreach (var bar in layout.Bars)
            {
                // Snapping both edges (not x + width) keeps adjacent bars and gaps free of seams or overlaps.
                canvas.DrawRect(new SKRect(Px(bar.X, scale), Px(bar.Y, scale),
                    Px(bar.X + bar.Width, scale), Px(bar.Y + bar.Height, scale)), paint);
            }

            if (layout.LogoArea is { } area) DrawLogo(canvas, options.Logo!, area, layout.Rotation, scale);

            if (layout.Texts.Count > 0)
            {
                paint.IsAntialias = true;
                using var lookedUp = _typeface is null ? TypefaceFor(options.FontFamily) : null;
                using var font = new SKFont(_typeface ?? lookedUp ?? SKTypeface.Default, (float)(layout.FontSize * scale));
                foreach (var text in layout.Texts)
                {
                    float x = (float)(text.X * scale), y = (float)(text.Y * scale);
                    canvas.Save();
                    canvas.RotateDegrees((int)text.Rotation, x, y);
                    canvas.DrawText(Printable(text.Text), x, y, SKTextAlign.Center, font, paint);
                    canvas.Restore();
                }
            }

            canvas.Flush();
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    // Fit inside the blank square keeping the aspect ratio; the square itself stays background-colored.
    // The typeface the family names, or null for the default typeface. The caller disposes it.
    private static SKTypeface? TypefaceFor(string family) =>
        family == "monospace" ? null : SKTypeface.FromFamilyName(family);

    private static void DrawLogo(SKCanvas canvas, BarcodeLogo logo, LayoutBar area, BarcodeRotation rotation, double scale)
    {
        if (logo.MediaType == "image/svg+xml")
            throw new NotSupportedException("SkiaRenderer cannot draw SVG logos; pass PNG, JPEG, GIF or WebP, or use SvgRenderer.");

        using var data = SKData.CreateCopy(logo.Image.Span);
        using var image = SKImage.FromEncodedData(data)
                          ?? throw new ArgumentException($"The {logo.MediaType} logo could not be decoded.", nameof(logo));

        var box = new SKRect(Px(area.X, scale), Px(area.Y, scale), Px(area.X + area.Width, scale), Px(area.Y + area.Height, scale));
        var fit = Math.Min(box.Width / image.Width, box.Height / image.Height);
        float w = image.Width * fit, h = image.Height * fit;
        var dest = SKRect.Create(box.MidX - w / 2, box.MidY - h / 2, w, h);
        canvas.Save();
        canvas.RotateDegrees((int)rotation, box.MidX, box.MidY); // the image turns with the symbol
        canvas.DrawImage(image, dest, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        canvas.Restore();
    }

    private static int Px(double modules, double scale) => (int)Math.Round(modules * scale, MidpointRounding.AwayFromZero);

    private static SKColor ToSkColor(BarcodeColor color) => new(color.R, color.G, color.B, color.A);

    // Control characters (e.g. GS1 FNC1 as GS) would render as missing-glyph boxes.
    private static string Printable(string text)
    {
        foreach (var c in text)
        {
            if (c < ' ') return new string(text.Where(ch => ch >= ' ').ToArray());
        }

        return text;
    }
}
