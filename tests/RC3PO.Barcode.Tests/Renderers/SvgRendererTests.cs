using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Renderers;

namespace RC3PO.Barcode.Tests.Renderers;

public class SvgRendererTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private readonly SvgRenderer _renderer = new();
    private readonly BarcodeSymbol _ean = new Ean13Encoder().Encode("590123412345");

    [Fact]
    public void Render_SizesCanvasFromModulesQuietZoneBarHeightAndText()
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, BarHeight = 50, FontSize = 9 };

        var root = Parse(_renderer.Render(_ean, options));

        // width: 95 + 2*11 = 117 modules; height: 50 bars + 1 gap + 9 text = 60 modules
        Assert.Equal("0 0 117 60", (string?)root.Attribute("viewBox"));
        Assert.Equal("234", (string?)root.Attribute("width"));
        Assert.Equal("120", (string?)root.Attribute("height"));
    }

    [Fact]
    public void Render_PathCoversExactlyTheDarkModules()
    {
        var options = new BarcodeOptions { QuietZone = 11, BarHeight = 50, ShowText = false };

        var root = Parse(_renderer.Render(_ean, options));
        var d = (string)root.Element(Svg + "path")!.Attribute("d")!;

        var covered = new bool[_ean.Matrix.Width];
        var penX = 0;
        foreach (Match m in Regex.Matches(d, @"([Mm])(-?\d+),?(-?\d+)h(\d+)v50h-\4z"))
        {
            penX = m.Groups[1].Value == "M" ? int.Parse(m.Groups[2].Value) : penX + int.Parse(m.Groups[2].Value);
            var x = penX - 11;
            var w = int.Parse(m.Groups[4].Value);
            for (var i = x; i < x + w; i++)
            {
                Assert.False(covered[i], $"module {i} drawn twice");
                covered[i] = true;
            }
        }

        for (var x = 0; x < _ean.Matrix.Width; x++)
        {
            Assert.Equal(_ean.Matrix[x, 0], covered[x]);
        }
    }

    [Fact]
    public void Render_MergesAdjacentDarkModulesIntoOneSegment()
    {
        var matrix = new BarcodeMatrix(5, 1, [true, true, true, false, true]);

        var svg = _renderer.Render(new BarcodeSymbol(matrix, null, 0), new BarcodeOptions { QuietZone = 0, BarHeight = 10 });

        Assert.Contains("d=\"M0,0h3v10h-3zm4,0h1v10h-1z\"", svg); // later rectangles move relative to the previous one
    }

    [Fact]
    public void Render_RelativeMovesAddUpToEveryRectangleAbsolutePosition()
    {
        // 30 rows of irregular runs, merged vertically: replaying the relative moves must land on each bar's corner.
        var modules = new bool[8 * 30];
        for (var i = 0; i < modules.Length; i++) modules[i] = (i * 7 + i / 8) % 3 == 0;
        var matrix = new BarcodeMatrix(8, 30, modules);
        var layout = BarcodeLayout.Compute(new BarcodeSymbol(matrix, null, 0), new BarcodeOptions { QuietZone = 3 });
        var d = (string)Parse(_renderer.Render(new BarcodeSymbol(matrix, null, 0), new BarcodeOptions { QuietZone = 3 }))
            .Element(Svg + "path")!.Attribute("d")!;

        var starts = new List<(double X, double Y)>();
        double x = 0, y = 0;
        foreach (Match m in Regex.Matches(d, @"([Mm])(-?[\d.]+),?(-?[\d.]+)h"))
        {
            double dx = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), dy = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            (x, y) = m.Groups[1].Value == "M" ? (dx, dy) : (x + dx, y + dy);
            starts.Add((Math.Round(x, 3), Math.Round(y, 3)));
        }

        Assert.Equal(layout.Bars.Select(b => (Math.Round(b.X, 3), Math.Round(b.Y, 3))).OrderBy(p => p), starts.OrderBy(p => p));
    }

    [Fact]
    public void Render_TwoDimensionalMatrixUsesOneModulePerRow()
    {
        var matrix = new BarcodeMatrix(2, 2, [true, false, false, true]);

        var root = Parse(_renderer.Render(new BarcodeSymbol(matrix, null, 0), new BarcodeOptions { QuietZone = 1, Scale = 1 }));

        Assert.Equal("0 0 4 4", (string?)root.Attribute("viewBox"));
        Assert.Equal("M1,1h1v1h-1zm1,1h1v1h-1z", (string?)root.Element(Svg + "path")!.Attribute("d"));
    }

    [Fact]
    public void Render_WritesUnsegmentedTextCenteredBelowBars()
    {
        var options = new BarcodeOptions { QuietZone = 11, BarHeight = 50, FontSize = 9 };
        var symbol = new BarcodeSymbol(_ean.Matrix, "5901234123457", 11);

        var text = Parse(_renderer.Render(symbol, options)).Element(Svg + "text")!;

        Assert.Equal("5901234123457", text.Value);
        Assert.Equal("58.5", (string?)text.Attribute("x"));
        Assert.Equal("60", (string?)text.Attribute("y"));
        Assert.Equal("middle", (string?)text.Attribute("text-anchor"));
    }

    [Fact]
    public void Render_PlacesGs1SegmentsUnderEachHalfAndFirstDigitInQuietZone()
    {
        var options = new BarcodeOptions { QuietZone = 11, BarHeight = 50, FontSize = 9 };

        var texts = Parse(_renderer.Render(_ean, options)).Elements(Svg + "text").ToList();

        Assert.Equal(["5", "901234", "123457"], texts.Select(t => t.Value));
        Assert.Equal(["6.5", "35", "82"], texts.Select(t => (string)t.Attribute("x")!));
    }

    [Fact]
    public void Render_ExtendsGuardBarsIntoTextBand()
    {
        var options = new BarcodeOptions { QuietZone = 11, BarHeight = 50, FontSize = 9 };

        var d = (string)Parse(_renderer.Render(_ean, options)).Element(Svg + "path")!.Attribute("d")!;

        Assert.StartsWith("M11,0h1v55.5h-1z", d); // left guard: 50 + gap 1 + half the font
        Assert.Contains("v50h", d);               // data bars keep the normal height
    }

    [Fact]
    public void Render_WidensMarginWhenTextFallsOutsideQuietZone()
    {
        var options = new BarcodeOptions { QuietZone = 0, BarHeight = 50, FontSize = 9 };

        var root = Parse(_renderer.Render(_ean, options));

        Assert.Equal("0 0 103 60", (string?)root.Attribute("viewBox")); // 8 (first digit) + 95 + 0
    }

    [Fact]
    public void Render_OmitsTextWhenDisabled()
    {
        var options = new BarcodeOptions { QuietZone = 11, BarHeight = 50, ShowText = false };

        var root = Parse(_renderer.Render(_ean, options));

        Assert.Null(root.Element(Svg + "text"));
        Assert.Equal("0 0 117 50", (string?)root.Attribute("viewBox"));
    }

    [Fact]
    public void Render_EscapesTextForXml()
    {
        var svg = _renderer.Render(new BarcodeSymbol(_ean.Matrix, "<a&\"b\">", 0), new BarcodeOptions());

        Assert.Equal("<a&\"b\">", Parse(svg).Element(Svg + "text")!.Value);
    }

    [Fact]
    public void Render_DropsControlCharactersThatXmlCannotHold()
    {
        var svg = _renderer.Render(new BarcodeSymbol(_ean.Matrix, "AB\u0001\u001DCD", 0), new BarcodeOptions());

        Assert.Equal("ABCD", Parse(svg).Element(Svg + "text")!.Value);
    }

    [Fact]
    public void Render_UsesInvariantNumberFormatRegardlessOfCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pt-BR");
        try
        {
            var root = Parse(_renderer.Render(_ean, new BarcodeOptions { Scale = 1.5, QuietZone = 11, BarHeight = 50, ShowText = false }));

            Assert.Equal("175.5", (string?)root.Attribute("width"));
            Assert.Equal("75", (string?)root.Attribute("height"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Render_AppliesColors()
    {
        var options = new BarcodeOptions
        {
            Foreground = new BarcodeColor(0x12, 0x34, 0x56),
            Background = new BarcodeColor(0xFF, 0xEE, 0xDD),
        };

        var root = Parse(_renderer.Render(_ean, options));

        Assert.Equal("#FFEEDD", (string?)root.Element(Svg + "rect")!.Attribute("fill"));
        Assert.Equal("#123456", (string?)root.Element(Svg + "path")!.Attribute("fill"));
        Assert.Equal("#123456", (string?)root.Element(Svg + "text")!.Attribute("fill"));
    }

    [Fact]
    public void Render_TransparentBackgroundDrawsNoRect()
    {
        var root = Parse(_renderer.Render(_ean, new BarcodeOptions { Background = BarcodeColor.Transparent }));

        Assert.Null(root.Element(Svg + "rect"));
    }

    [Fact]
    public void Render_SemiTransparentForegroundSetsOpacity()
    {
        var options = new BarcodeOptions { Foreground = new BarcodeColor(0, 0, 0, 128) };

        var path = Parse(_renderer.Render(_ean, options)).Element(Svg + "path")!;

        Assert.Equal("0.502", (string?)path.Attribute("fill-opacity"));
    }

    [Theory]
    [InlineData(BarcodeRotation.Clockwise90, "0 0 60 117", "rotate(90 0 6.5)")]
    [InlineData(BarcodeRotation.UpsideDown, "0 0 117 60", "rotate(180 110.5 0)")]
    [InlineData(BarcodeRotation.Clockwise270, "0 0 60 117", "rotate(270 60 110.5)")]
    public void Render_RotationTurnsCanvasAndText(BarcodeRotation rotation, string viewBox, string firstTransform)
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, BarHeight = 50, FontSize = 9, Rotation = rotation };

        var root = Parse(_renderer.Render(_ean, options));

        Assert.Equal(viewBox, (string?)root.Attribute("viewBox"));
        var texts = root.Elements(Svg + "text").ToList();
        Assert.Equal(firstTransform, (string?)texts[0].Attribute("transform"));
        Assert.All(texts, t => Assert.Equal((string?)t.Attribute("x") + "," + (string?)t.Attribute("y"),
            Regex.Match((string)t.Attribute("transform")!, @"rotate\(\d+ ([\d.]+) ([\d.]+)\)").Result("$1,$2")));
    }

    [Fact]
    public void Render_UnrotatedTextHasNoTransform()
    {
        Assert.DoesNotContain("transform", _renderer.Render(_ean, new BarcodeOptions()));
    }

    [Fact]
    public void Render_RotatesLogoAroundItsCenter()
    {
        var logo = new BarcodeLogo([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A], 0.25);
        var qr = new RC3PO.Barcode.Encoders.TwoDimensional.QrCodeEncoder(RC3PO.Barcode.Encoders.TwoDimensional.QrErrorCorrectionLevel.H).Encode("https://example.com");
        var options = new BarcodeOptions { Logo = logo, Rotation = BarcodeRotation.Clockwise90 };

        var image = Parse(_renderer.Render(qr, options)).Element(Svg + "image")!;

        var center = double.Parse((string)image.Attribute("x")!, CultureInfo.InvariantCulture)
                     + double.Parse((string)image.Attribute("width")!, CultureInfo.InvariantCulture) / 2;
        var c = center.ToString(CultureInfo.InvariantCulture);
        Assert.Equal($"rotate(90 {c} {c})", (string?)image.Attribute("transform"));
    }

    [Fact]
    public void Render_WritesFontFamilyXmlEscaped()
    {
        var options = new BarcodeOptions { FontFamily = "\"Fira <Code>\" & co, monospace" };

        var text = Parse(_renderer.Render(_ean, options)).Element(Svg + "text")!;

        Assert.Equal("\"Fira <Code>\" & co, monospace", (string?)text.Attribute("font-family"));
    }

    [Fact]
    public void Render_MarginGrowsCanvasAndShiftsBars()
    {
        var matrix = new BarcodeMatrix(2, 1, [true, false]);
        var options = new BarcodeOptions { QuietZone = 1, BarHeight = 10, Scale = 2, Margin = 3 };

        var root = Parse(_renderer.Render(new BarcodeSymbol(matrix, null, 0), options));

        Assert.Equal("0 0 10 16", (string?)root.Attribute("viewBox")); // (3 + 1 + 2 + 1 + 3) x (3 + 10 + 3)
        Assert.Equal("20", (string?)root.Attribute("width"));
        Assert.Equal("32", (string?)root.Attribute("height"));
        Assert.Equal("M4,3h1v10h-1z", (string?)root.Element(Svg + "path")!.Attribute("d"));
    }

    private static XElement Parse(string svg) => XDocument.Parse(svg).Root!;
}
