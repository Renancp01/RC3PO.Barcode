using System.Globalization;
using RC3PO.Barcode.Exceptions;
using System.Text;
using RC3PO.Barcode.Payloads;
using RC3PO.Barcode.Validation;

namespace RC3PO.Barcode.Tests.Payloads;

public class PixPayloadTests
{
    // Banco Central "Manual de Padrões para Iniciação do Pix", static BR Code example.
    private const string BcbExample =
        "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***63041D3D";

    [Fact]
    public void Static_ReproducesBcbExample()
    {
        var pix = PixPayload.Static("123e4567-e12b-12d1-a456-426655440000", "Fulano de Tal", "BRASILIA");

        Assert.Equal(BcbExample, pix.ToString());
    }

    // Expected strings below had their CRC computed by an independent CRC-16/CCITT-FALSE script.
    [Fact]
    public void Static_WithAmountTxIdAndDescription()
    {
        var pix = PixPayload.Static("fulano@example.com", "João da Silva", "São Paulo", 10.5m, "PEDIDO42", "Pedido 42");

        Assert.Equal(
            "00020126530014br.gov.bcb.pix0118fulano@example.com0209Pedido 42520400005303986540510.505802BR5913Joao da Silva6009Sao Paulo62120508PEDIDO42630410AA",
            pix.ToString());
    }

    [Fact]
    public void Dynamic_UsesLocationAndSingleUse()
    {
        var pix = PixPayload.Dynamic("pix.example.com/qr/v2/9d36b84fc70b478fb95c12729b90ca25", "Fulano de Tal", "BRASILIA", 10m, singleUse: true);

        Assert.Equal(
            "00020101021226760014br.gov.bcb.pix2554pix.example.com/qr/v2/9d36b84fc70b478fb95c12729b90ca25520400005303986540510.005802BR5913Fulano de Tal6008BRASILIA62070503***6304E607",
            pix.ToString());
    }

