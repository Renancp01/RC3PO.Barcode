using System.Text;
using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Renderers;

/// <summary>
/// Unicode block art for terminals, one character column per module, lines joined with '\n' (no trailing newline).
/// 2D: half blocks pack two module rows per line. 1D: full blocks repeated over
/// <see cref="BarcodeOptions.BarHeight"/> / 10 lines (1 to 10), text on the line below.
/// </summary>
/// <remarks>
/// Ignores <see cref="BarcodeOptions.Scale"/>, <see cref="BarcodeOptions.FontSize"/>, <see cref="BarcodeOptions.FontFamily"/>,
/// colors and the guard bar extension. <see cref="BarcodeOptions.Margin"/> adds blank columns, and blank module rows
/// for 2D; 1D lines stand for 10 modules of height, so its vertical margin is <c>Margin / 10</c> lines.
/// <see cref="BarcodeOptions.Rotation"/> turns the character cells: for 90 and 270 degrees each module becomes a line
/// and the text is written vertically, one character per line (top to bottom for 90, bottom to top for 270); 180
/// mirrors the lines, so the text reads reversed above the bars. Custom 2D symbols with text keep it on a line below.
/// Dark modules are drawn as filled glyphs, which scans on light-background terminals; on dark terminals the symbol
/// appears inverted and only scanners that accept reversed codes read it.
/// </remarks>
public sealed class AsciiRenderer : IBarcodeRenderer<string>
{
    private const int MaxBarLines = 10;

    /// <summary>Renders <paramref name="symbol"/> as Unicode block art.</summary>
    /// <param name="symbol">The symbol to draw.</param>
    /// <param name="options">Size, colors, text, rotation and logo settings.</param>
    /// <returns>The art as text, lines joined with <c>\n</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="symbol"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="options"/> has a <see cref="BarcodeOptions.Logo"/>; this format cannot draw one.</exception>
    public string Render(BarcodeSymbol symbol, BarcodeOptions options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        RenderFormat.RejectLogo(options, "ASCII");
        var layout = BarcodeLayout.Compute(symbol, options, BarcodeRotation.None); // the cells are turned below
        var columns = (int)Math.Ceiling(layout.Width);
        var oneDimensional = symbol.Matrix.Height == 1;
        var rows = oneDimensional ? 1 : symbol.Matrix.Height + 2 * (options.QuietZone + options.Margin);

        var dark = new bool[rows * columns];
        foreach (var bar in layout.Bars)
        {
            var x1 = Math.Min(columns, RenderFormat.Round(bar.X + bar.Width));
            var y0 = oneDimensional ? 0 : (int)bar.Y; // 2D bars cover whole module rows (several when merged)
            var y1 = oneDimensional ? 1 : (int)(bar.Y + bar.Height);
            for (var y = y0; y < y1; y++)
            {
                for (var x = RenderFormat.Round(bar.X); x < x1; x++) dark[y * columns + x] = true;
            }
        }

        var text = layout.Texts.Count > 0 ? TextLine(layout, columns) : null;
        return oneDimensional
            ? OneDimensional(dark, columns, text, options)
            : TwoDimensional(dark, rows, columns, text, options.Rotation);
    }

    private static string OneDimensional(bool[] dark, int columns, char[]? text, BarcodeOptions options)
    {
        var barLines = Math.Max(1, Math.Min(MaxBarLines, RenderFormat.Round(options.BarHeight / 10)));
        var margin = RenderFormat.Round(options.Margin / 10.0);
        var rows = 2 * margin + barLines + (text is null ? 0 : 1);

        var cells = new char[rows * columns];
        for (var i = 0; i < cells.Length; i++) cells[i] = ' ';
        for (var line = margin; line < margin + barLines; line++)
        {
            for (var x = 0; x < columns; x++)
            {
                if (dark[x]) cells[line * columns + x] = '█';
            }
        }

        text?.CopyTo(cells, (margin + barLines) * columns);
        cells = Turn(cells, ref rows, ref columns, options.Rotation);

        var art = new StringBuilder((columns + 1) * rows);
        for (var line = 0; line < rows; line++)
        {
            if (line > 0) art.Append('\n');
            art.Append(cells, line * columns, columns);
        }

        return art.ToString();
    }

    private static string TwoDimensional(bool[] dark, int rows, int columns, char[]? text, BarcodeRotation rotation)
    {
        var textColumns = columns;
        dark = Turn(dark, ref rows, ref columns, rotation);

        var art = new StringBuilder((columns + 1) * ((rows + 1) / 2 + 1));
        for (var y = 0; y < rows; y += 2)
        {
            if (y > 0) art.Append('\n');
            for (var x = 0; x < columns; x++)
            {
                var top = dark[y * columns + x];
                var bottom = y + 1 < rows && dark[(y + 1) * columns + x];
                art.Append(top ? bottom ? '█' : '▀' : bottom ? '▄' : ' ');
            }
        }

        if (text is not null) art.Append('\n').Append(text, 0, textColumns);
        return art.ToString();
    }

    private static char[] TextLine(BarcodeLayout layout, int columns)
    {
        var line = new char[columns];
        for (var i = 0; i < columns; i++) line[i] = ' ';
        foreach (var text in layout.Texts)
        {
            var x = RenderFormat.Round(text.X - RenderFormat.CountPrintable(text.Text) / 2.0);
            foreach (var c in text.Text)
            {
                if (c < ' ') continue; // control characters (e.g. GS1 FNC1) would corrupt the terminal
                if ((uint)x < (uint)columns) line[x] = c;
                x++;
            }
        }

        return line;
    }

    // Turns a row-major grid clockwise; quarter turns swap its row and column counts.
    private static T[] Turn<T>(T[] cells, ref int rows, ref int columns, BarcodeRotation rotation)
    {
        if (rotation == BarcodeRotation.None) return cells;

        var turned = new T[cells.Length];
        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < columns; x++)
            {
                var to = rotation switch
                {
                    BarcodeRotation.Clockwise90 => x * rows + (rows - 1 - y),
                    BarcodeRotation.UpsideDown => (rows - 1 - y) * columns + (columns - 1 - x),
                    _ => (columns - 1 - x) * rows + y,
                };
                turned[to] = cells[y * columns + x];
            }
        }

        if (rotation != BarcodeRotation.UpsideDown) (rows, columns) = (columns, rows);
        return turned;
    }
}
