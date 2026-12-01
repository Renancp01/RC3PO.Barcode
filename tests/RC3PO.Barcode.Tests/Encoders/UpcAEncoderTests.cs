using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class UpcAEncoderTests
{
    private readonly UpcAEncoder _encoder = new();

    [Fact]
    public void Encode_MatchesReferencePattern()
    {
        const string expected =
            "101" +
            "0001101" + "0111101" + "0101111" + "0001101" + "0001101" + "0001101" + // 0 3 6 0 0 0 (L)
            "01010" +
            "1101100" + "1110100" + "1100110" + "1011100" + "1001110" + "1101100" + // 2 9 1 4 5 2 (R)
            "101";

        var matrix = _encoder.Encode("03600029145").Matrix;

        Assert.Equal(1, matrix.Height);
        Assert.Equal(expected, ToBits(matrix));
    }

    [Fact]
    public void Encode_MatchesEan13WithLeadingZero()
    {
        Assert.Equal(ToBits(new Ean13Encoder().Encode("0036000291452").Matrix), ToBits(_encoder.Encode("036000291452").Matrix));
    }

    [Fact]
    public void Encode_RejectsWrongCheckDigit()
    {
        var ex = Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode("036000291450"));
        Assert.Contains("check digit", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0360002914")]
    [InlineData("0360002914520")]
    public void Encode_RejectsWrongLength(string content)
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(content));
    }

    [Theory]
    [InlineData("0360002914A")]
    [InlineData("03600 29145")]
    [InlineData("０3600029145")] // full-width digit
    public void Encode_RejectsNonDigits(string content)
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(content));
    }

    [Fact]
    public void Encode_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => _encoder.Encode(null!));
    }

    [Fact]
    public void Encode_ReturnsTextWithCalculatedCheckDigitAndGs1Layout()
    {
        var symbol = _encoder.Encode("03600029145");
        var segments = symbol.TextSegments;

        Assert.Equal("036000291452", symbol.Text);
        Assert.Equal(9, symbol.QuietZone);
        Assert.Equal(["0", "36000", "29145", "2"], segments.Select(s => s.Text));
        Assert.True(segments[0].End <= 0, "number system sits in the left quiet zone");
        Assert.True(segments[3].Start >= symbol.Matrix.Width, "check digit sits in the right quiet zone");
        Assert.True(segments[1].Start >= 10 && segments[2].End <= 85, "first and last symbol characters are guard height");
        Assert.True(segments[3].End - symbol.Matrix.Width <= symbol.QuietZone, "check digit fits the quiet zone");
    }

    [Theory]
    [InlineData("03600029145", "036000291452")]
    [InlineData("12345678901", "123456789012")]
    [InlineData("00000000000", "000000000000")]
    [InlineData("88888888888", "888888888886")]
    [InlineData("042100005264", "042100005264")]
    public void Encode_IsReadableByZXing(string content, string expected)
    {
        Assert.Equal(expected, ZXingDecoder.Decode(_encoder.Encode(content).Matrix, BarcodeFormat.UPC_A));
    }

    private static string ToBits(BarcodeMatrix matrix)
    {
        var chars = new char[matrix.Width];
        for (var x = 0; x < matrix.Width; x++)
        {
            chars[x] = matrix[x, 0] ? '1' : '0';
        }

        return new string(chars);
    }
}
