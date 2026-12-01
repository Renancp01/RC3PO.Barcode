namespace RC3PO.Barcode.Renderers;

/// <summary>
/// The three base-14 PostScript/PDF fonts the PDF and EPS outputs can name without embedding anything, and their
/// advance widths (Adobe AFM metrics, WinAnsiEncoding) for centering text.
/// </summary>
internal sealed class StandardFont
{
    public static readonly StandardFont Courier = new("Courier", null);

    // Advance widths per 1000 em for ' '..'~'.
    public static readonly StandardFont Helvetica = new("Helvetica",
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,
    ]);

    public static readonly StandardFont TimesRoman = new("Times-Roman",
    [
        250, 333, 408, 500, 500, 833, 778, 180, 333, 333, 500, 564, 250, 333, 250, 278,
        500, 500, 500, 500, 500, 500, 500, 500, 500, 500, 278, 278, 564, 564, 564, 444,
        921, 722, 667, 667, 722, 611, 556, 722, 722, 333, 389, 722, 611, 889, 722, 722,
        556, 722, 667, 556, 611, 722, 722, 944, 722, 722, 611, 333, 278, 333, 469, 500,
        333, 444, 500, 444, 500, 444, 333, 500, 500, 278, 278, 500, 278, 778, 500, 500,
        500, 500, 333, 389, 278, 500, 500, 722, 500, 500, 444, 480, 200, 480, 541,
    ]);

    private readonly short[]? _widths; // null: monospaced at 600

    private StandardFont(string name, short[]? widths)
    {
        Name = name;
        _widths = widths;
    }

    /// <summary>PostScript name, e.g. <c>Helvetica</c>.</summary>
    public string Name { get; }

    /// <summary>
    /// Maps any family name: "sans", "arial" or "helvetica" to Helvetica, "serif" or "times" to Times-Roman,
    /// everything else (including "monospace") to Courier.
    /// </summary>
    public static StandardFont For(string family)
    {
        if (Contains(family, "sans") || Contains(family, "arial") || Contains(family, "helvetica")) return Helvetica;
        return Contains(family, "serif") || Contains(family, "times") ? TimesRoman : Courier;
    }

    /// <summary>Width in em of <paramref name="text"/> as the renderers write it (see <see cref="RenderFormat.ToPrintableAscii"/>).</summary>
    public double Measure(string text)
    {
        var units = 0;
        foreach (var c in text)
        {
            var ch = RenderFormat.ToPrintableAscii(c);
            if (ch != '\0') units += _widths?[ch - ' '] ?? 600;
        }

        return units / 1000.0;
    }

    private static bool Contains(string family, string name) => family.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0;
}
