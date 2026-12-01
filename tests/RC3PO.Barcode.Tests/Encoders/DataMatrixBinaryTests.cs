using System.Text;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class DataMatrixBinaryTests
{
    private readonly DataMatrixEncoder _encoder = new();

    [Fact]
    public void Encode_AllByteValues_RoundTrip()
    {
        var data = new byte[256];
        for (var i = 0; i < data.Length; i++) data[i] = (byte)i;

        AssertRoundTrip(_encoder.Encode(data).Matrix, data);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(249)]
    [InlineData(250)]
    [InlineData(700)]
    [InlineData(1555)] // worst case fits 144x144: latch + 2 length bytes + data
    public void Encode_RandomBlob_RoundTrips(int length)
    {
        var data = new byte[length];
        new Random(length).NextBytes(data);

        AssertRoundTrip(_encoder.Encode(data).Matrix, data);
    }

    // Same bytes as a Latin-1 string: both entry points share the optimizer, so the symbols are identical.
    [Theory]
    [InlineData("Hello 1234")]
    [InlineData("12345678")]
    [InlineData("Ação é ÿ 99")]
    public void Encode_MatchesLatin1StringPath(string content)
    {
        var data = content.Select(c => (byte)c).ToArray();

        var binary = _encoder.Encode(data).Matrix;
        var text = _encoder.Encode(content).Matrix;

        Assert.Equal((text.Width, text.Height), (binary.Width, binary.Height));
        for (var y = 0; y < text.Height; y++) Assert.True(text.Row(y).SequenceEqual(binary.Row(y)));
    }

    // Valid UTF-8 is still opaque bytes: no ECI, the decoder reads every byte back as itself.
    [Fact]
    public void Encode_Utf8Bytes_StayRawBytesWithoutEci()
    {
        var data = Encoding.UTF8.GetBytes("Olá, 世界 😀");

        AssertRoundTrip(_encoder.Encode(data).Matrix, data);
    }

    [Fact]
    public void Encode_Capacity144()
    {
        var high = Enumerable.Repeat((byte)0xE9, 1555).ToArray();
        var digits = Enumerable.Repeat((byte)'5', 2 * 1558).ToArray();
        var letters = Enumerable.Repeat((byte)'A', 1558).ToArray();

        AssertSize(_encoder.Encode(high).Matrix, 144);
        AssertSize(_encoder.Encode(digits).Matrix, 144);
        AssertSize(_encoder.Encode(letters).Matrix, 144);
        AssertRoundTrip(_encoder.Encode(high).Matrix, high);

        var ex = Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(high.Concat(new byte[] { 0xE9 }).ToArray()));
        Assert.Contains("needs 1559 data codewords", ex.Message);
        Assert.Contains("1558", ex.Message);
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(digits.Concat(new byte[] { (byte)'5', (byte)'5' }).ToArray()));
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(letters.Concat(new byte[] { (byte)'A' }).ToArray()));
    }

    [Fact]
    public void Encode_RejectsEmpty()
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void Encode_Gs1_RejectsBinary()
    {
        var ex = Assert.Throws<InvalidBarcodeException>(() => new DataMatrixEncoder(gs1: true).Encode(new byte[] { 1, 2, 3 }));
        Assert.Contains("GS1", ex.Message);
    }

    private static void AssertSize(BarcodeMatrix matrix, int side) => Assert.Equal((side, side), (matrix.Width, matrix.Height));

    private static void AssertRoundTrip(BarcodeMatrix matrix, byte[] expected)
    {
        var result = ZXingDecoder.DecodeResult(matrix, BarcodeFormat.DATA_MATRIX, quietZone: 2);

        Assert.NotNull(result);
        // ZXing reads ASCII codewords as chars and Base256 as ISO-8859-1, so the text is the bytes one to one.
        Assert.Equal(QrCodeBinaryTests.Latin1(expected), result.Text);
    }
}
