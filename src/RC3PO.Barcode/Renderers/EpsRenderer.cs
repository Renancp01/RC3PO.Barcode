using System.Text;
using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Renderers;

/// <summary>
/// Encapsulated PostScript (EPSF-3.0, LanguageLevel 2) in points (<see cref="BarcodeOptions.Scale"/> per module).
/// Bars use rectfill, text uses a standard font (Courier, Helvetica or Times-Roman, picked from
/// <see cref="BarcodeOptions.FontFamily"/>) centered with stringwidth.
/// </summary>
/// <remarks>
/// PostScript has no transparency: a background with alpha 0 is simply not painted, any other alpha is ignored.
/// </remarks>
public sealed class EpsRenderer : IBarcodeRenderer<string>
{
    /// <summary>Renders <paramref name="symbol"/> as an EPS document.</summary>
    /// <param name="symbol">The symbol to draw.</param>
    /// <param name="options">Size, colors, text, rotation and logo settings.</param>
    /// <returns>The EPS source text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="symbol"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="options"/> has a <see cref="BarcodeOptions.Logo"/>; this format cannot draw one.</exception>
    public string Render(BarcodeSymbol symbol, BarcodeOptions options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        RenderFormat.RejectLogo(options, "EPS");
        var layout = BarcodeLayout.Compute(symbol, options);
        var scale = options.Scale;
        var width = layout.Width * scale;
        var height = layout.Height * scale;

        var eps = new StringBuilder(320 + layout.Bars.Count * 36 + layout.Texts.Count * 80);
        eps.Append("%!PS-Adobe-3.0 EPSF-3.0\n%%BoundingBox: 0 0 ")
            .AppendInteger((long)Math.Ceiling(width)).Append(' ').AppendInteger((long)Math.Ceiling(height))
            .Append("\n%%HiResBoundingBox: 0 0 ").AppendNumber(width).Append(' ').AppendNumber(height)
            .Append("\n%%Creator: RC3PO.Barcode\n%%LanguageLevel: 2\n%%Pages: 1\n%%EndComments\n");

        if (options.Background.A != 0)
        {
            AppendColor(eps, options.Background);
            eps.Append("0 0 ").AppendNumber(width).Append(' ').AppendNumber(height).Append(" rectfill\n");
        }

        AppendColor(eps, options.Foreground);
        foreach (var bar in layout.Bars)
        {
            // PostScript y grows upwards from the bottom-left corner.
            eps.AppendNumber(bar.X * scale).Append(' ').AppendNumber(height - (bar.Y + bar.Height) * scale).Append(' ')
                .AppendNumber(bar.Width * scale).Append(' ').AppendNumber(bar.Height * scale).Append(" rectfill\n");
        }

        if (layout.Texts.Count > 0)
        {
            eps.Append('/').Append(StandardFont.For(options.FontFamily).Name).Append(" findfont ")
                .AppendNumber(layout.FontSize * scale).Append(" scalefont setfont\n");
            foreach (var text in layout.Texts)
            {
                double x = text.X * scale, y = height - text.Y * scale;
                if (text.Rotation == BarcodeRotation.None) eps.AppendNumber(x).Append(' ').AppendNumber(y).Append(" moveto (");
                else
                {
                    // rotate turns counterclockwise in PostScript's y-up space.
                    eps.Append("gsave ").AppendNumber(x).Append(' ').AppendNumber(y).Append(" translate ")
                        .AppendInteger(-(int)text.Rotation).Append(" rotate 0 0 moveto (");
                }

                AppendPsString(eps, text.Text);
                eps.Append(") dup stringwidth pop -2 div 0 rmoveto show");
                eps.Append(text.Rotation == BarcodeRotation.None ? "\n" : " grestore\n");
            }
        }

        return eps.Append("showpage\n%%EOF\n").ToString();
    }

    private static void AppendColor(StringBuilder eps, BarcodeColor color) =>
        eps.AppendNumber(color.R / 255.0).Append(' ').AppendNumber(color.G / 255.0).Append(' ')
            .AppendNumber(color.B / 255.0).Append(" setrgbcolor\n");

    // shortcut: printable ASCII only (others become '?'): the fonts' StandardEncoding is not Latin-1, re-encode the
    // font to ISOLatin1Encoding if accented text is ever needed.
    private static void AppendPsString(StringBuilder eps, string text)
    {
        foreach (var c in text)
        {
            var ch = RenderFormat.ToPrintableAscii(c);
            if (ch == '\0') continue;
            if (ch is '(' or ')' or '\\') eps.Append('\\');
            eps.Append(ch);
        }
    }
}
