using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class Code93EncoderTests
{
    private readonly Code93Encoder _encoder = new();

    [Fact]
    public void Encode_MatchesReferencePatternWithCheckCharacters()
    {
        // Reference: "TEST93" gets check characters C = '+' and K = '6'.
        const string expected =
            "101011110" + // *
            "110100110" + "110010010" + "110101100" + "110100110" + "100001010" + "101000010" + // T E S T 9 3
            "101110110" + "100100010" + // + 6
            "101011110" + "1"; // * and termination bar

        var symbol = _encoder.Encode("TEST93");

        Assert.Equal(expected, MatrixBits.ToBits(symbol.Matrix));
        Assert.Equal("TEST93", symbol.Text);
        Assert.Equal(10, symbol.QuietZone);
    }

    [Fact]
    public void Encode_FullAsciiCharactersTakeTwoSymbols()
    {
        Assert.Equal((1 + 2 + 4) * 9 + 1, _encoder.Encode("Ab").Matrix.Width);
    }

    [Theory]
    [InlineData("")]
    [InlineData("café")]
    public void Encode_RejectsInvalidContent(string content)
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(content));
    }

    [Fact]
    public void Encode_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => _encoder.Encode(null!));
    }

    [Theory]
    [InlineData("TEST93")]
    [InlineData("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. $/+%")]
    [InlineData("Hello, World!")]
    [InlineData("a*b{|}~@[\\]^_`:;<=>?")]
    [InlineData("\u0000\u0001\t\u001F\u007F")]
    [InlineData("A LONG CODE 93 VALUE TO EXERCISE THE CHECK WEIGHT WRAP-AROUND 1234567890")]
    public void Encode_RoundTripsThroughZXing(string content)
    {
        Assert.Equal(content, ZXingDecoder.Decode(_encoder.Encode(content).Matrix, BarcodeFormat.CODE_93, quietZone: 10));
    }
}
