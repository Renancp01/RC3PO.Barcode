using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class Interleaved2Of5EncoderTests
{
    private const string Boleto = "00193373700000001000500940144816060680935031";

    [Fact]
    public void Encode_MatchesReferencePattern()
    {
        // start nnnn; pair "12": bars of 1 = WnnnW, spaces of 2 = nWnnW; stop Wnn.
        const string expected = "1010" + "1110" + "1000" + "10" + "10" + "111000" + "11101";

        var symbol = new Interleaved2Of5Encoder().Encode("12");

        Assert.Equal(expected, MatrixBits.ToBits(symbol.Matrix));
        Assert.Equal("12", symbol.Text);
        Assert.Equal(10, symbol.QuietZone);
    }

    [Theory]
    [InlineData(3, 4 + 22 * 18 + 5)]
    [InlineData(2, 4 + 22 * 14 + 4)]
    public void Encode_BoletoWidthFollowsWideRatio(int wideRatio, int width)
    {
        Assert.Equal(width, new Interleaved2Of5Encoder(wideRatio: wideRatio).Encode(Boleto).Matrix.Width);
    }

    [Theory]
    [InlineData("1234567", "12345670")]
    [InlineData("123456", "01234565")] // even input gets a leading zero to keep the digit count even
    public void Encode_CheckDigitAppendsGs1Mod10(string content, string text)
    {
        var symbol = new Interleaved2Of5Encoder(checkDigit: true).Encode(content);

        Assert.Equal(text, symbol.Text);
        Assert.Equal(MatrixBits.ToBits(new Interleaved2Of5Encoder().Encode(text).Matrix), MatrixBits.ToBits(symbol.Matrix));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void Constructor_RejectsInvalidWideRatio(int wideRatio)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Interleaved2Of5Encoder(wideRatio: wideRatio));
    }

    [Theory]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("12A4")]
    [InlineData("１２")]
    public void Encode_RejectsInvalidContent(string content)
    {
        Assert.Throws<InvalidBarcodeException>(() => new Interleaved2Of5Encoder().Encode(content));
    }

    [Fact]
    public void Encode_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => new Interleaved2Of5Encoder().Encode(null!));
    }

    [Theory]
    [InlineData(Boleto, 3)]
    [InlineData(Boleto, 2)]
    [InlineData("123456", 3)]
    [InlineData("0123456789", 2)]
    [InlineData("98765432109876543210", 3)]
    public void Encode_RoundTripsThroughZXing(string content, int wideRatio)
    {
        var matrix = new Interleaved2Of5Encoder(wideRatio: wideRatio).Encode(content).Matrix;

        Assert.Equal(content, ZXingDecoder.Decode(matrix, BarcodeFormat.ITF, quietZone: 10));
    }
}