    // Amounts come in as strings: attributes cannot hold decimals, and a double cast is not exact on .NET 11+.
    [Theory]
    [InlineData("1", "1.00")]
    [InlineData("0.01", "0.01")]
    [InlineData("1234.5", "1234.50")]
    public void Static_FormatsAmountInvariant(string amount, string expected)
    {
        var pix = PixPayload.Static("+5561988887777", "Fulano", "BRASILIA", decimal.Parse(amount, CultureInfo.InvariantCulture));

        Assert.Contains("54" + expected.Length.ToString("00") + expected + "5802BR", pix.ToString());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.005")]
    public void Static_RejectsInvalidAmount(string amount)
    {
        Assert.Throws<InvalidBarcodeException>(() =>
            PixPayload.Static("+5561988887777", "Fulano", "BRASILIA", decimal.Parse(amount, CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("12345678909")] // CPF
    [InlineData("11222333000181")] // CNPJ
    [InlineData("12ABC34501DE35")] // alphanumeric CNPJ (Receita Federal example)
    [InlineData("fulano@example.com")]
    [InlineData("+5561988887777")]
    [InlineData("123e4567-e12b-12d1-a456-426655440000")]
    public void Static_AcceptsValidKeys(string key)
    {
        Assert.Contains(key, PixPayload.Static(key, "Fulano", "BRASILIA").ToString());
    }

    [Theory]
    [InlineData("12345678900")] // CPF bad check digits
    [InlineData("11111111111")] // CPF repeated digits
    [InlineData("11222333000180")] // CNPJ bad check digit
    [InlineData("fulano@")]
    [InlineData("fulano@example")]
    [InlineData("+15551234567")] // not +55
    [InlineData("+556198888")]
    [InlineData("123e4567-e12b-12d1-a456-42665544000z")]
    [InlineData("abc")]
    [InlineData("")]
    public void Static_RejectsInvalidKeys(string key)
    {
        Assert.Throws<InvalidBarcodeException>(() => PixPayload.Static(key, "Fulano", "BRASILIA"));
    }

    [Fact]
    public void Static_RejectsLongNameCityAndTxId()
    {
        const string key = "+5561988887777";
        Assert.Throws<InvalidBarcodeException>(() => PixPayload.Static(key, new string('A', 26), "BRASILIA"));
        Assert.Throws<InvalidBarcodeException>(() => PixPayload.Static(key, "Fulano", new string('A', 16)));
        Assert.Throws<InvalidBarcodeException>(() => PixPayload.Static(key, "Fulano", "BRASILIA", txId: new string('A', 26)));
        Assert.Throws<InvalidBarcodeException>(() => PixPayload.Static(key, "Fulano", "BRASILIA", txId: "PED-1"));
        Assert.Throws<InvalidBarcodeException>(() => PixPayload.Static(key, "Fulano", "BRASILIA", description: new string('A', 70)));
    }

    [Fact]
    public void Static_AcceptsMaxLengths()
    {
        var pix = PixPayload.Static("+5561988887777", new string('A', 25), new string('B', 15), txId: new string('C', 25));

        Assert.Equal(new string('A', 25), pix.MerchantName);
    }

    [Fact]
    public void Static_StripsDiacriticsAndKeepsCase()
    {
        var pix = PixPayload.Static("+5561988887777", "  Açaí do Zé ", "Goiânia");

        Assert.Equal("Acai do Ze", pix.MerchantName);
        Assert.Equal("Goiania", pix.MerchantCity);
    }

    [Fact]
    public void Static_RejectsCharactersWithoutAsciiEquivalent()
    {
        Assert.Throws<InvalidBarcodeException>(() => PixPayload.Static("+5561988887777", "Straße", "BRASILIA"));
    }

    [Fact]
    public void Dynamic_RejectsScheme()
    {
        Assert.Throws<InvalidBarcodeException>(() => PixPayload.Dynamic("https://pix.example.com/qr/1", "Fulano", "BRASILIA"));
    }

    [Fact]
    public void Parse_BcbExample()
    {
        var pix = PixPayload.Parse(BcbExample);

        Assert.Equal("123e4567-e12b-12d1-a456-426655440000", pix.Key);
        Assert.Null(pix.Location);
        Assert.Equal("Fulano de Tal", pix.MerchantName);
        Assert.Equal("BRASILIA", pix.MerchantCity);
        Assert.Null(pix.Amount);
        Assert.Equal("***", pix.TxId);
        Assert.False(pix.SingleUse);
        Assert.Equal(BcbExample, pix.ToString());
    }

    [Fact]
    public void Parse_RoundTripsStaticAndDynamic()
    {
        var original = PixPayload.Static("12345678909", "Fulano", "BRASILIA", 99.9m, "TX1", "Obrigado");
        var parsed = PixPayload.Parse(original.ToString());
        Assert.Equal("12345678909", parsed.Key);
        Assert.Equal(99.9m, parsed.Amount);
        Assert.Equal("TX1", parsed.TxId);
        Assert.Equal("Obrigado", parsed.Description);
        Assert.Equal(original.ToString(), parsed.ToString());

        var dynamic = PixPayload.Parse(PixPayload.Dynamic("pix.example.com/qr/v2/abc", "Fulano", "BRASILIA", singleUse: true).ToString());
        Assert.Null(dynamic.Key);
        Assert.Equal("pix.example.com/qr/v2/abc", dynamic.Location);
        Assert.True(dynamic.SingleUse);
    }

    [Fact]
    public void Parse_DetectsTampering()
    {
        var tampered = BcbExample.Replace("Fulano de Tal", "Fulano de Tav");

        var ex = Assert.Throws<InvalidBarcodeException>(() => PixPayload.Parse(tampered));
        Assert.Contains("CRC", ex.Message);
        Assert.False(PixPayload.TryParse(tampered, out _));
    }

    [Fact]
    public void Parse_AcceptsLowercaseCrc()
    {
        Assert.True(PixPayload.TryParse(BcbExample.Replace("63041D3D", "63041d3d"), out var pix));
        Assert.Equal("BRASILIA", pix.MerchantCity);
    }

    [Theory]
    [InlineData("")]
    [InlineData("000201")]
    [InlineData("00020126")]
    [InlineData("hello")]
    [InlineData(null)]
    public void TryParse_RejectsMalformed(string? payload)
    {
        Assert.False(PixPayload.TryParse(payload, out var result));
        Assert.Null(result);
    }

    [Fact]
    public void Parse_RejectsBadTlvLengthWithValidCrc()
    {
        // Field 59 declares 99 characters; the CRC is recomputed so only the structure is wrong.
        const string body = "000201" + "26580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-426655440000" + "5999Fulano" + "6304";
        var crc = ChecksumCalculator.Crc16Ccitt(Encoding.UTF8.GetBytes(body)).ToString("X4");

        var ex = Assert.Throws<InvalidBarcodeException>(() => PixPayload.Parse(body + crc));
        Assert.Contains("past the end", ex.Message);
    }
}
