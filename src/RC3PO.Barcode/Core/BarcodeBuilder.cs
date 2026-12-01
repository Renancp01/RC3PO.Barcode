using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Renderers;

namespace RC3PO.Barcode.Core;

/// <summary>
/// Fluent entry point: <c>BarcodeBuilder.Create("590123412345", BarcodeType.Ean13).WithScale(3).ToSvg()</c>.
/// Content is validated and encoded in <see cref="Create(string, BarcodeType)"/>, so errors surface immediately.
/// </summary>
public sealed class BarcodeBuilder
{
    private readonly BarcodeOptions _options;

    private BarcodeBuilder(BarcodeSymbol symbol)
    {
        Symbol = symbol;
        _options = new BarcodeOptions { QuietZone = symbol.QuietZone };
    }

    /// <summary>Encodes <paramref name="content"/> with the default options of <paramref name="type"/>.</summary>
    /// <param name="content">Text to encode.</param>
    /// <param name="type">Symbology to use.</param>
    /// <returns>A builder holding the encoded symbol.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a supported symbology.</exception>
    /// <exception cref="InvalidBarcodeException">Content is not valid for <paramref name="type"/>.</exception>
    public static BarcodeBuilder Create(string content, BarcodeType type) => Create(content, EncoderFor(type));

    /// <summary>
    /// Encodes raw bytes as-is (no text conversion), e.g. a signed token. Only 2D symbologies take binary data.
    /// </summary>
    /// <param name="data">Raw bytes to encode.</param>
    /// <param name="type">Symbology to use; must be a 2D symbology.</param>
    /// <returns>A builder holding the encoded symbol.</returns>
    /// <exception cref="NotSupportedException"><paramref name="type"/> encodes text only.</exception>
    /// <exception cref="InvalidBarcodeException">Data is empty or too long for <paramref name="type"/>.</exception>
    public static BarcodeBuilder Create(ReadOnlySpan<byte> data, BarcodeType type) =>
        EncoderFor(type) is IBinaryBarcodeEncoder binary
            ? Create(data, binary)
            : throw new NotSupportedException($"{type} encodes text only; binary data needs a 2D symbology such as QR Code.");

    /// <inheritdoc cref="Create(ReadOnlySpan{byte}, BarcodeType)"/>
    public static BarcodeBuilder Create(ReadOnlySpan<byte> data, IBinaryBarcodeEncoder encoder)
    {
        if (encoder is null) throw new ArgumentNullException(nameof(encoder));
        return new BarcodeBuilder(encoder.Encode(data));
    }

    private static IBarcodeEncoder EncoderFor(BarcodeType type) => type switch
    {
        BarcodeType.Ean13 => new Ean13Encoder(),
        BarcodeType.Ean8 => new Ean8Encoder(),
        BarcodeType.UpcA => new UpcAEncoder(),
        BarcodeType.UpcE => new UpcEEncoder(),
        BarcodeType.Code128 => new Code128Encoder(),
        BarcodeType.Gs1128 => new Gs1128Encoder(),
        BarcodeType.Code39 => new Code39Encoder(),
        BarcodeType.Code93 => new Code93Encoder(),
        BarcodeType.Codabar => new CodabarEncoder(),
        BarcodeType.Interleaved2Of5 => new Interleaved2Of5Encoder(),
        BarcodeType.Itf14 => new Itf14Encoder(),
        BarcodeType.QrCode => new QrCodeEncoder(),
        BarcodeType.DataMatrix => new DataMatrixEncoder(),
        BarcodeType.Pdf417 => new Pdf417Encoder(),
        BarcodeType.Aztec => new AztecEncoder(),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported barcode type."),
    };

    /// <summary>Uses a configured encoder, e.g. <c>new QrCodeEncoder(QrErrorCorrectionLevel.H)</c>, or a custom one.</summary>
    /// <param name="content">Text to encode.</param>
    /// <param name="encoder">Encoder to use.</param>
    /// <returns>A builder holding the encoded symbol.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="encoder"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidBarcodeException">Content is not valid for <paramref name="encoder"/>.</exception>
    public static BarcodeBuilder Create(string content, IBarcodeEncoder encoder)
    {
        if (encoder is null) throw new ArgumentNullException(nameof(encoder));
        return new BarcodeBuilder(encoder.Encode(content));
    }

    /// <summary>The encoded symbol that every output is rendered from.</summary>
    public BarcodeSymbol Symbol { get; }

    /// <summary>The modules of <see cref="Symbol"/>.</summary>
    public BarcodeMatrix Matrix => Symbol.Matrix;

    /// <summary>Sets the output units (pixels, points or dots) per module.</summary>
    /// <param name="scale">Units per module; must be a positive finite number.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scale"/> is not a positive finite number.</exception>
    public BarcodeBuilder WithScale(double scale)
    {
        _options.Scale = scale;
        return this;
    }

    /// <summary>Sets the bar height in modules (1D symbologies only).</summary>
    /// <param name="barHeight">Height in modules; must be a positive finite number.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="barHeight"/> is not a positive finite number.</exception>
    public BarcodeBuilder WithBarHeight(double barHeight)
    {
        _options.BarHeight = barHeight;
        return this;
    }

