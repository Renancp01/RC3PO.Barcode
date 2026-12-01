using System.Text.RegularExpressions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Renderers;

namespace RC3PO.Barcode.Tests.Renderers;

public class ZplRendererTests
{
    private readonly ZplRenderer _renderer = new();
    private readonly BarcodeSymbol _ean = new Ean13Encoder().Encode("590123412345");

    [Fact]
    public void Render_WrapsLabelAndDrawsOneBoxPerBar()
    {
        var options = new BarcodeOptions { QuietZone = 11 };

        var zpl = _renderer.Render(_ean, options);

        Assert.StartsWith("^XA\n", zpl);
        Assert.EndsWith("^XZ\n", zpl);
        Assert.Equal(BarcodeLayout.Compute(_ean, options).Bars.Count, Regex.Matches(zpl, @"\^GB").Count);
    }

    [Fact]
    public void Render_ConvertsModulesToWholeDots()
    {
        var matrix = new BarcodeMatrix(5, 1, [true, true, true, false, true]);
        var options = new BarcodeOptions { QuietZone = 1, BarHeight = 10, Scale = 3, ShowText = false };

        var zpl = _renderer.Render(new BarcodeSymbol(matrix, null, 0), options);

        Assert.Equal("^XA\n^PW21\n^LL30\n^FO3,0^GB9,30,9^FS\n^FO15,0^GB3,30,3^FS\n^XZ\n", zpl);
    }

    [Fact]
    public void Render_RoundsFractionalScaleSoEveryModuleHasTheSameDots()
    {
        var matrix = new BarcodeMatrix(3, 1, [true, false, true]);
        var options = new BarcodeOptions { QuietZone = 0, BarHeight = 1, Scale = 2.4, ShowText = false };

        var zpl = _renderer.Render(new BarcodeSymbol(matrix, null, 0), options);

        Assert.Contains("^FO0,0^GB2,2,2^FS\n^FO4,0^GB2,2,2^FS\n", zpl);
    }

    [Fact]
    public void Render_CentersTextInFieldBlockAboveBaseline()
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, BarHeight = 50, FontSize = 9 };

        var zpl = _renderer.Render(_ean, options);

        // "5" centered on module 6.5 (13 dots): block 26 wide from 0; baseline 120 dots - 18 dots font
        Assert.Contains("^FO0,102^A0N,18,18^FB26,1,0,C^FH^FD5^FS\n", zpl);
        Assert.Contains("^FB140,1,0,C^FH^FD901234^FS\n", zpl);
    }

    // "5" sits on module 6.5 of the unrotated 117 x 60 label, baseline at its bottom edge (2 dots per module).
    [Theory]
    [InlineData(BarcodeRotation.Clockwise90, "^PW120\n^LL234\n", "^FO0,0^A0R,18,18^FB26,1,0,C^FH^FD5^FS\n")]
    [InlineData(BarcodeRotation.UpsideDown, "^PW234\n^LL120\n", "^FO208,0^A0I,18,18^FB26,1,0,C^FH^FD5^FS\n")]
    [InlineData(BarcodeRotation.Clockwise270, "^PW120\n^LL234\n", "^FO102,208^A0B,18,18^FB26,1,0,C^FH^FD5^FS\n")]
    public void Render_RotationTurnsLabelAndFieldOrientation(BarcodeRotation rotation, string size, string field)
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, BarHeight = 50, FontSize = 9, Rotation = rotation };

        var zpl = _renderer.Render(_ean, options);

        Assert.Contains(size, zpl);
        Assert.Contains(field, zpl);
        Assert.Equal(3, Regex.Matches(zpl, @"\^A0" + "NRIB"[(int)rotation / 90]).Count);
    }

    [Fact]
    public void Render_IgnoresFontFamily()
    {
        Assert.Equal(_renderer.Render(_ean, new BarcodeOptions()), _renderer.Render(_ean, new BarcodeOptions { FontFamily = "serif" }));
    }

    [Fact]
    public void Render_EscapesZplControlCharacters()
    {
        var zpl = _renderer.Render(new BarcodeSymbol(_ean.Matrix, "A^B~C_D\\E\u001Dé", 0), new BarcodeOptions());

        Assert.Contains(@"^FDA_5EB_7EC_5FD\\E?^FS", zpl);
    }

    [Fact]
    public void Render_CanOmitLabelSize()
    {
        var zpl = new ZplRenderer(setLabelSize: false).Render(_ean, new BarcodeOptions());

        Assert.DoesNotContain("^PW", zpl);
        Assert.DoesNotContain("^LL", zpl);
    }
}
