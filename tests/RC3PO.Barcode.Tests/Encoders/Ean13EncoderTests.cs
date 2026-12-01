using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Tests.Encoders;

public class Ean13EncoderTests
{
    private readonly Ean13Encoder _encoder = new();

    [Fact]
    public void Encode_Produces95ModuleSingleRow()
    {
        var matrix = _encoder.Encode("590123412345").Matrix;

        Assert.Equal(95, matrix.Width);
        Assert.Equal(1, matrix.Height);
    }

    [Fact]
    public void Encode_MatchesReferencePattern()
    {
        // 4006381333931: first digit 4 -> parity LGLLGG on the left half.
        const string expected =
            "101" +
            "0001101" + "0100111" + "0101111" + "0111101" + "0001001" + "0110011" + // 0(L) 0(G) 6(L) 3(L) 8(G) 1(G)
            "01010" +
            "1000010" + "1000010" + "1000010" + "1110100" + "1000010" + "1100110" + // 3 3 3 9 3 1 (R)
            "101";

        var matrix = _encoder.Encode("400638133393").Matrix;

        Assert.Equal(expected, ToBits(matrix));
    }

    [Fact]
    public void Encode_AcceptsThirteenDigitsWithCorrectCheckDigit()
    {
        Assert.Equal(ToBits(_encoder.Encode("590123412345").Matrix), ToBits(_encoder.Encode("5901234123457").Matrix));
    }

    [Fact]
    public void Encode_RejectsWrongCheckDigit()
    {
        var ex = Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode("5901234123450"));
        Assert.Contains("check digit", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345678901")]
    [InlineData("12345678901234")]
    public void Encode_RejectsWrongLength(string content)
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(content));
    }

    [Theory]
    [InlineData("59012341234A")]
    [InlineData("5901 2341234")]
    [InlineData("５90123412345")] // full-width digit: char.IsDigit is true, must still be rejected
    public void Encode_RejectsNonDigits(string content)
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(content));
    }

    [Fact]
    public void Encode_ReturnsTextWithCalculatedCheckDigitAndGs1Layout()
    {
        var symbol = _encoder.Encode("590123412345");

        Assert.Equal("5901234123457", symbol.Text);
        Assert.Equal(11, symbol.QuietZone);
        Assert.Equal(["5", "901234", "123457"], symbol.TextSegments.Select(s => s.Text));
        Assert.True(symbol.TextSegments[0].End <= 0, "first digit sits in the left quiet zone");
    }

    [Fact]
    public void Encode_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => _encoder.Encode(null!));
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
