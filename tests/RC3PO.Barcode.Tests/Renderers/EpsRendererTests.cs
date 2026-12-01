using System.Text.RegularExpressions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Renderers;

namespace RC3PO.Barcode.Tests.Renderers;

public class EpsRendererTests
{
    private readonly EpsRenderer _renderer = new();
    private readonly BarcodeSymbol _ean = new Ean13Encoder().Encode("590123412345");

    [Fact]
    public void Render_WritesEpsHeaderWithIntegerAndHiResBoundingBox()
    {
        var eps = _renderer.Render(_ean, new BarcodeOptions { Scale = 1.5, QuietZone = 11, BarHeight = 50, FontSize = 9 });

        Assert.StartsWith("%!PS-Adobe-3.0 EPSF-3.0\n", eps);
        Assert.Contains("\n%%BoundingBox: 0 0 176 90\n", eps); // 175.5 rounded up
        Assert.Contains("\n%%HiResBoundingBox: 0 0 175.5 90\n", eps);
        Assert.EndsWith("%%EOF\n", eps);
    }

    [Fact]
    public void Render_FillsOneRectanglePerBarPlusBackground()
    {
        var options = new BarcodeOptions { QuietZone = 11 };
        var bars = BarcodeLayout.Compute(_ean, options).Bars.Count;

        Assert.Equal(bars + 1, Count(_renderer.Render(_ean, options), " rectfill\n"));
        options.Background = BarcodeColor.Transparent;
        Assert.Equal(bars, Count(_renderer.Render(_ean, options), " rectfill\n"));
    }

    [Fact]
    public void Render_FlipsYAxisSoTheFirstRowIsOnTop()
    {
        var matrix = new BarcodeMatrix(2, 2, [true, false, false, true]);

        var eps = _renderer.Render(new BarcodeSymbol(matrix, null, 0), new BarcodeOptions { QuietZone = 0, Scale = 3 });

        Assert.Contains("0 3 3 3 rectfill\n3 0 3 3 rectfill\n", eps);
    }

    [Fact]
    public void Render_CentersCourierTextWithStringwidth()
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, BarHeight = 50, FontSize = 9 };

        var eps = _renderer.Render(new BarcodeSymbol(_ean.Matrix, "59(0)", 11), options);

        Assert.Contains("/Courier findfont 18 scalefont setfont\n", eps);
        Assert.Contains(@"117 0 moveto (59\(0\)) dup stringwidth pop -2 div 0 rmoveto show", eps);
    }

    [Fact]
    public void Render_AppliesColors()
    {
        var options = new BarcodeOptions { Foreground = new BarcodeColor(255, 0, 0), Background = new BarcodeColor(0, 0, 51) };

        var eps = _renderer.Render(_ean, options);

        Assert.Contains("0 0 0.2 setrgbcolor\n", eps);
        Assert.Contains("1 0 0 setrgbcolor\n", eps);
    }

    [Theory]
    [InlineData(BarcodeRotation.Clockwise90, "gsave 0 117 translate -90 rotate 0 0 moveto (59\\(0\\)) dup stringwidth pop -2 div 0 rmoveto show grestore\n")]
    [InlineData(BarcodeRotation.UpsideDown, "gsave 117 120 translate -180 rotate 0 0 moveto (59\\(0\\))")]
    [InlineData(BarcodeRotation.Clockwise270, "gsave 120 117 translate -270 rotate 0 0 moveto (59\\(0\\))")]
    public void Render_RotatesTextAroundItsAnchor(BarcodeRotation rotation, string expected)
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, BarHeight = 50, FontSize = 9, Rotation = rotation };

        var eps = _renderer.Render(new BarcodeSymbol(_ean.Matrix, "59(0)", 11), options);

        Assert.Contains(expected, eps);
        Assert.Contains(rotation == BarcodeRotation.UpsideDown ? "%%BoundingBox: 0 0 234 120\n" : "%%BoundingBox: 0 0 120 234\n", eps);
    }

    [Theory]
    [InlineData("Arial", "Helvetica")]
    [InlineData("serif", "Times-Roman")]
    [InlineData("monospace", "Courier")]
    public void Render_UsesStandardFontForFamily(string family, string font)
    {
        var eps = _renderer.Render(_ean, new BarcodeOptions { FontFamily = family });

        Assert.Contains($"/{font} findfont ", eps);
    }

    private static int Count(string text, string pattern) => Regex.Matches(text, Regex.Escape(pattern)).Count;
}
