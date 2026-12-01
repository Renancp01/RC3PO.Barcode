using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;
using System.Xml.Linq;

namespace RC3PO.Barcode.Tests.Core;

public class BarcodeBuilderTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    [Fact]
    public void Create_RejectsInvalidContentImmediately()
    {
        Assert.Throws<InvalidBarcodeException>(() => BarcodeBuilder.Create("123", BarcodeType.Ean13));
    }

    [Fact]
    public void Create_RejectsUnknownType()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BarcodeBuilder.Create("590123412345", (BarcodeType)999));
    }

    // Every enum member must map to an encoder; a new member without a sample here fails the coverage check.
    private static readonly Dictionary<BarcodeType, string> Samples = new()
    {
        [BarcodeType.Ean13] = "590123412345",
        [BarcodeType.Ean8] = "9638507",
        [BarcodeType.UpcA] = "03600029145",
        [BarcodeType.UpcE] = "0425261",
        [BarcodeType.Code128] = "Hello 128",
        [BarcodeType.Gs1128] = "(01)09501101530003(10)ABC123",
        [BarcodeType.Code39] = "CODE-39",
        [BarcodeType.Code93] = "Code 93",
        [BarcodeType.Codabar] = "40156",
        [BarcodeType.Interleaved2Of5] = "12345678",
        [BarcodeType.Itf14] = "1540014128876",
        [BarcodeType.QrCode] = "https://example.com",
        [BarcodeType.DataMatrix] = "DataMatrix 123",
        [BarcodeType.Pdf417] = "PDF417 boarding pass 0123456789",
        [BarcodeType.Aztec] = "Aztec ticket 0123456789",
    };

    [Fact]
    public void Create_MapsEveryBarcodeType()
    {
        foreach (BarcodeType type in Enum.GetValues(typeof(BarcodeType)))
        {
            Assert.True(Samples.TryGetValue(type, out var content), $"No sample for {type}.");
            var svg = BarcodeBuilder.Create(content, type).ToSvg();
            Assert.StartsWith("<svg", svg);
        }
    }

    [Fact]
    public void OutputShortcuts_ProduceEachFormat()
    {
        var builder = BarcodeBuilder.Create("590123412345", BarcodeType.Ean13);

        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], builder.ToPng().Take(4));
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(builder.ToPdf(), 0, 4));
        Assert.StartsWith("%!PS-Adobe", builder.ToEps());
        Assert.StartsWith("^XA", builder.ToZpl());
        Assert.Contains("█", builder.ToAscii());
        Assert.Equal("BM", System.Text.Encoding.ASCII.GetString(builder.ToBmp(), 0, 2));
    }

    [Fact]
    public void WithRotationMarginAndFontFamily_ReachTheRenderers()
    {
        var svg = BarcodeBuilder.Create("590123412345", BarcodeType.Ean13)
            .WithRotation(BarcodeRotation.Clockwise90)
            .WithMargin(2)
            .WithFontFamily("serif")
            .ToSvg();

        var root = XDocument.Parse(svg).Root!;
        Assert.Equal("0 0 64 121", (string?)root.Attribute("viewBox")); // (117 + 4) x (60 + 4), turned
        Assert.Equal("serif", (string?)root.Element(Svg + "text")!.Attribute("font-family"));
        Assert.StartsWith("rotate(90 ", (string?)root.Element(Svg + "text")!.Attribute("transform"));
    }

    [Fact]
    public void WithMargin_Validates()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BarcodeBuilder.Create("590123412345", BarcodeType.Ean13).WithMargin(-1));
    }

    [Fact]
    public void Create_UsesSymbologyQuietZoneAsDefault()
    {
        Assert.Equal(4, BarcodeBuilder.Create("x", BarcodeType.QrCode).Symbol.QuietZone);
        Assert.Equal(10, BarcodeBuilder.Create("x", BarcodeType.Code128).Symbol.QuietZone);
    }

    [Fact]
    public void Ean13_ShowsAllThirteenDigitsIncludingCalculatedCheckDigit()
    {
        var svg = BarcodeBuilder.Create("590123412345", BarcodeType.Ean13).ToSvg();

        Assert.Equal("5901234123457", string.Concat(XDocument.Parse(svg).Root!.Elements(Svg + "text").Select(t => t.Value)));
    }

    [Fact]
    public void Ean13_DefaultsToElevenModuleQuietZone()
    {
        var svg = BarcodeBuilder.Create("590123412345", BarcodeType.Ean13).ToSvg();

        Assert.StartsWith("0 0 117 ", (string?)XDocument.Parse(svg).Root!.Attribute("viewBox"));
    }

    [Fact]
    public void WithMethods_OverrideDefaults()
    {
        var svg = BarcodeBuilder.Create("590123412345", BarcodeType.Ean13)
            .WithQuietZone(0)
            .WithBarHeight(20)
            .WithText(false)
            .WithScale(1)
            .WithColors(new BarcodeColor(255, 0, 0), BarcodeColor.White)
            .ToSvg();

        var root = XDocument.Parse(svg).Root!;
        Assert.Equal("0 0 95 20", (string?)root.Attribute("viewBox"));
        Assert.Null(root.Element(Svg + "text"));
        Assert.Equal("#FF0000", (string?)root.Element(Svg + "path")!.Attribute("fill"));
    }

    [Fact]
    public void Render_PassesMatrixTextAndOptionsToCustomRenderer()
    {
        var renderer = new CapturingRenderer();

        var result = BarcodeBuilder.Create("590123412345", BarcodeType.Ean13).WithScale(3).Render(renderer);

        Assert.Equal("ok", result);
        Assert.Equal(95, renderer.Symbol!.Matrix.Width);
        Assert.Equal("5901234123457", renderer.Symbol.Text);
        Assert.Equal(3, renderer.Options!.Scale);
    }

    [Fact]
    public void Create_AcceptsConfiguredEncoder()
    {
        var builder = BarcodeBuilder.Create("590123412345", new RC3PO.Barcode.Encoders.OneDimensional.Ean13Encoder());

        Assert.Equal("5901234123457", builder.Symbol.Text);
    }

    [Fact]
    public void Create_RejectsNullEncoder()
    {
        Assert.Throws<ArgumentNullException>(() => BarcodeBuilder.Create("590123412345", (IBarcodeEncoder)null!));
    }

    [Fact]
    public void Matrix_ExposesEncodedModules()
    {
        Assert.Equal(95, BarcodeBuilder.Create("590123412345", BarcodeType.Ean13).Matrix.Width);
    }

    private sealed class CapturingRenderer : IBarcodeRenderer<string>
    {
        public BarcodeSymbol? Symbol { get; private set; }
        public BarcodeOptions? Options { get; private set; }

        public string Render(BarcodeSymbol symbol, BarcodeOptions options)
        {
            (Symbol, Options) = (symbol, options);
            return "ok";
        }
    }
}
