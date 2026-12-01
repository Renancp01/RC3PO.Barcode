using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class Code39EncoderTests
{
    private const string Star = "100010111011101";

    [Fact]
    public void Encode_MatchesReferencePattern()
    {
        // '*' = nWnnWnWnn, 'A' = WnnnnWnnW, narrow gap between characters.
        const string expected = Star + "0" + "111010100010111" + "0" + Star;

        var symbol = new Code39Encoder().Encode("A");

        Assert.Equal(expected, MatrixBits.ToBits(symbol.Matrix));
        Assert.Equal("A", symbol.Text);
        Assert.Equal(10, symbol.QuietZone);
    }

    [Fact]
    public void Encode_EveryCharacterIs16ModulesWide()
    {
        Assert.Equal(4 * 16 - 1, new Code39Encoder().Encode("AB").Matrix.Width);
    }

    [Fact]
    public void Encode_CheckDigitAppendsMod43Character()
    {
        // C12 + O24 + D13 + E14 + 3 + 9 = 75; 75 % 43 = 32 -> 'W'
        var withCheck = new Code39Encoder(checkDigit: true).Encode("CODE39");

        Assert.Equal(MatrixBits.ToBits(new Code39Encoder().Encode("CODE39W").Matrix), MatrixBits.ToBits(withCheck.Matrix));
        Assert.Equal("CODE39", withCheck.Text);
    }

    [Fact]
    public void Encode_ExtendedUsesTwoCharacterSequences()
    {
        var extended = new Code39Encoder(extended: true).Encode("Code-39*");

        Assert.Equal(MatrixBits.ToBits(new Code39Encoder().Encode("C+O+D+E-39/J").Matrix), MatrixBits.ToBits(extended.Matrix));
        Assert.Equal("Code-39*", extended.Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("A*B")]
    [InlineData("abc")]
    [InlineData("Ç")]
    public void Encode_RejectsInvalidStandardContent(string content)
    {
        Assert.Throws<InvalidBarcodeException>(() => new Code39Encoder().Encode(content));
    }

    [Fact]
    public void Encode_ExtendedRejectsNonAscii()
    {
        Assert.Throws<InvalidBarcodeException>(() => new Code39Encoder(extended: true).Encode("café"));
    }

    [Fact]
    public void Encode_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => new Code39Encoder().Encode(null!));
    }

    [Theory]
    [InlineData("CODE39")]
    [InlineData("0123456789")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ")]
    [InlineData("- .$/+%")]
    public void Encode_RoundTripsThroughZXing(string content)
    {
        Assert.Equal(content, ZXingDecoder.Decode(new Code39Encoder().Encode(content).Matrix, BarcodeFormat.CODE_39, quietZone: 10));
    }

    [Theory]
    [InlineData("CODE39")]
    [InlineData("HELLO-2024")]
    public void Encode_CheckDigitRoundTripsThroughZXing(string content)
    {
        var hints = new Dictionary<DecodeHintType, object> { [DecodeHintType.ASSUME_CODE_39_CHECK_DIGIT] = true };

        var result = ZXingDecoder.DecodeResult(new Code39Encoder(checkDigit: true).Encode(content).Matrix,
            BarcodeFormat.CODE_39, quietZone: 10, extraHints: hints);

        Assert.Equal(content, result?.Text);
    }

    [Theory]
    [InlineData("Hello, World!")]
    [InlineData("a*b{|}~ @[\\]^_`")]
    [InlineData("\u0001\t\u001F$%+/")]
    public void Encode_ExtendedRoundTripsThroughZXing(string content)
    {
        var hints = new Dictionary<DecodeHintType, object> { [DecodeHintType.USE_CODE_39_EXTENDED_MODE] = true };

        var result = ZXingDecoder.DecodeResult(new Code39Encoder(extended: true).Encode(content).Matrix,
            BarcodeFormat.CODE_39, quietZone: 10, extraHints: hints);

        Assert.Equal(content, result?.Text);
    }
}
