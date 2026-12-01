using System.Text;
using System.Xml.Linq;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Renderers;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Core;

public class BarcodeLogoTests
{
    private const string Pix =
        "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***63041D3D";

    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";
    private static readonly byte[] Png = BarcodeBuilder.Create("logo", BarcodeType.QrCode).ToPng(); // any valid PNG

    [Theory]
    [InlineData(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A }, "image/png")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [InlineData(new byte[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a' }, "image/gif")]
    [InlineData(new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0, (byte)'W', (byte)'E', (byte)'B', (byte)'P' }, "image/webp")]
    public void Constructor_DetectsBinaryImageFormats(byte[] header, string mediaType)
    {
        Assert.Equal(mediaType, new BarcodeLogo(header, 0.2).MediaType);
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [InlineData("﻿  <?xml version=\"1.0\"?>\n<!-- logo -->\n<svg/>")]
    public void Constructor_DetectsSvg(string svg)
    {
        Assert.Equal("image/svg+xml", new BarcodeLogo(Encoding.UTF8.GetBytes(svg), 0.2).MediaType);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not an image")]
    [InlineData("<html><body/></html>")]
    public void Constructor_RejectsUnknownContent(string content)
    {
        Assert.Throws<ArgumentException>(() => new BarcodeLogo(Encoding.UTF8.GetBytes(content), 0.2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.1)]
    [InlineData(1)]
    [InlineData(double.NaN)]
    public void Constructor_RejectsSizeOutsideZeroToOne(double size)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BarcodeLogo(Png, size));
    }

    [Fact]
    public void Constructor_CopiesTheImage()
    {
        var image = (byte[])Png.Clone();
        var logo = new BarcodeLogo(image, 0.2);

        image[20] ^= 0xFF;

        Assert.Equal(Png, logo.Image.ToArray());
    }

    [Theory]
    [InlineData(QrErrorCorrectionLevel.L, 0.14)]
    [InlineData(QrErrorCorrectionLevel.M, 0.22)]
    [InlineData(QrErrorCorrectionLevel.Q, 0.28)]
    [InlineData(QrErrorCorrectionLevel.H, 0.34)]
    public void QrCode_DeclaresMaxLogoSizePerLevel(QrErrorCorrectionLevel level, double expected)
    {
        Assert.Equal(expected, new QrCodeEncoder(level).Encode("x").MaxLogoSize);
    }

    [Theory]
    [InlineData(BarcodeType.Ean13, "590123412345")]
    [InlineData(BarcodeType.Code128, "ABC")]
    [InlineData(BarcodeType.DataMatrix, "ABC")]
    public void WithLogo_RejectsSymbologiesWithoutLogoSupport(BarcodeType type, string content)
    {
        var builder = BarcodeBuilder.Create(content, type);

        Assert.Throws<InvalidOperationException>(() => builder.WithLogo(Png));
    }

    [Fact]
    public void WithLogo_RejectsLogoLargerThanTheLevelAllows()
    {
        var builder = BarcodeBuilder.Create(Pix, new QrCodeEncoder(QrErrorCorrectionLevel.M));

        var ex = Assert.Throws<InvalidOperationException>(() => builder.WithLogo(Png, 0.3));
        Assert.Contains("0.22", ex.Message);
    }

    [Theory]
    [InlineData(QrErrorCorrectionLevel.L, 0.14)] // L allows less than the 0.25 default
    [InlineData(QrErrorCorrectionLevel.H, 0.25)]
    public void WithLogo_DefaultsToQuarterWidthCappedByTheSymbol(QrErrorCorrectionLevel level, double expected)
    {
        var builder = BarcodeBuilder.Create(Pix, new QrCodeEncoder(level)).WithLogo(Png);

        var width = builder.Matrix.Width;
        var side = (int)(width * expected);
        if ((width - side) % 2 != 0) side--; // the hole keeps the matrix parity to stay centered
        Assert.Equal(side, Layout(builder).LogoArea!.Value.Width);
    }

    [Fact]
    public void Layout_CentersLogoOnWholeModulesAndDrawsNoBarInside()
    {
        var builder = BarcodeBuilder.Create(Pix, new QrCodeEncoder(QrErrorCorrectionLevel.H)).WithLogo(Png, 0.3);
        var layout = Layout(builder);
        var area = layout.LogoArea!.Value;

        Assert.Equal(area.Width, area.Height);
        Assert.Equal(Math.Floor(area.X), area.X);
        Assert.Equal(layout.Width - area.X - area.Width, area.X); // centered horizontally
        Assert.Equal(layout.Height - area.Y - area.Height, area.Y); // and vertically
        Assert.DoesNotContain(layout.Bars, bar =>
            bar.X < area.X + area.Width && bar.X + bar.Width > area.X && bar.Y < area.Y + area.Height && bar.Y + bar.Height > area.Y);
    }

    [Fact]
    public void Layout_WithoutLogoHasNoLogoArea()
    {
        Assert.Null(Layout(BarcodeBuilder.Create(Pix, BarcodeType.QrCode)).LogoArea);
    }

    // The real proof: the image a renderer draws, hole included, still decodes at the largest allowed logo.
    [Theory]
    [InlineData(QrErrorCorrectionLevel.L)]
    [InlineData(QrErrorCorrectionLevel.M)]
    [InlineData(QrErrorCorrectionLevel.Q)]
    [InlineData(QrErrorCorrectionLevel.H)]
    public void LargestAllowedLogo_StillDecodes(QrErrorCorrectionLevel level)
    {
        foreach (var content in new[] { "https://example.com/produto/12345", Pix })
        {
            var symbol = new QrCodeEncoder(level).Encode(content);
            var builder = BarcodeBuilder.Create(content, new QrCodeEncoder(level)).WithLogo(Png, symbol.MaxLogoSize);

            Assert.Equal(content, ZXingDecoder.Decode(Rasterize(Layout(builder)), BarcodeFormat.QR_CODE, quietZone: 0));
        }
    }

    [Fact]
    public void Svg_EmbedsLogoAsDataUriOverTheHole()
    {
        var builder = BarcodeBuilder.Create(Pix, new QrCodeEncoder(QrErrorCorrectionLevel.H)).WithLogo(Png, 0.3);
        var area = Layout(builder).LogoArea!.Value;

        var image = XDocument.Parse(builder.ToSvg()).Root!.Element(Svg + "image")!;

        Assert.Equal("data:image/png;base64," + Convert.ToBase64String(Png), (string?)image.Attribute(XLink + "href"));
        Assert.Equal(area.X.ToString(System.Globalization.CultureInfo.InvariantCulture), (string?)image.Attribute("x"));
        Assert.Equal(area.Width.ToString(System.Globalization.CultureInfo.InvariantCulture), (string?)image.Attribute("width"));
        Assert.Equal("xMidYMid meet", (string?)image.Attribute("preserveAspectRatio"));
    }

    [Fact]
    public void Svg_WithoutLogoHasNoImageNorXlinkNamespace()
    {
        var svg = BarcodeBuilder.Create(Pix, BarcodeType.QrCode).ToSvg();

        Assert.DoesNotContain("<image", svg);
        Assert.DoesNotContain("xlink", svg);
    }

    [Fact]
    public void RenderersWithoutImageSupport_FailInsteadOfDroppingTheLogo()
    {
        var builder = BarcodeBuilder.Create(Pix, new QrCodeEncoder(QrErrorCorrectionLevel.H)).WithLogo(Png);

        Assert.Throws<NotSupportedException>(() => builder.ToPng());
        Assert.Throws<NotSupportedException>(() => builder.ToPdf());
        Assert.Throws<NotSupportedException>(() => builder.ToEps());
        Assert.Throws<NotSupportedException>(() => builder.ToZpl());
        Assert.Throws<NotSupportedException>(() => builder.ToAscii());
    }

    [Fact]
    public void RendererCalledDirectly_StillChecksTheLogoAgainstTheSymbol()
    {
        var symbol = new QrCodeEncoder(QrErrorCorrectionLevel.L).Encode(Pix);
        var options = new BarcodeOptions { Logo = new BarcodeLogo(Png, 0.3) };

        Assert.Throws<InvalidOperationException>(() => new SvgRenderer().Render(symbol, options));
    }

    private static BarcodeLayout Layout(BarcodeBuilder builder)
    {
        BarcodeLayout? layout = null;
        builder.Render(new LayoutCapture(l => layout = l));
        return layout!;
    }

    // Turns the layout's dark rectangles back into modules: exactly what a renderer would paint.
    private static BarcodeMatrix Rasterize(BarcodeLayout layout)
    {
        int width = (int)layout.Width, height = (int)layout.Height;
        var modules = new bool[width * height];
        foreach (var bar in layout.Bars)
        {
            for (var y = (int)bar.Y; y < bar.Y + bar.Height; y++)
            {
                for (var x = (int)bar.X; x < bar.X + bar.Width; x++)
                {
                    modules[y * width + x] = true;
                }
            }
        }

        return new BarcodeMatrix(width, height, modules);
    }

    private sealed class LayoutCapture(Action<BarcodeLayout> capture) : Abstractions.IBarcodeRenderer<bool>
    {
        public bool Render(BarcodeSymbol symbol, BarcodeOptions options)
        {
            capture(BarcodeLayout.Compute(symbol, options));
            return true;
        }
    }
}