    /// <summary>Sets the blank quiet zone around the symbol, in modules.</summary>
    /// <param name="modules">Quiet zone in modules; cannot be negative.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="modules"/> is negative.</exception>
    public BarcodeBuilder WithQuietZone(int modules)
    {
        _options.QuietZone = modules;
        return this;
    }

    /// <summary>Blank border in modules on every side, outside the quiet zone and the text.</summary>
    /// <param name="modules">Margin in modules; cannot be negative.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="modules"/> is negative.</exception>
    public BarcodeBuilder WithMargin(int modules)
    {
        _options.Margin = modules;
        return this;
    }

    /// <summary>Turns the whole output clockwise; 90 and 270 swap width and height.</summary>
    /// <param name="rotation">Rotation to apply.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rotation"/> is not a defined <see cref="BarcodeRotation"/> value.</exception>
    public BarcodeBuilder WithRotation(BarcodeRotation rotation)
    {
        _options.Rotation = rotation;
        return this;
    }

    /// <inheritdoc cref="BarcodeOptions.FontFamily"/>
    /// <param name="fontFamily">Font family of the human-readable text.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fontFamily"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="fontFamily"/> is empty or white space.</exception>
    public BarcodeBuilder WithFontFamily(string fontFamily)
    {
        _options.FontFamily = fontFamily;
        return this;
    }

    /// <summary>Shows or hides the human-readable text.</summary>
    /// <param name="show"><c>true</c> to draw the text below the bars when the symbology has one.</param>
    /// <returns>This builder.</returns>
    public BarcodeBuilder WithText(bool show)
    {
        _options.ShowText = show;
        return this;
    }

    /// <summary>Sets the colors of the bars and of the background.</summary>
    /// <param name="foreground">Color of the bars and text.</param>
    /// <param name="background">Color of the canvas behind the bars.</param>
    /// <returns>This builder.</returns>
    public BarcodeBuilder WithColors(BarcodeColor foreground, BarcodeColor background)
    {
        _options.Foreground = foreground;
        _options.Background = background;
        return this;
    }

    /// <summary>
    /// Draws <paramref name="image"/> (PNG, JPEG, GIF, WebP or SVG) over the center of a QR Code, leaving the modules
    /// under it blank. Rendered by <see cref="ToSvg"/> and the SkiaSharp package; the other outputs (including BMP) throw
    /// <see cref="NotSupportedException"/>.
    /// </summary>
    /// <param name="image">PNG, JPEG, GIF, WebP or SVG bytes.</param>
    /// <param name="size">
    /// Side of the logo as a fraction of the symbol width; defaults to 0.25, or the symbol's maximum when lower.
    /// Use <see cref="Encoders.TwoDimensional.QrErrorCorrectionLevel.H"/> for the largest logos (up to 0.34).
    /// </param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not between 0 and 1 (exclusive).</exception>
    /// <exception cref="ArgumentException"><paramref name="image"/> is not a supported image format.</exception>
    /// <exception cref="InvalidOperationException">The symbology has no logo support, or the logo is too large to decode.</exception>
    public BarcodeBuilder WithLogo(byte[] image, double? size = null)
    {
        var logo = new BarcodeLogo(image, size ?? Math.Min(0.25, Symbol.MaxLogoSize > 0 ? Symbol.MaxLogoSize : 0.25));
        BarcodeLayout.CheckLogo(Symbol, logo);
        _options.Logo = logo;
        return this;
    }

    /// <summary>Renders with any renderer, including the ones from extension packages.</summary>
    /// <typeparam name="TOutput">Type of the rendered output.</typeparam>
    /// <param name="renderer">Renderer to use.</param>
    /// <returns>The rendered output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="renderer"/> is <c>null</c>.</exception>
    public TOutput Render<TOutput>(IBarcodeRenderer<TOutput> renderer)
    {
        if (renderer is null) throw new ArgumentNullException(nameof(renderer));
        return renderer.Render(Symbol, _options);
    }

    /// <summary>Renders the barcode as an SVG document.</summary>
    /// <returns>The SVG markup.</returns>
    public string ToSvg() => Render(new SvgRenderer());

    /// <summary>Renders the barcode as a PNG image.</summary>
    /// <returns>The PNG file bytes.</returns>
    public byte[] ToPng() => Render(new PngByteRenderer());

    /// <summary>1-bit BMP with the same pixels as <see cref="ToPng"/>; colors are written opaque.</summary>
    /// <returns>The BMP file bytes.</returns>
    public byte[] ToBmp() => Render(new BmpRenderer());

    /// <summary>Renders the barcode as a PDF document.</summary>
    /// <returns>The PDF file bytes.</returns>
    public byte[] ToPdf() => Render(new PdfRenderer());

    /// <summary>Renders the barcode as Encapsulated PostScript.</summary>
    /// <returns>The EPS source.</returns>
    public string ToEps() => Render(new EpsRenderer());

    /// <summary>Renders the barcode as ZPL label commands.</summary>
    /// <returns>The ZPL source.</returns>
    public string ToZpl() => Render(new ZplRenderer());

    /// <summary>Renders the barcode as Unicode block art for terminals.</summary>
    /// <returns>The text drawing.</returns>
    public string ToAscii() => Render(new AsciiRenderer());
}
