using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class Ean8EncoderTests
{
    private readonly Ean8Encoder _encoder = new();

    [Fact]
    public void Encode_MatchesReferencePattern()
    {
        const string expected =
            "101" +
            "0001011" + "0101111" + "0111101" + "0110111" + // 9 6 3 8 (L)
            "01010" +
            "1001110" + "1110010" + "1000100" + "1011100" + // 5 0 7 4 (R)
            "101";

        var matrix = _encoder.Encode("9638507").Matrix;

        Assert.Equal(1, matrix.Height);
        Assert.Equal(expected, ToBits(matrix));
    }

    [Fact]
    public void Encode_AcceptsEightDigitsWithCorrectCheckDigit()
    {
        Assert.Equal(ToBits(_encoder.Encode("9638507").Matrix), ToBits(_encoder.Encode("96385074").Matrix));
    }

    [Fact]
    public void Encode_RejectsWrongCheckDigit()
    {
        var ex = Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode("96385070"));
        Assert.Contains("check digit", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("963850")]
    [InlineData("963850740")]
    public void Encode_RejectsWrongLength(string content)
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(content));
    }

    [Theory]
    [InlineData("963850A")]
    [InlineData("9638 07")]
    [InlineData("９638507")] // full-width digit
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
        var symbol = _encoder.Encode("9638507");

        Assert.Equal("96385074", symbol.Text);
        Assert.Equal(7, symbol.QuietZone);
        Assert.Equal(["9638", "5074"], symbol.TextSegments.Select(s => s.Text));
        Assert.True(symbol.TextSegments[0].Start >= 0 && symbol.TextSegments[1].End <= symbol.Matrix.Width, "no digit outside the bars");
    }

    [Theory]
    [InlineData("9638507", "96385074")]
    [InlineData("5512345", "55123457")]
    [InlineData("0000000", "00000000")]
    [InlineData("1234567", "12345670")]
    [InlineData("40123455", "40123455")]
    public void Encode_IsReadableByZXing(string content, string expected)
    {
        Assert.Equal(expected, ZXingDecoder.Decode(_encoder.Encode(content).Matrix, BarcodeFormat.EAN_8));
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
