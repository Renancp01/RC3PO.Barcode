using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Payloads;

namespace RC3PO.Barcode.Tests;

/// <summary>The README snippets, verbatim, so the docs fail the build when the API drifts.</summary>
public class ReadmeExamplesTests
{
    [Fact]
    public void QuickStart()
    {
        string svg = BarcodeBuilder.Create("590123412345", BarcodeType.Ean13)
            .WithScale(3)
            .ToSvg();

        byte[] png = BarcodeBuilder.Create("https://example.com", BarcodeType.QrCode).ToPng();
        byte[] pdf = BarcodeBuilder.Create("ABC-123", BarcodeType.Code128).ToPdf();
        string zpl = BarcodeBuilder.Create("(01)09501101530003(10)LOT42", BarcodeType.Gs1128).ToZpl();

        Assert.NotEmpty(svg);
        Assert.NotEmpty(png);
        Assert.NotEmpty(pdf);
        Assert.NotEmpty(zpl);
    }

    [Fact]
    public void Options()
    {
        var svg = BarcodeBuilder.Create("590123412345", BarcodeType.Ean13)
            .WithScale(2)
            .WithBarHeight(60)
            .WithQuietZone(11)
            .WithMargin(2)
            .WithRotation(BarcodeRotation.Clockwise90)
            .WithFontFamily("Arial")
            .WithText(false)
            .WithColors(new BarcodeColor(0x1A, 0x1A, 0x1A), BarcodeColor.Transparent)
            .ToSvg();

        Assert.NotEmpty(svg);
    }

    [Fact]
    public void EncoderOptions()
    {
        Assert.NotEmpty(BarcodeBuilder.Create("contact@example.com", new QrCodeEncoder(QrErrorCorrectionLevel.H)).ToPng());
        Assert.NotEmpty(BarcodeBuilder.Create("lower case", new Code39Encoder(extended: true, checkDigit: true)).ToSvg());
        Assert.NotEmpty(BarcodeBuilder.Create("0123456789", new Interleaved2Of5Encoder(checkDigit: false, wideRatio: 2)).ToSvg());
        Assert.NotEmpty(BarcodeBuilder.Create("SN 4711", new DataMatrixEncoder(DataMatrixShape.Rectangle)).ToSvg());
        Assert.NotEmpty(BarcodeBuilder.Create("M1DOE/JOHN EABC123", new Pdf417Encoder(errorCorrectionLevel: 5, columns: 6)).ToSvg());
        Assert.NotEmpty(BarcodeBuilder.Create("TICKET 42", new AztecEncoder(errorCorrectionPercent: 33)).ToSvg());
    }

    [Fact]
    public void BinaryContent()
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        byte[] token = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes("order 42"));
        byte[] png = BarcodeBuilder.Create(token, BarcodeType.QrCode).ToPng();

        Assert.NotEmpty(png);
    }

    [Fact]
    public void Payloads()
    {
        var pix = PixPayload.Static("123e4567-e12b-12d1-a456-426655440000", "Fulano de Tal", "BRASILIA", amount: 10.50m);
        byte[] qr = BarcodeBuilder.Create(pix.ToString(), BarcodeType.QrCode).ToPng();

        var boleto = BoletoPayload.FromDigitableLine("00190.50095 40144.816069 06809.350314 3 37370000000100");
        string svg = BarcodeBuilder.Create(boleto.Barcode, BarcodeType.Interleaved2Of5).ToSvg();

        var wifi = new WifiPayload("Office", "s3cret", WifiAuthentication.Wpa);
        var card = new VCardPayload { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };

        Assert.NotEmpty(qr);
        Assert.NotEmpty(svg);
        Assert.StartsWith("WIFI:", wifi.ToString());
        Assert.StartsWith("BEGIN:VCARD", card.ToString());
    }

    [Fact]
    public void Errors()
    {
        var ex = Assert.Throws<RC3PO.Barcode.Exceptions.InvalidBarcodeException>(
            () => BarcodeBuilder.Create("5901234123458", BarcodeType.Ean13));

        Assert.Equal("EAN-13 check digit should be 7, got 8.", ex.Message);
    }
}
