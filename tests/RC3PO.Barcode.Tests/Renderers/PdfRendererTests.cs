using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Renderers;

namespace RC3PO.Barcode.Tests.Renderers;

public class PdfRendererTests
{
    private readonly PdfRenderer _renderer = new();
    private readonly BarcodeSymbol _ean = new Ean13Encoder().Encode("590123412345");

    [Fact]
    public void Render_HasHeaderTrailerAndXrefOffsetsPointingAtObjects()
    {
        var pdf = Render(_ean, new BarcodeOptions());

        Assert.StartsWith("%PDF-1.4\n", pdf);
        Assert.EndsWith("%%EOF\n", pdf);

        var startxref = int.Parse(Regex.Match(pdf, @"startxref\n(\d+)\n%%EOF\n$").Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.Equal("xref\n0 6\n", pdf.Substring(startxref, 9));

        var entries = Regex.Matches(pdf.Substring(startxref), @"(\d{10}) (\d{5}) ([fn]) \n");
        Assert.Equal(6, entries.Count);
        for (var i = 1; i < entries.Count; i++)
        {
            var offset = int.Parse(entries[i].Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.Equal($"{i} 0 obj", pdf.Substring(offset, $"{i} 0 obj".Length));
        }

        Assert.Contains("trailer\n<< /Size 6 /Root 1 0 R >>", pdf);
    }

    [Fact]
    public void Render_StreamLengthMatchesContent()
    {
        var pdf = Render(_ean, new BarcodeOptions());

        var match = Regex.Match(pdf, @"<< /Length (\d+) >>\nstream\n");
        var start = match.Index + match.Length;
        var length = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.Equal(start + length, pdf.IndexOf("endstream", start, StringComparison.Ordinal));
    }

    [Fact]
    public void Render_SizesPageInPointsAndDrawsOneRectanglePerBar()
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, BarHeight = 50, FontSize = 9 };

        var pdf = Render(_ean, options);

        Assert.Contains("/MediaBox [0 0 234 120]", pdf);
        Assert.Contains("0 0 234 120 re f", pdf); // background
        var bars = Regex.Matches(pdf, @"^[\d.]+ [\d.]+ [\d.]+ [\d.]+ re$", RegexOptions.Multiline);
        Assert.Equal(BarcodeLayout.Compute(_ean, options).Bars.Count, bars.Count);
        Assert.StartsWith("22 9 2 111 re", bars[0].Value); // left guard, y flipped: 120 - 55.5 * 2
    }

