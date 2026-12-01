using System.Text;
using ModelContextProtocol.Protocol;
using RC3PO.Barcode.McpServer.Tools;
using RC3PO.Barcode.Payloads;

namespace RC3PO.Barcode.McpServer.Tests;

public class BarcodeMcpToolsTests
{
    private const string BbLine = "00190.50095 40144.816069 06809.350314 3 37370000000100";
    private const string BbBarcode = "00193373700000001000500940144816060680935031";

    [Theory]
    [InlineData("svg", "<svg")]
    [InlineData("eps", "%!PS-Adobe")]
    [InlineData("zpl", "^XA")]
    [InlineData("ascii", "█")]
    public void GenerateBarcode_TextFormats(string format, string marker)
    {
        var result = BarcodeMcpTools.GenerateBarcode("ean13", "590123412345", format);

        Assert.NotEqual(true, result.IsError);
        Assert.Contains(marker, Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
    }

    [Fact]
    public void GenerateBarcode_Png_IsImageContent()
    {
        var result = BarcodeMcpTools.GenerateBarcode("QR_CODE", "https://example.com", "PNG", scale: 4);

        var image = Assert.IsType<ImageContentBlock>(Assert.Single(result.Content));
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], image.DecodedData.Span[..4].ToArray());
    }

    [Fact]
    public void GenerateBarcode_Bmp_IsImageContent()
    {
        var result = BarcodeMcpTools.GenerateBarcode("ean13", "590123412345", "bmp");

        var image = Assert.IsType<ImageContentBlock>(Assert.Single(result.Content));
        Assert.Equal("image/bmp", image.MimeType);
        Assert.Equal("BM", Encoding.ASCII.GetString(image.DecodedData.ToArray(), 0, 2));
    }

    [Fact]
    public void GenerateBarcode_Rotation90SwapsWidthAndHeight()
    {
        var upright = Text(BarcodeMcpTools.GenerateBarcode("code128", "ABC", "svg", scale: 1));
        var rotated = Text(BarcodeMcpTools.GenerateBarcode("code128", "ABC", "svg", scale: 1, rotation: 90));

        var a = System.Xml.Linq.XDocument.Parse(upright).Root!;
        var b = System.Xml.Linq.XDocument.Parse(rotated).Root!;
        Assert.Equal((string?)a.Attribute("width"), (string?)b.Attribute("height"));
        Assert.Equal((string?)a.Attribute("height"), (string?)b.Attribute("width"));
    }

    [Fact]
    public void GenerateBarcode_InvalidRotation_ReturnsError()
    {
        var result = BarcodeMcpTools.GenerateBarcode("code128", "ABC", "svg", rotation: 45);

        Assert.True(result.IsError);
        Assert.Contains("0, 90, 180 or 270", Text(result));
    }

    [Theory]
    [InlineData("pdf417")]
    [InlineData("aztec")]
    public void GenerateBarcode_NewTwoDimensionalTypes(string type)
    {
        Assert.NotEqual(true, BarcodeMcpTools.GenerateBarcode(type, "RC3PO ticket 42", "png").IsError);
    }

    [Fact]
    public void GenerateBarcode_Pdf_IsEmbeddedBlob()
    {
        var result = BarcodeMcpTools.GenerateBarcode("DataMatrix", "RC3PO", "pdf");

        var resource = Assert.IsType<BlobResourceContents>(Assert.IsType<EmbeddedResourceBlock>(Assert.Single(result.Content)).Resource);
        Assert.Equal("application/pdf", resource.MimeType);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(resource.DecodedData.Span[..5].ToArray()));
    }

    [Fact]
    public void GenerateBarcode_AppliesOptions()
    {
        var withText = Text(BarcodeMcpTools.GenerateBarcode("code128", "ABC", "svg"));
        var noText = Text(BarcodeMcpTools.GenerateBarcode("code128", "ABC", "svg", scale: 3, barHeight: 20, quietZone: 0, showText: false));

        Assert.Contains("ABC", withText);
        Assert.DoesNotContain("ABC</text>", noText);
        Assert.NotEqual(withText, noText);
    }

    [Theory]
    [InlineData("nope", "123", "svg", "Unknown barcode type")]
    [InlineData("3", "123", "svg", "Unknown barcode type")]
    [InlineData("ean13", "123", "svg", "")]
    [InlineData("ean13", "590123412345", "gif", "Unknown format")]
    public void GenerateBarcode_InvalidInput_ReturnsError(string type, string content, string format, string message)
    {
        var result = BarcodeMcpTools.GenerateBarcode(type, content, format);

        Assert.True(result.IsError);
        Assert.Contains(message, Text(result));
    }

    [Theory]
    [InlineData(51d, null, null)]
    [InlineData(0d, null, null)]
    [InlineData(double.NaN, null, null)]
    [InlineData(null, 1001d, null)]
    [InlineData(null, null, 101)]
    [InlineData(null, null, -1)]
    public void GenerateBarcode_OutOfRangeSizes_ReturnError(double? scale, double? barHeight, int? quietZone)
    {
        Assert.True(BarcodeMcpTools.GenerateBarcode("ean13", "590123412345", "png", scale, barHeight, quietZone).IsError);
    }

    [Fact]
    public void GenerateBarcode_HugeCanvas_ReturnsError()
    {
        var result = BarcodeMcpTools.GenerateBarcode("code128", new string('A', 500), "png", scale: 50, barHeight: 1000);

        Assert.True(result.IsError);
        Assert.Contains("limit", Text(result));
    }

    [Fact]
    public void ValidateBarcode_Valid_ReturnsNormalizedTextAndSize()
    {
        var result = BarcodeMcpTools.ValidateBarcode("EAN-13", "590123412345");

        Assert.Equal(new BarcodeValidation(true, NormalizedText: "5901234123457", QuietZone: 11, Width: 95, Height: 1), result);
    }

    [Theory]
    [InlineData("ean13", "5901234123458")]
    [InlineData("upca", "ABC")]
    [InlineData("unknown", "1")]
    [InlineData("boleto", "123")]
    public void ValidateBarcode_Invalid_DoesNotThrow(string type, string content)
    {
        var result = BarcodeMcpTools.ValidateBarcode(type, content);

        Assert.False(result.Valid);
        Assert.False(string.IsNullOrEmpty(result.Error));
    }

    [Theory]
    [InlineData(BbLine)]
    [InlineData(BbBarcode)]
    public void ValidateBarcode_Boleto_ParsesLineOrBarcode(string content)
    {
        var result = BarcodeMcpTools.ValidateBarcode("boleto", content);

        Assert.True(result.Valid);
        Assert.NotNull(result.Boleto);
        Assert.Equal(BbBarcode, result.Boleto.Barcode);
        Assert.Equal(BbLine, result.Boleto.DigitableLine);
        Assert.Equal("001", result.Boleto.BankCode);
        Assert.Equal(1.00m, result.Boleto.Amount);
        Assert.Equal(BbBarcode, result.NormalizedText);
    }

    [Fact]
    public void GeneratePix_ReturnsPayloadAndPng()
    {
        var result = BarcodeMcpTools.GeneratePix("fulano@example.com", "João da Silva", "São Paulo", 10.5m, "PEDIDO42", "Pedido 42");

        Assert.NotEqual(true, result.IsError);
        Assert.Equal(2, result.Content.Count);
        var payload = Assert.IsType<TextContentBlock>(result.Content[0]).Text;
        var pix = PixPayload.Parse(payload);
        Assert.Equal("fulano@example.com", pix.Key);
        Assert.Equal(10.5m, pix.Amount);
        Assert.Equal("image/png", Assert.IsType<ImageContentBlock>(result.Content[1]).MimeType);
    }

    [Fact]
    public void GeneratePix_Svg()
    {
        var result = BarcodeMcpTools.GeneratePix("+5561988887777", "Fulano", "BRASILIA", format: "svg");

        Assert.Contains("<svg", Assert.IsType<TextContentBlock>(result.Content[1]).Text);
    }

    [Theory]
    [InlineData("+5561988887777", "Fulano", "BRASILIA", "PED-1", "png")]
    [InlineData("not a key", "Fulano", "BRASILIA", null, "png")]
    [InlineData("+5561988887777", "Fulano", "BRASILIA", null, "gif")]
    public void GeneratePix_Invalid_ReturnsError(string key, string name, string city, string? txid, string format)
    {
        var result = BarcodeMcpTools.GeneratePix(key, name, city, txid: txid, format: format);

        Assert.True(result.IsError);
        Assert.Single(result.Content);
    }

    private static string Text(CallToolResult result) => Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
}
