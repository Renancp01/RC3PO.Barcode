using System.Text;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class QrCodeBinaryTests
{
    [Theory]
    [InlineData(QrErrorCorrectionLevel.L)]
    [InlineData(QrErrorCorrectionLevel.M)]
    [InlineData(QrErrorCorrectionLevel.Q)]
    [InlineData(QrErrorCorrectionLevel.H)]
    public void Encode_AllByteValues_RoundTrip(QrErrorCorrectionLevel level)
    {
        var data = new byte[256];
        for (var i = 0; i < data.Length; i++) data[i] = (byte)i;

        AssertRoundTrip(new QrCodeEncoder(level).Encode(data), data, level);
    }

    [Theory]
    [InlineData(QrErrorCorrectionLevel.L, 1)]
    [InlineData(QrErrorCorrectionLevel.L, 100)]
    [InlineData(QrErrorCorrectionLevel.L, 1000)]
    [InlineData(QrErrorCorrectionLevel.M, 37)]
    [InlineData(QrErrorCorrectionLevel.M, 500)]
    [InlineData(QrErrorCorrectionLevel.M, 2000)]
    [InlineData(QrErrorCorrectionLevel.Q, 230)]
    [InlineData(QrErrorCorrectionLevel.Q, 1500)]
    [InlineData(QrErrorCorrectionLevel.H, 64)]
    [InlineData(QrErrorCorrectionLevel.H, 1200)]
    public void Encode_RandomBlob_RoundTrips(QrErrorCorrectionLevel level, int length)
    {
        var data = Random(length, seed: length);

        AssertRoundTrip(new QrCodeEncoder(level).Encode(data), data, level);
    }

    // ISO/IEC 18004 table 7 byte capacities: the exact fit takes the largest version, one more byte is rejected.
    [Theory]
    [InlineData(QrErrorCorrectionLevel.L, 2953)]
    [InlineData(QrErrorCorrectionLevel.M, 2331)]
    [InlineData(QrErrorCorrectionLevel.Q, 1663)]
    [InlineData(QrErrorCorrectionLevel.H, 1273)]
    public void Encode_Version40ByteCapacity(QrErrorCorrectionLevel level, int capacity)
    {
        var encoder = new QrCodeEncoder(level);
        var data = Random(capacity, seed: capacity);

        var symbol = encoder.Encode(data);

        Assert.Equal(177, symbol.Matrix.Width);
        AssertRoundTrip(symbol, data, level);
        var ex = Assert.Throws<InvalidBarcodeException>(() => encoder.Encode(Random(capacity + 1, seed: 1)));
        Assert.Contains($"at most {capacity} bytes, got {capacity + 1}", ex.Message);
    }

    [Theory]
    [InlineData(QrErrorCorrectionLevel.L, 17)]
    [InlineData(QrErrorCorrectionLevel.M, 14)]
    [InlineData(QrErrorCorrectionLevel.Q, 11)]
    [InlineData(QrErrorCorrectionLevel.H, 7)]
    public void Encode_Version1ByteCapacity(QrErrorCorrectionLevel level, int capacity)
    {
        var encoder = new QrCodeEncoder(level);
        var full = Random(capacity, seed: 7);
        var over = Random(capacity + 1, seed: 8);

        Assert.Equal(21, encoder.Encode(full).Matrix.Width);
        Assert.Equal(25, encoder.Encode(over).Matrix.Width);
        AssertRoundTrip(encoder.Encode(full), full, level);
        AssertRoundTrip(encoder.Encode(over), over, level);
    }

    // Valid UTF-8 is still opaque bytes: no ECI, so ZXing reads the byte segment back unchanged.
    [Fact]
    public void Encode_Utf8Bytes_StayRawBytesWithoutEci()
    {
        var data = Encoding.UTF8.GetBytes("Olá, 世界 😀 ação");
        var symbol = new QrCodeEncoder().Encode(data);

        AssertRoundTrip(symbol, data, QrErrorCorrectionLevel.M);
        Assert.False(MatrixEquals(symbol.Matrix, new QrCodeEncoder().Encode("Olá, 世界 😀 ação").Matrix));
    }

    [Fact]
    public void Encode_RespectsMinVersion()
    {
        var data = Random(10, seed: 3);
        var symbol = new QrCodeEncoder(QrErrorCorrectionLevel.M, minVersion: 10).Encode(data);

        Assert.Equal(57, symbol.Matrix.Width);
        AssertRoundTrip(symbol, data, QrErrorCorrectionLevel.M);
    }

    [Fact]
    public void Encode_RejectsEmpty()
    {
        Assert.Throws<InvalidBarcodeException>(() => new QrCodeEncoder().Encode(ReadOnlySpan<byte>.Empty));
    }

    private static byte[] Random(int length, int seed)
    {
        var data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    private static bool MatrixEquals(BarcodeMatrix a, BarcodeMatrix b)
    {
        if (a.Width != b.Width) return false;
        for (var y = 0; y < a.Height; y++)
        {
            if (!a.Row(y).SequenceEqual(b.Row(y))) return false;
        }

        return true;
    }

    internal static string Latin1(byte[] data) => new(data.Select(b => (char)b).ToArray());

    private static void AssertRoundTrip(BarcodeSymbol symbol, byte[] expected, QrErrorCorrectionLevel level)
    {
        var result = ZXingDecoder.DecodeResult(symbol.Matrix, BarcodeFormat.QR_CODE, quietZone: 4,
            extraHints: new Dictionary<DecodeHintType, object> { [DecodeHintType.CHARACTER_SET] = "ISO-8859-1" });

        Assert.NotNull(result);
        var segments = (IList<byte[]>)result.ResultMetadata[ResultMetadataType.BYTE_SEGMENTS];
        Assert.Equal(expected, segments.SelectMany(s => s).ToArray());
        Assert.Equal(Latin1(expected), result.Text);
        Assert.Equal(level.ToString(), result.ResultMetadata[ResultMetadataType.ERROR_CORRECTION_LEVEL]);
        Assert.Equal(0, result.ResultMetadata[ResultMetadataType.ERRORS_CORRECTED]);
    }
}