    [Fact]
    public void Render_CentersTextWithCourierMetrics()
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, BarHeight = 50, FontSize = 9 };

        var pdf = Render(new BarcodeSymbol(_ean.Matrix, "5901234123457", 11), options);

        // 13 chars * 0.6 * 18 pt = 140.4 wide, centered on 58.5 * 2 = 117, baseline at the bottom edge
        Assert.Contains("BT /F1 18 Tf 46.8 0 Td (5901234123457) Tj ET", pdf);
        Assert.Contains("/BaseFont /Courier", pdf);
    }

    [Fact]
    public void Render_EscapesStringDelimitersAndDropsUnsupportedCharacters()
    {
        var pdf = Render(new BarcodeSymbol(_ean.Matrix, "a(b)\\c\u001Dé", 0), new BarcodeOptions());

        Assert.Contains(@"(a\(b\)\\c?) Tj", pdf);
    }

    [Fact]
    public void Render_AppliesColorsAndAlphaThroughExtGState()
    {
        var options = new BarcodeOptions
        {
            Foreground = new BarcodeColor(255, 0, 0, 128),
            Background = new BarcodeColor(0, 0, 255),
        };

        var pdf = Render(_ean, options);

        Assert.Contains("0 0 1 rg", pdf);
        Assert.Contains("/Gf gs\n1 0 0 rg", pdf);
        Assert.Contains("/ExtGState << /Gb << /ca 1 >> /Gf << /ca 0.502 >> >>", pdf);
    }

    [Fact]
    public void Render_OpaqueColorsNeedNoExtGStateAndTransparentBackgroundIsNotPainted()
    {
        Assert.DoesNotContain("ExtGState", Render(_ean, new BarcodeOptions()));
        Assert.DoesNotContain(" re f\n", Render(_ean, new BarcodeOptions { Background = BarcodeColor.Transparent }));
    }

    [Fact]
    public void Render_UsesInvariantNumberFormatRegardlessOfCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pt-BR");
        try
        {
            var pdf = Render(_ean, new BarcodeOptions { Scale = 1.5, QuietZone = 11, BarHeight = 50, ShowText = false });

            Assert.Contains("/MediaBox [0 0 175.5 75]", pdf);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(BarcodeRotation.Clockwise90, "/MediaBox [0 0 120 234]", "0 -1 1 0 0 187.2 Tm")]
    [InlineData(BarcodeRotation.UpsideDown, "/MediaBox [0 0 234 120]", "-1 0 0 -1 187.2 120 Tm")]
    [InlineData(BarcodeRotation.Clockwise270, "/MediaBox [0 0 120 234]", "0 1 -1 0 120 46.8 Tm")]
    public void Render_RotatedTextUsesTextMatrixCenteredOnTheAnchor(BarcodeRotation rotation, string mediaBox, string matrix)
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, BarHeight = 50, FontSize = 9, Rotation = rotation };

        var pdf = Render(new BarcodeSymbol(_ean.Matrix, "5901234123457", 11), options);

        // Half of 13 * 0.6 * 18 pt = 70.2 back from the anchor along the reading direction.
        Assert.Contains(mediaBox, pdf);
        Assert.Contains($"BT /F1 18 Tf {matrix} (5901234123457) Tj ET", pdf);
    }

    [Fact]
    public void Render_RotatedBarsStayOnThePage()
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, Rotation = BarcodeRotation.Clockwise90 };

        var pdf = Render(_ean, options);

        var bars = Regex.Matches(pdf, @"^([\d.]+) ([\d.]+) ([\d.]+) ([\d.]+) re$", RegexOptions.Multiline);
        Assert.Equal(BarcodeLayout.Compute(_ean, options).Bars.Count, bars.Count);
        Assert.All(bars.Cast<Match>(), m =>
        {
            double x = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), w = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            double y = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), h = double.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
            Assert.True(x >= 0 && x + w <= 120 && y >= 0 && y + h <= 234, m.Value);
            Assert.True(w > h, "a quarter turn makes 1D bars horizontal");
        });
    }

    [Theory]
    [InlineData("monospace", "Courier")]
    [InlineData("Courier New", "Courier")]
    [InlineData("Arial", "Helvetica")]
    [InlineData("sans-serif", "Helvetica")]
    [InlineData("Helvetica Neue", "Helvetica")]
    [InlineData("serif", "Times-Roman")]
    [InlineData("Times New Roman", "Times-Roman")]
    [InlineData("Wingdings", "Courier")]
    public void Render_MapsFontFamilyToAStandardFont(string family, string baseFont)
    {
        var pdf = Render(_ean, new BarcodeOptions { FontFamily = family });

        Assert.Contains($"/BaseFont /{baseFont} /Encoding /WinAnsiEncoding", pdf);
    }

    [Theory]
    // AFM widths: Helvetica A 667 + g 556 + ! 278 = 1.501 em; Times-Roman 722 + 500 + 333 = 1.555 em; at 18 pt
    [InlineData("Helvetica", "103.491")]
    [InlineData("Times-Roman", "103.005")]
    [InlineData("Courier", "100.8")]
    public void Render_CentersTextWithTheFontMetrics(string family, string x)
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, BarHeight = 50, FontSize = 9, FontFamily = family };

        var pdf = Render(new BarcodeSymbol(_ean.Matrix, "Ag!", 11), options);

        Assert.Contains($"BT /F1 18 Tf {x} 0 Td (Ag!) Tj ET", pdf);
    }

    private string Render(BarcodeSymbol symbol, BarcodeOptions options)
    {
        var bytes = _renderer.Render(symbol, options);
        foreach (var b in bytes) Assert.True(b < 0x80, "PDF output must be ASCII");
        return Encoding.ASCII.GetString(bytes);
    }
}
