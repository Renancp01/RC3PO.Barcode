using System.Xml.Linq;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Payloads;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests;

/// <summary>The docs/USE-CASES.md snippets, so the examples stay valid (network calls left out).</summary>
public class UseCasesExamplesTests
{
    [Fact]
    public void PixWithEmailKeyAndTxId()
    {
        var pix = PixPayload.Static("contato@loja.com.br", "Loja Exemplo", "SAO PAULO", amount: 49.90m, txId: "PEDIDO1234");
        byte[] qr = BarcodeBuilder.Create(pix.ToString(), BarcodeType.QrCode).WithScale(8).ToPng();

        Assert.NotEmpty(qr);
        Assert.Equal(pix.ToString(), ZXingDecoder.Decode(new QrCodeEncoder().Encode(pix.ToString()).Matrix, BarcodeFormat.QR_CODE, quietZone: 4));
    }

    [Fact]
    public void SsccPalletLabelAsZpl()
    {
        string zpl = BarcodeBuilder.Create("(00)395011010000000019(10)LOT42", BarcodeType.Gs1128)
            .WithScale(3)
            .ToZpl();

        Assert.StartsWith("^XA", zpl);
    }

    [Fact]
    public void QrCodeWithLogo()
    {
        byte[] logo = BarcodeBuilder.Create("logo", BarcodeType.QrCode).ToPng(); // stands in for File.ReadAllBytes("logo.png")
        string svg = BarcodeBuilder.Create("https://example.com", new QrCodeEncoder(QrErrorCorrectionLevel.H))
            .WithLogo(logo, size: 0.3)
            .ToSvg();

        Assert.Contains("<image", svg);
    }

    [Fact]
    public void SignedTicketAsAztec()
    {
        byte[] signedTicket = new byte[] { 0x01, 0x9F, 0x00, 0xFF };
        string svg = BarcodeBuilder.Create(signedTicket, BarcodeType.Aztec).ToSvg();

        Assert.Contains("<path", svg);
    }

    [Fact]
    public void Gs1DataMatrixForMedicineTraceability()
    {
        var content = "0109501101530003" + "21SERIAL0001" + "\u001D" + "17271231" + "10LOT42";
        string svg = BarcodeBuilder.Create(content, new DataMatrixEncoder(gs1: true)).ToSvg();

        Assert.NotNull(XDocument.Parse(svg).Root);
    }
}
