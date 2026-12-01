namespace RC3PO.Barcode.Core;

/// <summary>
/// Encoder output: the modules plus what only the symbology knows (human-readable text, its layout and the
/// minimum quiet zone). Renderers draw it through <see cref="BarcodeLayout"/>.
/// </summary>
public sealed class BarcodeSymbol
{
    private static readonly TextSegment[] NoSegments = [];

    /// <summary>Creates a symbol from encoded modules and the metadata renderers need.</summary>
    /// <param name="matrix">Encoded modules.</param>
    /// <param name="text">Full human-readable text, or <c>null</c> when the symbology prints none (QR Code, Data Matrix).</param>
    /// <param name="quietZone">Minimum quiet zone required by the symbology, in modules.</param>
    /// <param name="maxLogoSize">
    /// Largest logo the symbol still decodes with, as a fraction of its width; 0 when logos are not supported.
    /// </param>
    /// <param name="textSegments">
    /// Optional split layout for <paramref name="text"/>. When present, bars outside every segment are drawn as
    /// guard bars (extended into the text band). When empty, <paramref name="text"/> is centered below the bars.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="quietZone"/> is negative, or <paramref name="maxLogoSize"/> is outside [0, 1).</exception>
    public BarcodeSymbol(BarcodeMatrix matrix, string? text, int quietZone, IReadOnlyList<TextSegment>? textSegments = null,
        double maxLogoSize = 0)
    {
        if (quietZone < 0) throw new ArgumentOutOfRangeException(nameof(quietZone), quietZone, "Quiet zone cannot be negative.");
        if (!(maxLogoSize >= 0 && maxLogoSize < 1))
            throw new ArgumentOutOfRangeException(nameof(maxLogoSize), maxLogoSize, "Max logo size must be in [0, 1).");
        MaxLogoSize = maxLogoSize;
        Matrix = matrix;
        Text = text;
        QuietZone = quietZone;
        TextSegments = textSegments ?? NoSegments;
    }

    /// <summary>Encoded modules.</summary>
    public BarcodeMatrix Matrix { get; }

    /// <summary>Full human-readable text, or <c>null</c> when the symbology prints none.</summary>
    public string? Text { get; }

    /// <summary>Minimum quiet zone required by the symbology, in modules.</summary>
    public int QuietZone { get; }

    /// <summary>Split layout for <see cref="Text"/>; empty when the text is drawn as a single centered line.</summary>
    public IReadOnlyList<TextSegment> TextSegments { get; }

    /// <summary>Largest logo side, as a fraction of the symbol width, that still decodes; 0 = no logo allowed.</summary>
    public double MaxLogoSize { get; }
}
