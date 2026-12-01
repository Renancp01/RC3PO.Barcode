namespace RC3PO.Barcode.Core;

/// <summary>
/// Rendering options shared by every renderer. Sizes are in modules (the narrowest bar) except <see cref="Scale"/>,
/// so vector, raster and printer outputs stay proportional.
/// </summary>
public sealed class BarcodeOptions
{
    private double _scale = 2;
    private double _barHeight = 50;
    private int _quietZone = 4;
    private double _fontSize = 9;
    private int _margin;
    private string _fontFamily = "monospace";
    private BarcodeRotation _rotation;

    /// <summary>Output units (pixels, points or dots) per module.</summary>
    public double Scale
    {
        get => _scale;
        set => _scale = Positive(value, nameof(Scale));
    }

    /// <summary>Bar height in modules. Applies to 1D symbologies only.</summary>
    public double BarHeight
    {
        get => _barHeight;
        set => _barHeight = Positive(value, nameof(BarHeight));
    }

    /// <summary>Blank margin in modules. Horizontal for 1D, all sides for 2D.</summary>
    public int QuietZone
    {
        get => _quietZone;
        set => _quietZone = value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(QuietZone), value, "Quiet zone cannot be negative.");
    }

    /// <summary>Blank border in modules on every side, outside the quiet zone and the text. Defaults to 0.</summary>
    public int Margin
    {
        get => _margin;
        set => _margin = value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Margin), value, "Margin cannot be negative.");
    }

    /// <summary>Human-readable text size in modules.</summary>
    public double FontSize
    {
        get => _fontSize;
        set => _fontSize = Positive(value, nameof(FontSize));
    }

    /// <summary>
    /// Font of the human-readable text. SVG writes it as-is (any CSS family list) and SkiaSharp looks it up by name.
    /// PDF and EPS map it to a standard font: names with "sans", "arial" or "helvetica" to Helvetica, "serif" or "times"
    /// to Times-Roman, anything else (including the default "monospace") to Courier. PNG, BMP, ZPL and ASCII always
    /// use their built-in font and ignore it.
    /// </summary>
    public string FontFamily
    {
        get => _fontFamily;
        set => _fontFamily = value is null ? throw new ArgumentNullException(nameof(FontFamily))
            : string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("Font family cannot be empty.", nameof(FontFamily))
            : value;
    }

    /// <summary>Clockwise rotation of the whole output; 90 and 270 swap the width and height.</summary>
    public BarcodeRotation Rotation
    {
        get => _rotation;
        set => _rotation = value is BarcodeRotation.None or BarcodeRotation.Clockwise90 or BarcodeRotation.UpsideDown or BarcodeRotation.Clockwise270
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Rotation), value, "Rotation must be a multiple of 90 degrees.");
    }

    /// <summary>Draw the human-readable text below the bars when the symbology has one.</summary>
    public bool ShowText { get; set; } = true;

    /// <summary>Color of the bars and text. Defaults to black.</summary>
    public BarcodeColor Foreground { get; set; } = BarcodeColor.Black;

    /// <summary>Color of the canvas behind the bars. Defaults to white.</summary>
    public BarcodeColor Background { get; set; } = BarcodeColor.White;

    /// <summary>Image over the center of a 2D symbol, or <c>null</c>. Checked against <see cref="BarcodeSymbol.MaxLogoSize"/>.</summary>
    public BarcodeLogo? Logo { get; set; }

    private static double Positive(double value, string name) =>
        value > 0 && !double.IsInfinity(value) // NaN fails "> 0"
            ? value
            : throw new ArgumentOutOfRangeException(name, value, $"{name} must be a positive finite number.");
}
