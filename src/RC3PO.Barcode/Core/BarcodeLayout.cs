using System.Buffers;

namespace RC3PO.Barcode.Core;

/// <summary>
/// Renderer-independent geometry of a symbol, in modules: canvas size, dark rectangles and text positions.
/// Every renderer (built-in or from an extension package) draws this, so all outputs share one layout.
/// </summary>
public sealed class BarcodeLayout
{
    /// <summary>Space between the bars and the text band, in modules.</summary>
    public const double TextGap = 1;

    // What VisitBars needs to produce the bars on demand.
    private readonly BarcodeMatrix _matrix;
    private readonly double _left, _top, _rowHeight, _guardHeight;
    private readonly bool[]? _guards;
    private readonly int _holeStart, _holeEnd, _maxRuns;
    private LayoutBar[]? _bars;

    private BarcodeLayout(double width, double height, BarcodeRotation rotation, double fontSize,
        BarcodeMatrix matrix, double left, double top, double rowHeight, double guardHeight, bool[]? guards,
        int holeStart, int holeEnd, int maxRuns)
    {
        var quarterTurn = rotation is BarcodeRotation.Clockwise90 or BarcodeRotation.Clockwise270;
        Width = quarterTurn ? height : width;
        Height = quarterTurn ? width : height;
        Rotation = rotation;
        FontSize = fontSize;
        _matrix = matrix;
        _left = left;
        _top = top;
        _rowHeight = rowHeight;
        _guardHeight = guardHeight;
        _guards = guards;
        _holeStart = holeStart;
        _holeEnd = holeEnd;
        _maxRuns = maxRuns;
    }

    // Canvas size before the turn, derived instead of stored to keep the layout object small.
    private bool QuarterTurn => Rotation is BarcodeRotation.Clockwise90 or BarcodeRotation.Clockwise270;
    private double UnrotatedWidth => QuarterTurn ? Height : Width;
    private double UnrotatedHeight => QuarterTurn ? Width : Height;

    /// <summary>Canvas width in modules, after <see cref="Rotation"/>.</summary>
    public double Width { get; }

    /// <summary>Canvas height in modules, after <see cref="Rotation"/>.</summary>
    public double Height { get; }

    /// <summary>
    /// Already applied to every coordinate here; renderers only need it to turn content they draw inside a box, such
    /// as the logo image (each <see cref="LayoutText"/> carries its own rotation).
    /// </summary>
    public BarcodeRotation Rotation { get; }

    /// <summary>Human-readable text size, in modules.</summary>
    public double FontSize { get; }

    /// <summary>
    /// Dark rectangles: horizontally adjacent dark modules form one bar, and identical bars in consecutive rows of a
    /// 2D symbol are merged into one taller rectangle. Built on first access; the built-in renderers stream the
    /// same bars without building this list.
    /// </summary>
    public IReadOnlyList<LayoutBar> Bars => _bars ??= CollectBars();

    /// <summary>Text items to draw; empty when no text is shown.</summary>
    public IReadOnlyList<LayoutText> Texts { get; private set; } = [];

    /// <summary>
    /// Square where <see cref="BarcodeOptions.Logo"/> is drawn, aligned to whole modules; no bar falls inside it.
    /// <c>null</c> without a logo.
    /// </summary>
    public LayoutBar? LogoArea { get; private set; }

    /// <summary>
    /// 1D: bars of <see cref="BarcodeOptions.BarHeight"/> with the quiet zone left and right, text band below.
    /// 2D: one module per row with the quiet zone on all sides. Segmented text (GS1) widens the margins when
    /// a segment falls outside the quiet zone and extends the guard bars into the text band.
    /// <see cref="BarcodeOptions.Margin"/> surrounds all of it, then <see cref="BarcodeOptions.Rotation"/> turns the canvas.
    /// </summary>
    /// <param name="symbol">Symbol to lay out.</param>
    /// <param name="options">Rendering options; its <see cref="BarcodeOptions.Rotation"/> turns the canvas.</param>
    /// <returns>The computed layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="symbol"/> or <paramref name="options"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException"><see cref="BarcodeOptions.Logo"/> is set but the symbol cannot carry it.</exception>
    public static BarcodeLayout Compute(BarcodeSymbol symbol, BarcodeOptions options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        return Compute(symbol, options, options.Rotation);
    }

