using System.Text;
using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Renderers;

/// <summary>
/// Zebra ZPL II label: every bar is a filled ^GB box, text uses scalable font 0 centered with ^FB.
/// <see cref="BarcodeOptions.Scale"/> is dots per module, rounded to a whole number (minimum 1) so every module
/// is the same number of dots, which scanners need far more than an exact physical size.
/// </summary>
/// <remarks>
/// Thermal printers are monochrome: colors are ignored, bars and text print black on the label stock.
/// Text always uses the printer's font 0 (<see cref="BarcodeOptions.FontFamily"/> is ignored), turned with the field
/// orientation (N, R, I, B).
/// </remarks>
public sealed class ZplRenderer : IBarcodeRenderer<string>
{
    private readonly bool _setLabelSize;

    /// <summary>Creates a ZPL renderer.</summary>
    /// <param name="setLabelSize">
    /// Emit ^PW/^LL sized to the symbol. Disable when the barcode is merged into a larger label format, since the
    /// printer keeps these values for the following labels.
    /// </param>
    public ZplRenderer(bool setLabelSize = true) => _setLabelSize = setLabelSize;

    /// <summary>Renders <paramref name="symbol"/> as a ZPL II label.</summary>
    /// <param name="symbol">The symbol to draw.</param>
    /// <param name="options">Size, colors, text, rotation and logo settings.</param>
    /// <returns>The ZPL commands, from <c>^XA</c> to <c>^XZ</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="symbol"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="options"/> has a <see cref="BarcodeOptions.Logo"/>; this format cannot draw one.</exception>
    public string Render(BarcodeSymbol symbol, BarcodeOptions options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        RenderFormat.RejectLogo(options, "ZPL");
        var layout = BarcodeLayout.Compute(symbol, options);
        var dots = Math.Max(1, RenderFormat.Round(options.Scale));
        var width = RenderFormat.Round(layout.Width * dots);
        var height = RenderFormat.Round(layout.Height * dots);

        var zpl = new StringBuilder(32 + layout.Bars.Count * 30 + layout.Texts.Count * 64);
        zpl.Append("^XA\n");
        if (_setLabelSize) zpl.Append("^PW").AppendInteger(width).Append("\n^LL").AppendInteger(height).Append('\n');

        foreach (var bar in layout.Bars)
        {
            var x = RenderFormat.Round(bar.X * dots);
            var y = RenderFormat.Round(bar.Y * dots);
            var w = RenderFormat.Round((bar.X + bar.Width) * dots) - x;
            var h = RenderFormat.Round((bar.Y + bar.Height) * dots) - y;
            if (w <= 0 || h <= 0) continue;

            // A border as thick as the narrow side fills the box.
            zpl.Append("^FO").AppendInteger(x).Append(',').AppendInteger(y)
                .Append("^GB").AppendInteger(w).Append(',').AppendInteger(h).Append(',').AppendInteger(Math.Min(w, h))
                .Append("^FS\n");
        }

        var fontHeight = Math.Max(1, RenderFormat.Round(layout.FontSize * dots));
        foreach (var text in layout.Texts)
        {
            // Widest block centered on the text, along its reading direction, that still fits on the label; ^FB
            // centers the text inside it. ^FO is the top-left corner of the turned field whatever its orientation.
            double cx = text.X * dots, cy = text.Y * dots;
            var vertical = text.Rotation is BarcodeRotation.Clockwise90 or BarcodeRotation.Clockwise270;
            var block = vertical
                ? Math.Max(1, (int)(2 * Math.Min(cy, height - cy)))
                : Math.Max(1, (int)(2 * Math.Min(cx, width - cx)));
            var (x, y, orientation) = text.Rotation switch
            {
                BarcodeRotation.Clockwise90 => (RenderFormat.Round(cx), RenderFormat.Round(cy - block / 2.0), 'R'),
                BarcodeRotation.UpsideDown => (RenderFormat.Round(cx - block / 2.0), RenderFormat.Round(cy), 'I'),
                BarcodeRotation.Clockwise270 => (RenderFormat.Round(cx) - fontHeight, RenderFormat.Round(cy - block / 2.0), 'B'),
                _ => (RenderFormat.Round(cx - block / 2.0), RenderFormat.Round(cy) - fontHeight, 'N'),
            };

            zpl.Append("^FO").AppendInteger(Math.Max(0, x)).Append(',').AppendInteger(Math.Max(0, y))
                .Append("^A0").Append(orientation).Append(',').AppendInteger(fontHeight).Append(',').AppendInteger(fontHeight)
                .Append("^FB").AppendInteger(block).Append(",1,0,C^FH^FD");
            AppendFieldData(zpl, text.Text);
            zpl.Append("^FS\n");
        }

        return zpl.Append("^XZ\n").ToString();
    }

    // shortcut: printable ASCII only (others become '?'); switch to ^CI28 + UTF-8 hex if non-Latin text is needed.
    private static void AppendFieldData(StringBuilder zpl, string text)
    {
        foreach (var c in text)
        {
            switch (RenderFormat.ToPrintableAscii(c))
            {
                case '\0': break;
                case '^': zpl.Append("_5E"); break; // command prefixes and the ^FH indicator are hex-escaped
                case '~': zpl.Append("_7E"); break;
                case '_': zpl.Append("_5F"); break;
                case '\\': zpl.Append(@"\\"); break; // ^FB reads "\&" as a line break
                case var ch: zpl.Append(ch); break;
            }
        }
    }
}
