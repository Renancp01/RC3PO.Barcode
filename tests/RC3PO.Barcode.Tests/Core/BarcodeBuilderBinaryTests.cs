using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Core;

public class BarcodeBuilderBinaryTests
{
    private static readonly byte[] Data = [0x00, 0xFF, 0x80, 0x41, 0xC3, 0xA9, 0x1D, 0x7F];

    [Theory]
    [InlineData(BarcodeType.QrCode, BarcodeFormat.QR_CODE)]
    [InlineData(BarcodeType.DataMatrix, BarcodeFormat.DATA_MATRIX)]
    public void Create_Binary2D_RoundTrips(BarcodeType type, BarcodeFormat format)
    {
        var builder = BarcodeBuilder.Create(Data, type);

        var result = ZXingDecoder.DecodeResult(builder.Matrix, format, quietZone: 4,
            extraHints: new Dictionary<DecodeHintType, object> { [DecodeHintType.CHARACTER_SET] = "ISO-8859-1" });
        Assert.NotNull(result);
        Assert.Equal(new string(Data.Select(b => (char)b).ToArray()), result.Text);
    }

    [Fact]
    public void Create_Binary1D_Throws()
    {
        Assert.Throws<NotSupportedException>(() => BarcodeBuilder.Create(Data, BarcodeType.Ean13));
    }

    [Fact]
    public void Create_BinaryWithEncoder_UsesItsSettings()
    {
        var builder = BarcodeBuilder.Create(Data, new QrCodeEncoder(QrErrorCorrectionLevel.H));

        var result = ZXingDecoder.DecodeResult(builder.Matrix, BarcodeFormat.QR_CODE, quietZone: 4);
        Assert.NotNull(result);
        Assert.Equal("H", result.ResultMetadata[ResultMetadataType.ERROR_CORRECTION_LEVEL]);
        Assert.Equal(Data, ((IList<byte[]>)result.ResultMetadata[ResultMetadataType.BYTE_SEGMENTS]).Single());
    }

    [Fact]
    public void Create_BinaryEmpty_Throws()
    {
        Assert.Throws<InvalidBarcodeException>(() => BarcodeBuilder.Create(ReadOnlySpan<byte>.Empty, BarcodeType.QrCode));
    }
}
