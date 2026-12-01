using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class Pdf417EncoderTests
{
    private const string Start = "11111111010101000";
    private const string Stop = "111111101000101001";

    private const string Pix =
        "00020126580014BR.GOV.BCB.PIX0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR"
        + "5913Fulano de Tal6008BRASILIA62070503***63041D3D";

    private readonly Pdf417Encoder _encoder = new();

    // One column, level 0 (2 error codewords), one module per row: rows = 1 (length descriptor) + data + 2.
    private static readonly Pdf417Encoder Counter = new(errorCorrectionLevel: 0, columns: 1, rowHeight: 1);

    public static TheoryData<int> Levels() => Range(0, 8);

    public static TheoryData<int> AllColumns() => Range(1, 30);

    [Theory]
    [MemberData(nameof(AllColumns))]
    public void Encode_EveryRowHasStartAndStopAndExpectedWidth(int columns)
    {
        var matrix = new Pdf417Encoder(columns: columns).Encode(Pix).Matrix;

        Assert.Equal(17 * (columns + 4) + 1, matrix.Width);
        Assert.Equal(0, matrix.Height % Pdf417Encoder.DefaultRowHeight);
        for (var y = 0; y < matrix.Height; y++)
        {
            var bits = RowBits(matrix, y);
            Assert.StartsWith(Start, bits);
            Assert.EndsWith(Stop, bits);
        }

        AssertRoundTrip(new Pdf417Encoder(columns: columns), Pix);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void Encode_RepeatsEachRowRowHeightTimes(int rowHeight)
    {
        var encoder = new Pdf417Encoder(errorCorrectionLevel: 2, columns: 4, rowHeight: rowHeight);
        var matrix = encoder.Encode(Pix).Matrix;
        var rows = new Pdf417Encoder(errorCorrectionLevel: 2, columns: 4, rowHeight: 1).Encode(Pix).Matrix.Height;

        Assert.Equal(rows * rowHeight, matrix.Height);
        for (var y = 0; y < matrix.Height; y++)
            Assert.True(matrix.Row(y).SequenceEqual(matrix.Row(y - y % rowHeight)), $"row {y} differs from its first copy");
        for (var row = 1; row < rows; row++)
            Assert.False(matrix.Row(row * rowHeight).SequenceEqual(matrix.Row((row - 1) * rowHeight)), $"rows {row - 1} and {row} use the same cluster");

        AssertRoundTrip(encoder, Pix);
    }

    [Theory]
    [InlineData("ABCDEFGHIJ", 2, 4)] // 1 + 5 + 2 = 8 codewords
    [InlineData("ABCDEFGHIJ", 1, 8)]
    [InlineData("AB", 1, 4)] // 1 + 1 + 2 = 4
    [InlineData("AB", 3, 3)] // never fewer than 3 rows
    [InlineData("ABCDEFGHIJKLMNOP", 3, 4)] // 1 + 8 + 2 = 11
    public void Encode_RowsAreCodewordsOverColumnsWithMinimumOfThree(string content, int columns, int rows)
    {
        var encoder = new Pdf417Encoder(errorCorrectionLevel: 0, columns: columns);

        var matrix = encoder.Encode(content).Matrix;

        Assert.Equal((17 * (columns + 4) + 1, rows * Pdf417Encoder.DefaultRowHeight), (matrix.Width, matrix.Height));
        AssertRoundTrip(encoder, content);
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public void Encode_EveryErrorCorrectionLevelRoundTrips(int level)
    {
        var encoder = new Pdf417Encoder(errorCorrectionLevel: level);

        foreach (var content in new[] { "A", Pix, "Mixed 123 text; with (punctuation) and lower case" })
        {
            var result = AssertRoundTrip(encoder, content);
            Assert.Equal(level.ToString(), Convert.ToString(result.ResultMetadata[ResultMetadataType.ERROR_CORRECTION_LEVEL]));
        }
    }

    [Theory]
    [InlineData(80, 2)] // 40 data codewords
    [InlineData(82, 3)]
    [InlineData(320, 3)] // 160
    [InlineData(322, 4)]
    [InlineData(640, 4)] // 320
    [InlineData(642, 5)]
    [InlineData(1726, 5)] // 863: 1 + 863 + 64 = 928
    [InlineData(1728, 4)] // 864 no longer fits level 5
    public void Encode_AutoLevel_FollowsIsoRecommendationAndFits(int letters, int level)
    {
        var result = AssertRoundTrip(_encoder, Letters(letters));

        Assert.Equal(level.ToString(), Convert.ToString(result.ResultMetadata[ResultMetadataType.ERROR_CORRECTION_LEVEL]));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(150)]
    [InlineData(600)]
    [InlineData(1500)]
    public void Encode_AutoColumns_PicksAspectClosestToThree(int letters)
    {
        var content = Letters(letters);
        var auto = new Pdf417Encoder(errorCorrectionLevel: 3).Encode(content).Matrix;

        var best = double.MaxValue;
        for (var columns = 1; columns <= 30; columns++)
        {
            BarcodeMatrix matrix;
            try
            {
                matrix = new Pdf417Encoder(errorCorrectionLevel: 3, columns: columns).Encode(content).Matrix;
            }
            catch (InvalidBarcodeException)
            {
                continue;
            }

            best = Math.Min(best, Score(matrix));
        }

        Assert.Equal(best, Score(auto), 9);
        AssertRoundTrip(new Pdf417Encoder(errorCorrectionLevel: 3), content);

        static double Score(BarcodeMatrix m) => Math.Abs((double)m.Width / m.Height - 3);
    }

    [Theory]
    [InlineData("ABCD", 2)]
    [InlineData("ABCDE", 3)] // odd value count padded with PS
    [InlineData("abcd", 3)] // LL a b c d
    [InlineData("AbC", 3)] // A LL b AS C: upper case in Lower is a shift
    [InlineData("A1B", 3)] // A ML 1 AL B
    [InlineData("A;B", 2)] // A PS ; B
    [InlineData("a;", 2)] // LL a PS ;
    [InlineData("1;;;", 3)] // ML 1 PL ; ; ;
    [InlineData("A\nB", 2)] // LF only exists in Punctuation
    [InlineData("#", 1)] // ML #
    public void Encode_TextSubmodes_UseExpectedCodewordCount(string content, int codewords)
    {
        Assert.Equal(codewords, DataCodewords(content));
        AssertRoundTrip(_encoder, content);
    }

    [Theory]
    [InlineData("HELLO WORLD")]
    [InlineData("hello world")]
    [InlineData("Hello World")]
    [InlineData("HeLLo wORLd AbCdEf")]
    [InlineData("0123456789 &\r\t,:#-.$/+%*=^")]
    [InlineData(";<>@[\\]_`~!\r\t,:\n-.$/\"|*()?{}'")]
    [InlineData("a;b<c>d@e[f\\g]h_i`j~k!l")]
    [InlineData("A1b2C3d4;e5:F6!g7?H")]
    [InlineData("1;;;;;;ABC;;def;;;123")]
    [InlineData("Price: $12.50 (incl. 10% tax) -> {ok}")]
    [InlineData("https://example.com/path?query=value&x=1#frag")]
    [InlineData("ALL CAPS then lower then 12 digits 123456789012 then ~!@")]
    [InlineData(" ")]
    [InlineData("\r\n\t")]
    public void Encode_TextRoundTrips(string content) => AssertRoundTrip(_encoder, content);

    [Theory]
    [InlineData(12, 7)] // text: ML + 12 values
    [InlineData(13, 6)] // 902 + 5
    [InlineData(44, 16)] // 902 + 15
    [InlineData(45, 17)] // 902 + 15 + 1
    [InlineData(88, 31)]
    public void Encode_DigitRuns_UseNumericCompactionFrom13(int digits, int codewords)
    {
        var content = Digits(digits);

        Assert.Equal(codewords, DataCodewords(content));
        AssertRoundTrip(_encoder, content);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(13)]
    [InlineData(43)]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(2000)]
    [InlineData(2710)]
    public void Encode_NumericRoundTrips(int digits)
    {
        AssertRoundTrip(_encoder, Digits(digits));
        // Leading zeros survive thanks to the 1 prefixed to every group.
        if (digits <= 1000) AssertRoundTrip(_encoder, "0000000000000" + Digits(digits));
    }

    [Theory]
    [InlineData("ABCDE1234567890123", 9)] // text (3) + 902 + 5
    [InlineData("1234567890123ABCDE", 10)] // 902 + 5 + 900 + text (3)
    [InlineData("1234567890123AB", 8)] // from numeric, short text still latches to text
    public void Encode_SwitchesBetweenTextAndNumeric(string content, int codewords)
    {
        Assert.Equal(codewords, DataCodewords(content));
        AssertRoundTrip(_encoder, content);
    }

    [Theory]
    [InlineData("é", 2)] // 901 + 1
    [InlineData("éééééé", 6)] // 924 + 5
    [InlineData("ééééééé", 7)] // 901 + 5 + 1
    [InlineData("éAB", 4)] // short text stays in the byte segment
    [InlineData("éABCDEFG", 7)] // 901 é, 900 + 4 text
    [InlineData("ABCDEFGé", 6)] // text (4) + 901 é
    public void Encode_Latin1_UsesByteCompaction(string content, int codewords)
    {
        Assert.Equal(codewords, DataCodewords(content));
        AssertRoundTrip(_encoder, content);
    }

    [Theory]
    [InlineData("Açaí, café, naïve, Æble, Straße, ÿ ±½ ©")]
    [InlineData("ééééééééééééééééééé 1234 ÀÁÂÃÄÅ x")]
    [InlineData("\u0000\u0001\u001F\u007F\u0080\u009F")]
    public void Encode_Latin1RoundTrips(string content) => AssertRoundTrip(_encoder, content);

    [Fact]
    public void Encode_AllLatin1Chars_RoundTrip()
    {
        var chars = new char[256];
        for (var i = 0; i < chars.Length; i++) chars[i] = (char)(255 - i);

        AssertRoundTrip(_encoder, new string(chars));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Encode_RandomMixedLatin1_RoundTrips(int seed)
    {
        // Digit runs, ASCII and high bytes in changing proportions so every segment switch is exercised.
        var random = new Random(seed);
        var chars = new char[random.Next(1, 700)];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = (random.Next(3), i / 40 % 3) switch
            {
                (0, _) or (_, 0) => (char)('0' + random.Next(10)),
                (1, _) or (_, 1) => (char)random.Next(32, 127),
                _ => (char)random.Next(0, 256),
            };
        }

        AssertRoundTrip(_encoder, new string(chars));
    }

    [Theory]
    [InlineData(3, 4)] // 901 + 3, even for text-encodable bytes
    [InlineData(6, 6)] // 924 + 5
    [InlineData(7, 7)] // 901 + 5 + 1
    [InlineData(12, 11)] // 924 + 10
    public void EncodeBytes_UsesByteCompactionOnly(int length, int codewords)
    {
        var data = new byte[length];
        for (var i = 0; i < length; i++) data[i] = (byte)('A' + i);

        Assert.Equal(codewords, Counter.Encode(data).Matrix.Height - 3);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(11)]
    [InlineData(256)]
    [InlineData(1000)]
    public void EncodeBytes_ArbitraryBytesRoundTrip(int length)
    {
        var data = new byte[length];
        new Random(length).NextBytes(data);
        if (length == 256)
        {
            for (var i = 0; i < 256; i++) data[i] = (byte)i;
        }

        AssertBinaryRoundTrip(_encoder, data);
    }

    [Fact]
    public void EncodeBytes_DoesNotAddEci()
    {
        // Bytes that happen to be valid UTF-8 still decode as one character per byte.
        var data = "日本"u8.ToArray();

        AssertBinaryRoundTrip(_encoder, data);
    }

    [Theory]
    [InlineData("Olá, 日本語! Привет 🎉")]
    [InlineData("日本語")]
    [InlineData("Ünïcödé €100 and 1234567890123456 digits ✓")]
    [InlineData("€")]
    public void Encode_NonLatin1_UsesUtf8Eci(string content) => AssertRoundTrip(_encoder, content);

    [Fact]
    public void Encode_Utf8Eci_AddsTwoCodewords()
    {
        // "€" is 3 UTF-8 bytes: 927 26 + 901 + 3.
        Assert.Equal(6, DataCodewords("€"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(10)]
    [InlineData(30)]
    public void Encode_Compact_DropsRightIndicatorAndEndsWithOneModuleBar(int columns)
    {
        var encoder = new Pdf417Encoder(columns: columns, compact: true);
        var matrix = encoder.Encode(Pix).Matrix;

        Assert.Equal(17 * (columns + 2) + 1, matrix.Width);
        for (var y = 0; y < matrix.Height; y++)
        {
            var bits = RowBits(matrix, y);
            Assert.StartsWith(Start, bits);
            Assert.EndsWith("01", bits); // every codeword ends in a space, then the stop bar
        }

        AssertRoundTrip(encoder, Pix);
    }

    [Fact]
    public void Encode_CompactAutoColumns_RoundTrips()
    {
        AssertRoundTrip(new Pdf417Encoder(compact: true), Pix);
        AssertRoundTrip(new Pdf417Encoder(compact: true), Letters(600));
    }

    [Fact]
    public void Encode_ReturnsNoTextAndIsoQuietZone()
    {
        var symbol = _encoder.Encode("ABC");

        Assert.Null(symbol.Text);
        Assert.Equal(2, symbol.QuietZone);
    }

    [Fact]
    public void Encode_MaxCapacity_RoundTrips()
    {
        var level0 = new Pdf417Encoder(errorCorrectionLevel: 0);
        var data = new byte[1108]; // 901 + 184 * 5 + 4 = 925 data codewords: 1 + 925 + 2 = 928
        new Random(42).NextBytes(data);

        AssertBinaryRoundTrip(level0, data);
        AssertBinaryRoundTrip(_encoder, data); // auto level drops to 0 to fit
        AssertRoundTrip(level0, Letters(1850));
    }

    [Fact]
    public void Encode_RejectsBeyondCapacityWithCodewordCounts()
    {
        var ex = Assert.Throws<InvalidBarcodeException>(() => new Pdf417Encoder(errorCorrectionLevel: 0).Encode(new byte[1109]));
        Assert.Contains("926", ex.Message);
        Assert.Contains("925", ex.Message);

        ex = Assert.Throws<InvalidBarcodeException>(() => new Pdf417Encoder(errorCorrectionLevel: 0).Encode(Digits(2711)));
        Assert.Contains("926", ex.Message);

        ex = Assert.Throws<InvalidBarcodeException>(() => new Pdf417Encoder(errorCorrectionLevel: 8).Encode(Letters(832)));
        Assert.Contains("416", ex.Message);
        Assert.Contains("415", ex.Message); // 928 - 512 - 1
    }

    [Fact]
    public void Encode_FixedColumns_RejectsBeyondNinetyRows()
    {
        var encoder = new Pdf417Encoder(errorCorrectionLevel: 0, columns: 1);
        AssertRoundTrip(encoder, Letters(174)); // 1 + 87 + 2 = 90 rows

        var ex = Assert.Throws<InvalidBarcodeException>(() => encoder.Encode(Letters(176)));
        Assert.Contains("88", ex.Message);
        Assert.Contains("87", ex.Message);
    }

    [Fact]
    public void Encode_RejectsHugeContentQuickly()
    {
        var ex = Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(new string('9', 100000)));

        Assert.Contains("925", ex.Message);
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(new byte[100000]));
    }

    [Fact]
    public void Encode_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => _encoder.Encode((string)null!));
    }

    [Fact]
    public void Encode_RejectsEmpty()
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(""));
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void Encode_RejectsUnpairedSurrogate()
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode("ab\uD83Dcd"));
    }

    [Theory]
    [InlineData(-1, null, 3)]
    [InlineData(9, null, 3)]
    [InlineData(null, 0, 3)]
    [InlineData(null, 31, 3)]
    [InlineData(null, null, 0)]
    [InlineData(null, null, 11)]
    public void Constructor_RejectsOutOfRangeOptions(int? level, int? columns, int rowHeight)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Pdf417Encoder(level, columns, rowHeight));
    }

    [Fact]
    public void Encode_PixPayload_RoundTrips() => AssertRoundTrip(_encoder, Pix);

    private static int DataCodewords(string content) => Counter.Encode(content).Matrix.Height - 3;

    private static TheoryData<int> Range(int from, int to)
    {
        var data = new TheoryData<int>();
        for (var i = from; i <= to; i++) data.Add(i);
        return data;
    }

    private static string Letters(int count)
    {
        var chars = new char[count];
        for (var i = 0; i < count; i++) chars[i] = (char)('A' + i % 26);
        return new string(chars);
    }

    private static string Digits(int count)
    {
        var chars = new char[count];
        for (var i = 0; i < count; i++) chars[i] = (char)('0' + (i * 7 + 3) % 10);
        return new string(chars);
    }

    private static string RowBits(BarcodeMatrix matrix, int y)
    {
        var chars = new char[matrix.Width];
        for (var x = 0; x < matrix.Width; x++) chars[x] = matrix[x, y] ? '1' : '0';
        return new string(chars);
    }

    // Scale 2 with the ISO quiet zone of 2 throughout. ZXing reads row height 1 and even scale 1 on symbols with many
    // rows, but its detector samples every few pixel rows and misses 3-4 row symbols drawn with row height 1.
    private static Result Decode(BarcodeMatrix matrix)
    {
        var result = ZXingDecoder.DecodeResult(matrix, BarcodeFormat.PDF_417, scale: 2, quietZone: 2);
        Assert.NotNull(result);
        return result;
    }

    private static Result AssertRoundTrip(Pdf417Encoder encoder, string content)
    {
        var result = Decode(encoder.Encode(content).Matrix);
        Assert.Equal(content, result.Text);
        // Any correction would mean our Reed-Solomon, row indicators or patterns are off somewhere.
        Assert.Equal(0, result.ResultMetadata[ResultMetadataType.ERRORS_CORRECTED]);
        return result;
    }

    // ZXing exposes no raw bytes for PDF417; without an ECI it decodes byte compaction as ISO-8859-1, one char per byte.
    private static void AssertBinaryRoundTrip(Pdf417Encoder encoder, byte[] data)
    {
        var result = Decode(encoder.Encode(data).Matrix);
        var expected = new char[data.Length];
        for (var i = 0; i < data.Length; i++) expected[i] = (char)data[i];
        Assert.Equal(new string(expected), result.Text);
        Assert.Equal(0, result.ResultMetadata[ResultMetadataType.ERRORS_CORRECTED]);
    }
}