    /// <summary>Same as <see cref="Compute(BarcodeSymbol, BarcodeOptions)"/> with the rotation overridden (the ASCII art rotates its own cells).</summary>
    internal static BarcodeLayout Compute(BarcodeSymbol symbol, BarcodeOptions options, BarcodeRotation rotation)
    {
        if (symbol is null) throw new ArgumentNullException(nameof(symbol));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var matrix = symbol.Matrix;
        var oneDimensional = matrix.Height == 1;
        var hasText = options.ShowText && !string.IsNullOrEmpty(symbol.Text);
        var segments = hasText ? symbol.TextSegments : [];

        double left = options.QuietZone, right = options.QuietZone;
        foreach (var segment in segments)
        {
            left = Math.Max(left, -segment.Start);
            right = Math.Max(right, segment.End - matrix.Width);
        }

        var margin = options.Margin;
        left += margin;
        var rowHeight = oneDimensional ? options.BarHeight : 1;
        var top = (oneDimensional ? 0 : options.QuietZone) + margin;
        var width = left + matrix.Width + right + margin;
        var baseline = top + matrix.Height * rowHeight + (oneDimensional ? 0 : options.QuietZone)
                       + (hasText ? TextGap + options.FontSize : 0);
        var height = baseline + margin;

        var guards = oneDimensional && segments.Count > 0 ? GuardColumns(matrix.Width, segments) : null;

        // Logo hole in module coordinates; same parity as the matrix so it sits exactly in the center.
        int holeStart = 0, holeEnd = 0;
        LayoutBar? logoArea = null;
        if (options.Logo is { } logo)
        {
            CheckLogo(symbol, logo);
            var side = (int)(matrix.Width * logo.Size);
            if ((matrix.Width - side) % 2 != 0) side--;
            if (side > 0)
            {
                holeStart = (matrix.Width - side) / 2;
                holeEnd = holeStart + side;
                logoArea = new LayoutBar(left + holeStart, top + holeStart, side, side);
            }
        }
        var guardHeight = rowHeight + TextGap + options.FontSize / 2;

        // Upper bound of runs per row: alternating modules, plus a split at the logo hole and at each guard boundary.
        var maxRuns = matrix.Width / 2 + 2 + 2 * segments.Count;

        var layout = new BarcodeLayout(width, height, rotation, options.FontSize,
            matrix, left, top, rowHeight, guardHeight, guards, holeStart, holeEnd, maxRuns);
        layout.LogoArea = logoArea is { } area ? layout.Rotate(area) : null;

        if (!hasText) return layout;
        if (segments.Count == 0) layout.Texts = [layout.Text(symbol.Text!, width / 2, baseline)];
        else
        {
            var texts = new LayoutText[segments.Count];
            for (var i = 0; i < texts.Length; i++)
            {
                var segment = segments[i];
                texts[i] = layout.Text(segment.Text, left + (segment.Start + segment.End) / 2, baseline);
            }

            layout.Texts = texts;
        }

        return layout;
    }

    // Anchor turned with the canvas; the text turns by the same angle around it.
    private LayoutText Text(string text, double x, double y) => Rotation switch
    {
        BarcodeRotation.Clockwise90 => new LayoutText(text, UnrotatedHeight - y, x, Rotation),
        BarcodeRotation.UpsideDown => new LayoutText(text, UnrotatedWidth - x, UnrotatedHeight - y, Rotation),
        BarcodeRotation.Clockwise270 => new LayoutText(text, y, UnrotatedWidth - x, Rotation),
        _ => new LayoutText(text, x, y),
    };

    // Quarter turns map rectangles onto rectangles exactly: only corners and sides swap.
    private LayoutBar Rotate(LayoutBar r) => Rotation switch
    {
        BarcodeRotation.Clockwise90 => new LayoutBar(UnrotatedHeight - r.Y - r.Height, r.X, r.Height, r.Width),
        BarcodeRotation.UpsideDown => new LayoutBar(UnrotatedWidth - r.X - r.Width, UnrotatedHeight - r.Y - r.Height, r.Width, r.Height),
        BarcodeRotation.Clockwise270 => new LayoutBar(r.Y, UnrotatedWidth - r.X - r.Width, r.Height, r.Width),
        _ => r,
    };

