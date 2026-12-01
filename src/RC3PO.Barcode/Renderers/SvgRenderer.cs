using System.Text;
using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Renderers;

/// <summary>
/// Vector SVG. One viewBox unit = one module; width/height are multiplied by <see cref="BarcodeOptions.Scale"/>.
/// All bars go into a single path.
/// </summary>
public sealed class SvgRenderer : IBarcodeRenderer<string>
{
    // One builder per thread, reused across calls (the BCL's StringBuilderCache pattern): only the result string is
    // allocated. Builders that grew past this many chars are dropped instead of kept alive.
    private const int MaxCachedChars = 256 * 1024;

    [ThreadStatic]
    private static StringBuilder? t_cached;

    /// <summary>Renders <paramref name="symbol"/> as an SVG document.</summary>
    /// <param name="symbol">The symbol to draw.</param>
    /// <param name="options">Size, colors, text, rotation and logo settings.</param>
    /// <returns>The SVG markup.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="symbol"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A <see cref="BarcodeOptions.Logo"/> is set and the symbol does not support one, or the logo is larger than the symbol allows.</exception>
    public string Render(BarcodeSymbol symbol, BarcodeOptions options)
    {
        var layout = BarcodeLayout.Compute(symbol, options);

        var svg = t_cached ?? new StringBuilder(4096);
        t_cached = null;
        svg.Clear();
        svg.Append(layout.LogoArea is null
                ? "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\""
                : "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"").AppendNumber(layout.Width * options.Scale)
            .Append("\" height=\"").AppendNumber(layout.Height * options.Scale)
            .Append("\" viewBox=\"0 0 ").AppendNumber(layout.Width).Append(' ').AppendNumber(layout.Height)
            .Append("\" shape-rendering=\"crispEdges\">");

        if (options.Background.A != 0)
        {
            svg.Append("<rect width=\"100%\" height=\"100%\"");
            AppendFill(svg, options.Background);
            svg.Append("/>");
        }

        var pathStart = svg.Length;
        svg.Append("<path");
        AppendFill(svg, options.Foreground);
        svg.Append(" d=\"");
        var dataStart = svg.Length;
        var sink = new PathSink(svg);
        layout.VisitBars(ref sink);
        if (svg.Length == dataStart) svg.Length = pathStart; // no dark module: no empty path
        else svg.Append("\"/>");

        if (layout.LogoArea is { } area)
        {
            // xlink:href rather than SVG 2 href: print tools and older renderers still only read the former.
            var logo = options.Logo!;
            svg.Append("<image x=\"").AppendNumber(area.X).Append("\" y=\"").AppendNumber(area.Y)
                .Append("\" width=\"").AppendNumber(area.Width).Append("\" height=\"").AppendNumber(area.Height)
                .Append("\" preserveAspectRatio=\"xMidYMid meet\" xlink:href=\"data:").Append(logo.MediaType)
                .Append(";base64,").Append(Convert.ToBase64String(logo.ImageArray)).Append('"');
            if (layout.Rotation != BarcodeRotation.None)
                AppendRotate(svg, layout.Rotation, area.X + area.Width / 2, area.Y + area.Height / 2);
            svg.Append("/>");
        }

        foreach (var text in layout.Texts)
        {
            svg.Append("<text x=\"").AppendNumber(text.X).Append("\" y=\"").AppendNumber(text.Y)
                .Append("\" font-family=\"");
            AppendEscaped(svg, options.FontFamily);
            svg.Append("\" font-size=\"").AppendNumber(layout.FontSize).Append("\" text-anchor=\"middle\"");
            if (text.Rotation != BarcodeRotation.None) AppendRotate(svg, text.Rotation, text.X, text.Y);
            AppendFill(svg, options.Foreground);
            svg.Append('>');
            AppendEscaped(svg, text.Text);
            svg.Append("</text>");
        }

        var result = svg.Append("</svg>").ToString();
        if (svg.Capacity <= MaxCachedChars) t_cached = svg;
        return result;
    }

    // Each rectangle after the first starts with a relative move from the previous one's corner (where 'z' leaves
    // the pen): smaller numbers, a smaller file. Offsets are taken between positions already rounded to the 3 decimals
    // written, in whole thousandths, so they add up exactly and never drift.
    private struct PathSink(StringBuilder svg) : IBarSink
    {
        private bool _started;
        private long _x, _y;

        public void Add(LayoutBar bar)
        {
            long x = Thousandths(bar.X), y = Thousandths(bar.Y);
            if (_started)
            {
                svg.Append('m').AppendNumber((x - _x) / 1000.0);
                if (y >= _y) svg.Append(','); // a minus sign already separates the numbers
                svg.AppendNumber((y - _y) / 1000.0);
            }
            else
            {
                svg.Append('M').AppendNumber(bar.X).Append(',').AppendNumber(bar.Y);
                _started = true;
            }

            (_x, _y) = (x, y);
            svg.Append('h').AppendNumber(bar.Width).Append('v').AppendNumber(bar.Height)
                .Append("h-").AppendNumber(bar.Width).Append('z');
        }

        private static long Thousandths(double value) => (long)Math.Round(value * 1000, MidpointRounding.AwayFromZero);
    }

    private static void AppendRotate(StringBuilder svg, BarcodeRotation rotation, double x, double y) =>
        svg.Append(" transform=\"rotate(").AppendInteger((int)rotation).Append(' ').AppendNumber(x).Append(' ').AppendNumber(y).Append(")\"");

    private static void AppendFill(StringBuilder svg, BarcodeColor color)
    {
        svg.Append(" fill=\"#");
        AppendHex(svg, color.R);
        AppendHex(svg, color.G);
        AppendHex(svg, color.B);
        svg.Append('"');
        if (color.A != 255)
        {
            svg.Append(" fill-opacity=\"").AppendNumber(color.A / 255.0).Append('"');
        }
    }

    private static void AppendHex(StringBuilder svg, byte value)
    {
        const string digits = "0123456789ABCDEF";
        svg.Append(digits[value >> 4]).Append(digits[value & 0xF]);
    }

    private static void AppendEscaped(StringBuilder svg, string text)
    {
        foreach (var c in text)
        {
            switch (c)
            {
                case '&': svg.Append("&amp;"); break;
                case '<': svg.Append("&lt;"); break;
                case '>': svg.Append("&gt;"); break;
                case '"': svg.Append("&quot;"); break;
                case < ' ': break; // control characters (e.g. GS1 FNC1 as GS) are not valid XML
                default: svg.Append(c); break;
            }
        }
    }
}
