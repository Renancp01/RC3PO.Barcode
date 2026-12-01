using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class Code128EncoderTests
{
    private const string StartA = "11010000100";
    private const string StartB = "11010010000";
    private const string StartC = "11010011100";

    private readonly Code128Encoder _encoder = new();

    [Fact]
    public void Encode_MatchesReferencePattern()
    {
        // START C, 12, 34, 56, check 44 ((105 + 12 + 34*2 + 56*3) % 103), STOP
        const string expected = StartC + "10110011100" + "10001011000" + "11100010110" + "10001101110" + "1100011101011";

        var matrix = _encoder.Encode("123456").Matrix;

        Assert.Equal(1, matrix.Height);
        Assert.Equal(expected, ToBits(matrix));
    }

    // Data symbols exclude start, check and stop; every symbol is 11 modules, stop is 13.
    [Theory]
    [InlineData("123456", StartC, 3)]          // pure C
    [InlineData("1234", StartC, 2)]
    [InlineData("12", StartC, 1)]
    [InlineData("1", StartB, 1)]
    [InlineData("AB12345678", StartB, 7)]      // A, B, CODE C, 12, 34, 56, 78
    [InlineData("12345", StartC, 4)]           // odd run: 12, 34, CODE B, 5
    [InlineData("a1234b", StartB, 6)]          // switching to C saves nothing, so stays in B
    [InlineData("a123456b", StartB, 7)]        // a, CODE C, 12, 34, 56, CODE B, b
    [InlineData("\t\n\r", StartA, 3)]          // control characters -> A
    [InlineData("a\u0001b", StartB, 4)]        // a, SHIFT, SOH, b (latching would cost 5)
    [InlineData("\u0001a\u0001", StartA, 4)]   // SOH, SHIFT, a, SOH
    [InlineData("\u0001abc", StartB, 5)]       // shift and latch tie at 5
    [InlineData("ABCabc", StartB, 6)]
    [InlineData("\u0002\u0003abcdef", StartA, 9)] // STX, ETX, CODE B, a-f
    public void Encode_ChoosesShortestEncoding(string content, string startPattern, int dataSymbols)
    {
        var matrix = _encoder.Encode(content).Matrix;

        Assert.Equal(startPattern, ToBits(matrix).Substring(0, 11));
        Assert.Equal((dataSymbols + 2) * 11 + 13, matrix.Width);
    }

    [Fact]
    public void Encode_ReturnsContentAsCenteredTextAndQuietZone10()
    {
        var symbol = _encoder.Encode("Hello 128");

        Assert.Equal("Hello 128", symbol.Text);
        Assert.Equal(10, symbol.QuietZone);
        Assert.Empty(symbol.TextSegments);
    }

    [Theory]
    [InlineData("")]
    [InlineData("café")]
    [InlineData("\u0080")]
    [InlineData("€5")]
    public void Encode_RejectsEmptyOrNonAscii(string content)
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(content));
    }

    [Fact]
    public void Encode_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => _encoder.Encode(null!));
    }

    [Theory]
    [InlineData("123456")]
    [InlineData("AB12345678")]
    [InlineData("hello world")]
    [InlineData("Mixed Case 0123 with 4567890 digits")]
    [InlineData("\t\n\r\u0001\u001F")]
    [InlineData("a\u0001b\u0002c")]
    [InlineData("12345")]
    [InlineData("x1234567")]
    [InlineData("!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~\u007F")]
    [InlineData("12345678901234567890123456789012345678901234567890123456789012345678901234567890")]
    [InlineData("1234567890123456789012345678901234567890123456789012345678901234567890123456789")]
    [InlineData("\u001D01")] // GS is plain data in Code 128, not FNC1
    public void Encode_IsReadableByZXing(string content)
    {
        Assert.Equal(content, ZXingDecoder.Decode(_encoder.Encode(content).Matrix, BarcodeFormat.CODE_128));
    }

    [Fact]
    public void Encode_RandomAsciiIsReadableByZXing()
    {
        var random = new Random(128);
        const string pool = "0123456789";
        for (var n = 0; n < 300; n++)
        {
            var chars = new char[random.Next(1, 40)];
            for (var i = 0; i < chars.Length; i++)
            {
                // Bias toward digits so runs that trigger code set C are common.
                chars[i] = random.Next(3) == 0 ? pool[random.Next(pool.Length)] : (char)random.Next(128);
            }

            var content = new string(chars);
            Assert.Equal(content, ZXingDecoder.Decode(_encoder.Encode(content).Matrix, BarcodeFormat.CODE_128));
        }
    }

    [Fact]
    public void Encode_MatchesExhaustiveSearchSymbolCount()
    {
        var random = new Random(103);
        const string pool = "0123Aa\u0001";
        for (var n = 0; n < 500; n++)
        {
            var chars = new char[random.Next(1, 9)];
            for (var i = 0; i < chars.Length; i++) chars[i] = pool[random.Next(pool.Length)];
            var content = new string(chars);

            var best = int.MaxValue;
            for (var set = 0; set < 3; set++) best = Math.Min(best, Search(content, 0, set, 2));

            Assert.True((best + 2) * 11 + 13 == _encoder.Encode(content).Matrix.Width, $"not minimal for {Escape(content)}");
        }
    }

    // Independent reference: tries every encode / shift / latch (up to two latches in a row) from each position.
    private static int Search(string s, int i, int set, int latchesLeft)
    {
        if (i == s.Length) return 0;
        var c = s[i];
        var best = int.MaxValue / 2;
        if (set == 2)
        {
            if (i + 1 < s.Length && char.IsDigit(c) && char.IsDigit(s[i + 1])) best = 1 + Search(s, i + 2, 2, 2);
        }
        else
        {
            var fits = set == 0 ? c < 96 : c >= 32;
            best = fits ? 1 + Search(s, i + 1, set, 2) : 2 + Search(s, i + 1, set, 2);
        }

        for (var t = 0; t < 3 && latchesLeft > 0; t++)
        {
            if (t != set) best = Math.Min(best, 1 + Search(s, i, t, latchesLeft - 1));
        }

        return best;
    }

    private static string Escape(string s) => string.Concat(s.Select(c => c < 32 ? $"\\x{(int)c:X2}" : c.ToString()));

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