    /// <summary>
    /// Streams the bars to <paramref name="sink"/> without allocating them: a rectangle is emitted once the row below
    /// no longer continues it. Same bars as <see cref="Bars"/>, possibly in a different order.
    /// </summary>
    internal void VisitBars<TSink>(ref TSink sink) where TSink : struct, IBarSink
    {
        var matrix = _matrix;
        // Two rows of open runs, 4 ints each: start, length, first row, guard.
        var open = ArrayPool<int>.Shared.Rent(_maxRuns * 8);
        try
        {
            int previous = 0, current = _maxRuns * 4, previousCount = 0;
            for (var y = 0; y < matrix.Height; y++)
            {
                var row = matrix.Row(y);
                var holeRow = y >= _holeStart && y < _holeEnd;
                int currentCount = 0, above = 0, x = 0;
                while (x < row.Length)
                {
                    if (!row[x] || (holeRow && x >= _holeStart && x < _holeEnd))
                    {
                        x++;
                        continue;
                    }

                    var start = x;
                    var guard = _guards?[x] ?? false;
                    while (x < row.Length && row[x] && (_guards?[x] ?? false) == guard && !(holeRow && x == _holeStart)) x++;
                    var length = x - start;

                    // Runs above that end before this one are not continued: close them.
                    while (above < previousCount && open[previous + above * 4] < start) Close(ref sink, open, previous + above++ * 4, y);

                    var firstRow = y;
                    if (above < previousCount && open[previous + above * 4] == start)
                    {
                        if (open[previous + above * 4 + 1] == length) firstRow = open[previous + above * 4 + 2]; // continued
                        else Close(ref sink, open, previous + above * 4, y);
                        above++;
                    }

                    var at = current + currentCount++ * 4;
                    open[at] = start;
                    open[at + 1] = length;
                    open[at + 2] = firstRow;
                    open[at + 3] = guard ? 1 : 0;
                }

                while (above < previousCount) Close(ref sink, open, previous + above++ * 4, y);
                (previous, current) = (current, previous);
                previousCount = currentCount;
            }

            for (var i = 0; i < previousCount; i++) Close(ref sink, open, previous + i * 4, matrix.Height);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(open);
        }
    }

    private void Close<TSink>(ref TSink sink, int[] open, int at, int endRow) where TSink : struct, IBarSink
    {
        var firstRow = open[at + 2];
        var height = open[at + 3] != 0 ? _guardHeight : (endRow - firstRow) * _rowHeight;
        var bar = new LayoutBar(_left + open[at], _top + firstRow * _rowHeight, open[at + 1], height);
        sink.Add(Rotation == BarcodeRotation.None ? bar : Rotate(bar));
    }

    private LayoutBar[] CollectBars()
    {
        var sink = new CollectingSink(ArrayPool<LayoutBar>.Shared.Rent(_maxRuns * _matrix.Height));
        try
        {
            VisitBars(ref sink);
            return sink.Buffer.AsSpan(0, sink.Count).ToArray();
        }
        finally
        {
            ArrayPool<LayoutBar>.Shared.Return(sink.Buffer);
        }
    }

    private struct CollectingSink(LayoutBar[] buffer) : IBarSink
    {
        public readonly LayoutBar[] Buffer = buffer;
        public int Count;

        public void Add(LayoutBar bar) => Buffer[Count++] = bar;
    }

    /// <summary>Fails when <paramref name="symbol"/> cannot carry <paramref name="logo"/> and still decode.</summary>
    internal static void CheckLogo(BarcodeSymbol symbol, BarcodeLogo logo)
    {
        if (symbol.MaxLogoSize <= 0)
            throw new InvalidOperationException("This symbology does not support a logo; only QR Code does.");
        if (logo.Size > symbol.MaxLogoSize)
            throw new InvalidOperationException(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Logo size {0:0.##} is above the {1:0.##} of the symbol width this symbol still decodes with. Use a smaller " +
                "logo or a higher error correction level (QrErrorCorrectionLevel.H allows 0.34).", logo.Size, symbol.MaxLogoSize));
    }

    // A column is a guard when its center lies under no text segment.
    private static bool[] GuardColumns(int width, IReadOnlyList<TextSegment> segments)
    {
        var guards = new bool[width];
        for (var x = 0; x < width; x++)
        {
            var center = x + 0.5;
            var covered = false;
            foreach (var segment in segments)
            {
                if (center > segment.Start && center < segment.End)
                {
                    covered = true;
                    break;
                }
            }

            guards[x] = !covered;
        }

        return guards;
    }
}
