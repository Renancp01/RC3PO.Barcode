namespace RC3PO.Barcode.Core;

/// <summary>
/// An image drawn over the center of a 2D symbol. The modules under it are left blank, so error correction recovers
/// them whatever the image looks like. Supported by <c>SvgRenderer</c> and <c>SkiaRenderer</c>.
/// </summary>
public sealed class BarcodeLogo
{
    private readonly byte[] _image;

    /// <summary>Creates a logo from encoded image bytes.</summary>
    /// <param name="image">PNG, JPEG, GIF, WebP or SVG bytes (detected from the content). Copied.</param>
    /// <param name="size">Side of the square logo area as a fraction of the symbol width, e.g. 0.25.</param>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not between 0 and 1 (exclusive).</exception>
    /// <exception cref="ArgumentException"><paramref name="image"/> is not a PNG, JPEG, GIF, WebP or SVG image.</exception>
    public BarcodeLogo(byte[] image, double size)
    {
        if (image is null) throw new ArgumentNullException(nameof(image));
        if (!(size > 0 && size < 1)) // also rejects NaN
            throw new ArgumentOutOfRangeException(nameof(size), size, "Logo size must be a fraction of the symbol width between 0 and 1.");

        MediaType = DetectMediaType(image)
                    ?? throw new ArgumentException("Logo must be a PNG, JPEG, GIF, WebP or SVG image.", nameof(image));
        _image = (byte[])image.Clone();
        Size = size;
    }

    /// <summary>The encoded image bytes (a private copy of the array given to the constructor).</summary>
    public ReadOnlyMemory<byte> Image => _image;

    /// <summary><c>image/png</c>, <c>image/jpeg</c>, <c>image/gif</c>, <c>image/webp</c> or <c>image/svg+xml</c>.</summary>
    public string MediaType { get; }

    /// <summary>Side of the square logo area as a fraction of the symbol width.</summary>
    public double Size { get; }

    internal byte[] ImageArray => _image;

    private static string? DetectMediaType(byte[] b)
    {
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G') return "image/png";
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
        if (b.Length >= 6 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F' && b[3] == '8') return "image/gif";
        if (b.Length >= 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F'
            && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P') return "image/webp";
        return LooksLikeSvg(b) ? "image/svg+xml" : null;
    }

    // XML text (optionally after a UTF-8 BOM, whitespace, a declaration or comments) with an <svg> root.
    private static bool LooksLikeSvg(byte[] b)
    {
        var start = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
        while (start < b.Length && b[start] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n') start++;
        if (start >= b.Length || b[start] != '<') return false;

        var head = System.Text.Encoding.UTF8.GetString(b, start, Math.Min(b.Length - start, 1024));
        return head.IndexOf("<svg", StringComparison.Ordinal) >= 0;
    }
}
