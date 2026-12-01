using System.Text;
using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Renderers;

/// <summary>
/// Single-page vector PDF 1.4 sized to the layout (1 point = 1 unit of <see cref="BarcodeOptions.Scale"/> per module).
/// Bars are filled rectangles, text uses a standard font (Courier, Helvetica or Times-Roman, picked from
/// <see cref="BarcodeOptions.FontFamily"/>; nothing is embedded), alpha goes through ExtGState /ca.
/// </summary>
public sealed class PdfRenderer : IBarcodeRenderer<byte[]>
{
    /// <summary>Renders <paramref name="symbol"/> as a single-page PDF document.</summary>
    /// <param name="symbol">The symbol to draw.</param>
    /// <param name="options">Size, colors, text, rotation and logo settings.</param>
    /// <returns>The bytes of the PDF file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="symbol"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="options"/> has a <see cref="BarcodeOptions.Logo"/>; this format cannot draw one.</exception>
    public byte[] Render(BarcodeSymbol symbol, BarcodeOptions options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        RenderFormat.RejectLogo(options, "PDF");
        var layout = BarcodeLayout.Compute(symbol, options);
        var scale = options.Scale;
        var width = layout.Width * scale;
        var height = layout.Height * scale;
        var background = options.Background;
        var foreground = options.Foreground;

        var content = new StringBuilder(96 + layout.Bars.Count * 32 + layout.Texts.Count * 64);
        if (background.A != 0)
        {
            content.Append("q\n");
            if (background.A != 255) content.Append("/Gb gs\n");
            AppendColor(content, background);
            content.Append("0 0 ").AppendNumber(width).Append(' ').AppendNumber(height).Append(" re f\nQ\n");
        }

        if (foreground.A != 255) content.Append("/Gf gs\n");
        AppendColor(content, foreground);

        if (layout.Bars.Count > 0)
        {
            foreach (var bar in layout.Bars)
            {
                // PDF y grows upwards from the bottom-left corner.
                content.AppendNumber(bar.X * scale).Append(' ').AppendNumber(height - (bar.Y + bar.Height) * scale).Append(' ')
                    .AppendNumber(bar.Width * scale).Append(' ').AppendNumber(bar.Height * scale).Append(" re\n");
            }

            content.Append("f\n");
        }

        var fontSize = layout.FontSize * scale;
        var font = StandardFont.For(options.FontFamily);
        foreach (var text in layout.Texts)
        {
            var half = font.Measure(text.Text) * fontSize / 2;
            double x = text.X * scale, y = height - text.Y * scale;
            content.Append("BT /F1 ").AppendNumber(fontSize).Append(" Tf ");
            switch (text.Rotation)
            {
                // Tm = [reading direction, glyph up, start] turned clockwise on the y-up page; the start sits half the
                // text width before the anchor along the reading direction.
                case BarcodeRotation.Clockwise90:
                    content.Append("0 -1 1 0 ").AppendNumber(x).Append(' ').AppendNumber(y + half).Append(" Tm (");
                    break;
                case BarcodeRotation.UpsideDown:
                    content.Append("-1 0 0 -1 ").AppendNumber(x + half).Append(' ').AppendNumber(y).Append(" Tm (");
                    break;
                case BarcodeRotation.Clockwise270:
                    content.Append("0 1 -1 0 ").AppendNumber(x).Append(' ').AppendNumber(y - half).Append(" Tm (");
                    break;
                default:
                    content.AppendNumber(x - half).Append(' ').AppendNumber(y).Append(" Td (");
                    break;
            }

            AppendPdfString(content, text.Text);
            content.Append(") Tj ET\n");
        }

        // Everything written is ASCII, so StringBuilder positions are byte offsets for the xref table.
        var pdf = new StringBuilder(content.Length + 640);
        Span<int> offsets = stackalloc int[6];
        pdf.Append("%PDF-1.4\n");

        offsets[1] = pdf.Length;
        pdf.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        offsets[2] = pdf.Length;
        pdf.Append("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");

        offsets[3] = pdf.Length;
        pdf.Append("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ").AppendNumber(width).Append(' ').AppendNumber(height)
            .Append("] /Resources << /Font << /F1 5 0 R >>");
        if (background.A != 255 || foreground.A != 255)
        {
            pdf.Append(" /ExtGState << /Gb << /ca ").AppendNumber(background.A / 255.0)
                .Append(" >> /Gf << /ca ").AppendNumber(foreground.A / 255.0).Append(" >> >>");
        }

        pdf.Append(" >> /Contents 4 0 R >>\nendobj\n");

        offsets[4] = pdf.Length;
        pdf.Append("4 0 obj\n<< /Length ").AppendInteger(content.Length).Append(" >>\nstream\n")
            .Append(content).Append("endstream\nendobj\n");

        offsets[5] = pdf.Length;
        pdf.Append("5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /").Append(font.Name)
            .Append(" /Encoding /WinAnsiEncoding >>\nendobj\n");

        var xref = pdf.Length;
        pdf.Append("xref\n0 6\n0000000000 65535 f \n"); // entries must be exactly 20 bytes
        for (var i = 1; i < offsets.Length; i++) pdf.AppendPadded(offsets[i], 10).Append(" 00000 n \n");

        pdf.Append("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n").AppendInteger(xref).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static void AppendColor(StringBuilder content, BarcodeColor color) =>
        content.AppendNumber(color.R / 255.0).Append(' ').AppendNumber(color.G / 255.0).Append(' ')
            .AppendNumber(color.B / 255.0).Append(" rg\n");

    // shortcut: printable ASCII only (others become '?'), because the width tables and the ASCII-only xref
    // offsets rely on it; embed a font and use UTF-16 strings if non-Latin text is ever needed.
    private static void AppendPdfString(StringBuilder content, string text)
    {
        foreach (var c in text)
        {
            var ch = RenderFormat.ToPrintableAscii(c);
            if (ch == '\0') continue;
            if (ch is '(' or ')' or '\\') content.Append('\\');
            content.Append(ch);
        }
    }
}
