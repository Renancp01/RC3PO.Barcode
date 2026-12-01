namespace RC3PO.Barcode.Core;

/// <summary>
/// A piece of human-readable text centered over a span of modules, in symbol coordinates
/// (0 = first module; negative values fall inside the left quiet zone). Used for the GS1 layout of EAN/UPC.
/// </summary>
public readonly struct TextSegment
{
    /// <summary>Creates a segment of <paramref name="text"/> centered between <paramref name="start"/> and <paramref name="end"/>.</summary>
    /// <param name="text">Text to draw.</param>
    /// <param name="start">Left edge of the span, in modules.</param>
    /// <param name="end">Right edge of the span, in modules.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="end"/> is before <paramref name="start"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <c>null</c>.</exception>
    public TextSegment(string text, double start, double end)
    {
        if (end < start) throw new ArgumentOutOfRangeException(nameof(end), end, "End must not be before start.");
        Text = text ?? throw new ArgumentNullException(nameof(text));
        Start = start;
        End = end;
    }

    /// <summary>Text to draw.</summary>
    public string Text { get; }

    /// <summary>Left edge of the span, in modules.</summary>
    public double Start { get; }

    /// <summary>Right edge of the span, in modules.</summary>
    public double End { get; }
}
