using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class UpcEEncoderTests
{
    private readonly UpcEEncoder _encoder = new();

    [Fact]
    public void Encode_MatchesReferencePattern()
    {
        // 04252614: expands to UPC-A 04210000526(4); NS 0 + check 4 -> parity EOEEOO.
        const string expected =
            "101" +
            "0011101" + "0010011" + "0111001" + "0011011" + "0101111" + "0011001" + // 4(G) 2(L) 5(G) 2(G) 6(L) 1(L)
            "010101";

        var matrix = _encoder.Encode("0425261").Matrix;

        Assert.Equal(51, matrix.Width);
        Assert.Equal(1, matrix.Height);
        Assert.Equal(expected, ToBits(matrix));
    }

    [Theory]
    [InlineData("0123450", "01200000345")] // d6 0..2: manufacturer d1 d2 d6 0 0, product 0 0 d3 d4 d5
    [InlineData("0123453", "01230000045")] // d6 3
    [InlineData("0123454", "01234000005")] // d6 4
    [InlineData("1123457", "11234500007")] // d6 5..9
    public void Encode_CheckDigitComesFromExpandedUpcA(string content, string upcA)
    {
        var expected = new UpcAEncoder().Encode(upcA).Text![11];

        Assert.Equal(content + expected, _encoder.Encode(content).Text);
    }

    [Fact]
    public void Encode_AcceptsEightDigitsWithCorrectCheckDigit()
    {
        Assert.Equal(ToBits(_encoder.Encode("0425261").Matrix), ToBits(_encoder.Encode("04252614").Matrix));
    }

    [Fact]
    public void Encode_RejectsWrongCheckDigit()
    {
        var ex = Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode("04252610"));
        Assert.Contains("check digit", ex.Message);
    }

    [Theory]
    [InlineData("2425261")]
    [InlineData("94252614")]
    public void Encode_RejectsNumberSystemOtherThanZeroOrOne(string content)
    {
        var ex = Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(content));
        Assert.Contains("number system", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("425261")]
    [InlineData("042526140")]
    public void Encode_RejectsWrongLength(string content)
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(content));
    }

    [Theory]
    [InlineData("042526A")]
    [InlineData("0425 61")]
    [InlineData("０425261")] // full-width digit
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
        var symbol = _encoder.Encode("0425261");
        var segments = symbol.TextSegments;

        Assert.Equal("04252614", symbol.Text);
        Assert.Equal(9, symbol.QuietZone);
        Assert.Equal(["0", "425261", "4"], segments.Select(s => s.Text));
        Assert.True(segments[0].End <= 0, "number system sits in the left quiet zone");
        Assert.True(segments[2].Start >= symbol.Matrix.Width, "check digit sits in the right quiet zone");
        Assert.True(segments[2].End - symbol.Matrix.Width <= symbol.QuietZone, "check digit fits the quiet zone");
    }

    [Fact]
    public void Encode_EveryParityPatternAndExpansionCaseIsReadableByZXing()
    {
        var parities = new HashSet<string>();
        var lastDigits = new HashSet<char>();
        for (var ns = 0; ns <= 1; ns++)
        {
            for (var k = 0; k <= 9; k++)
            {
                for (var last = 0; last <= 9; last++)
                {
                    var content = $"{ns}1234{k}{last}";
                    var symbol = _encoder.Encode(content);

                    Assert.Equal(symbol.Text, ZXingDecoder.Decode(symbol.Matrix, BarcodeFormat.UPC_E));
                    parities.Add($"{ns}{symbol.Text![7]}");
                    lastDigits.Add(content[6]);
                }
            }
        }

        Assert.Equal(20, parities.Count); // both number systems x every check digit
        Assert.Equal(10, lastDigits.Count);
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
