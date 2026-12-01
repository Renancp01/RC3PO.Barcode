using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class DataMatrixEncoderTests
{
    // ISO/IEC 16022 Table 7: width, height, data region width/height (without finder), data codewords.
    private static readonly (int Width, int Height, int RegionWidth, int RegionHeight, int Capacity)[] Squares =
    [
        (10, 10, 8, 8, 3), (12, 12, 10, 10, 5), (14, 14, 12, 12, 8), (16, 16, 14, 14, 12),
        (18, 18, 16, 16, 18), (20, 20, 18, 18, 22), (22, 22, 20, 20, 30), (24, 24, 22, 22, 36),
        (26, 26, 24, 24, 44), (32, 32, 14, 14, 62), (36, 36, 16, 16, 86), (40, 40, 18, 18, 114),
        (44, 44, 20, 20, 144), (48, 48, 22, 22, 174), (52, 52, 24, 24, 204), (64, 64, 14, 14, 280),
        (72, 72, 16, 16, 368), (80, 80, 18, 18, 456), (88, 88, 20, 20, 576), (96, 96, 22, 22, 696),
        (104, 104, 24, 24, 816), (120, 120, 18, 18, 1050), (132, 132, 20, 20, 1304), (144, 144, 22, 22, 1558),
    ];

    private static readonly (int Width, int Height, int RegionWidth, int RegionHeight, int Capacity)[] Rectangles =
    [
        (18, 8, 16, 6, 5), (32, 8, 14, 6, 10), (26, 12, 24, 10, 16),
        (36, 12, 16, 10, 22), (36, 16, 16, 14, 32), (48, 16, 22, 14, 49),
    ];

    public static TheoryData<int> SquareIndexes() => Indexes(Squares.Length);

    public static TheoryData<int> RectangleIndexes() => Indexes(Rectangles.Length);

    private readonly DataMatrixEncoder _encoder = new();

    [Fact]
    public void Encode_IsoExample123456_Is10x10WithDigitPairCodewords()
    {
        var matrix = _encoder.Encode("123456").Matrix;

        Assert.Equal(10, matrix.Width);
        Assert.Equal(10, matrix.Height);
        var result = Decode(matrix);
        Assert.Equal("123456", result.Text);
        Assert.Equal([142, 164, 186], result.RawBytes);
        Assert.Equal(0, result.ResultMetadata[ResultMetadataType.ERRORS_CORRECTED]);
    }

    [Theory]
    [MemberData(nameof(SquareIndexes))]
    public void Encode_PicksSmallestSquareAtCapacityBoundary(int index)
    {
        var size = Squares[index];

        // One uppercase letter is one ASCII codeword.
        AssertSize(_encoder.Encode(Letters(size.Capacity)).Matrix, size.Width, size.Height);
        AssertSize(_encoder.Encode(new string('7', 2 * size.Capacity)).Matrix, size.Width, size.Height);

        if (index + 1 < Squares.Length)
        {
            var next = Squares[index + 1];
            AssertSize(_encoder.Encode(Letters(size.Capacity + 1)).Matrix, next.Width, next.Height);
            AssertSize(_encoder.Encode(new string('7', 2 * size.Capacity + 1)).Matrix, next.Width, next.Height);
        }
    }

    [Theory]
    [MemberData(nameof(SquareIndexes))]
    public void Encode_SquareFullAndPaddedRoundTripWithoutErrors(int index)
    {
        var size = Squares[index];
        AssertRoundTrip(_encoder, Letters(size.Capacity), size.Width, size.Height);

        var previous = index == 0 ? 0 : Squares[index - 1].Capacity;
        if (size.Capacity - 2 > previous) AssertRoundTrip(_encoder, Letters(size.Capacity - 2), size.Width, size.Height);
    }

    [Theory]
    [MemberData(nameof(SquareIndexes))]
    public void Encode_DrawsFinderAndClockPatternOnEveryRegion(int index) => AssertFinderPatterns(_encoder, Squares[index]);

    [Theory]
    [MemberData(nameof(RectangleIndexes))]
    public void Encode_Rectangle_PicksSizeRoundTripsAndDrawsPatterns(int index)
    {
        var encoder = new DataMatrixEncoder(DataMatrixShape.Rectangle);
        var size = Rectangles[index];

        AssertRoundTrip(encoder, Letters(size.Capacity), size.Width, size.Height);
        if (index + 1 < Rectangles.Length)
            AssertSize(encoder.Encode(Letters(size.Capacity + 1)).Matrix, Rectangles[index + 1].Width, Rectangles[index + 1].Height);
        AssertFinderPatterns(encoder, size);
    }

    [Theory]
    [InlineData(5, 12, 12)] // square wins the tie with 8x18
    [InlineData(9, 32, 8)]
    [InlineData(10, 32, 8)]
    [InlineData(11, 16, 16)]
    [InlineData(50, 32, 32)]
    public void Encode_Auto_PicksSmallestOfBothShapes(int letters, int width, int height)
    {
        AssertRoundTrip(new DataMatrixEncoder(DataMatrixShape.Auto), Letters(letters), width, height);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("A")]
    [InlineData("0123456789")]
    [InlineData("1234567890123456789012345678901234567890")]
    [InlineData("Hello, World! 123")]
    [InlineData("https://example.com/path?query=value&x=1#frag")]
    [InlineData("a1b22c333d4444 e55555")]
    [InlineData("\t\r\n\u0001 control \u001F\u007F")]
    [InlineData("Açaí, café, naïve, Æble, Straße, ÿ ±½ ©")]
    [InlineData("ééééééééééééééééééé 1234 ÀÁÂÃÄÅ x")]
    public void Encode_RoundTripsThroughZXing(string content) => AssertRoundTrip(_encoder, content);

    [Fact]
    public void Encode_AllLatin1Bytes_RoundTrip()
    {
        var bytes = new char[256];
        for (var i = 0; i < bytes.Length; i++) bytes[i] = (char)(255 - i);

        AssertRoundTrip(_encoder, new string(bytes));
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
        // Mixes digit runs, ASCII and high bytes so the ASCII/Base256 split changes along the content.
        var random = new Random(seed);
        var chars = new char[random.Next(1, 700)];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = (random.Next(3), i / 40 % 3) switch
            {
                (0, _) or (_, 0) => (char)('0' + random.Next(10)),
                (1, _) or (_, 1) => (char)random.Next(32, 127),
                _ => (char)random.Next(128, 256),
            };
        }

        AssertRoundTrip(_encoder, new string(chars));
    }

    [Theory]
    [InlineData("é", 10)] // Upper Shift: 2 codewords
    [InlineData("ééééé", 14)] // Base256: latch + length + 5 = 7 codewords; ASCII would need 10
    public void Encode_UsesShortestOfAsciiAndBase256(string content, int width)
    {
        AssertRoundTrip(_encoder, content, width, width);
    }

    [Fact]
    public void Encode_LongBase256Run_UsesTwoByteLengthAndFits144()
    {
        var chars = new char[1500];
        for (var i = 0; i < chars.Length; i++) chars[i] = (char)(128 + i % 128);

        AssertRoundTrip(_encoder, new string(chars), 144, 144);
    }

    [Fact]
    public void Encode_MaxCapacity144_RoundTrips()
    {
        AssertRoundTrip(_encoder, new string('5', 2 * 1558), 144, 144);
        AssertRoundTrip(_encoder, Letters(1550), 144, 144);
    }

    [Fact]
    public void Encode_NonLatin1_UsesUtf8Eci()
    {
        const string content = "Olá, 日本語! Привет 🎉";

        var result = Decode(_encoder.Encode(content).Matrix);

        Assert.Equal(content, result.Text);
        Assert.Equal(241, result.RawBytes[0]); // ECI
        Assert.Equal(27, result.RawBytes[1]); // 000026 = UTF-8
    }

    [Fact]
    public void Encode_Gs1_StartsWithFnc1AndMapsGroupSeparators()
    {
        const string content = "0109501101020917\u001D10ABC123\u001D21XYZ";

        var result = Decode(new DataMatrixEncoder(gs1: true).Encode(content).Matrix);

        Assert.Equal(232, result.RawBytes[0]);
        Assert.Equal("]d2", result.ResultMetadata[ResultMetadataType.SYMBOLOGY_IDENTIFIER]);
        Assert.Equal("\u001D" + content, result.Text); // ZXing reports the leading FNC1 as GS too
    }

    [Fact]
    public void Encode_Gs1_RejectsNonAscii()
    {
        Assert.Throws<InvalidBarcodeException>(() => new DataMatrixEncoder(gs1: true).Encode("10café"));
    }

    [Fact]
    public void Encode_ReturnsNoTextAndIsoQuietZone()
    {
        var symbol = _encoder.Encode("ABC");

        Assert.Null(symbol.Text);
        Assert.Equal(1, symbol.QuietZone);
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
    }

    [Theory]
    [InlineData(1559, 'A', "1559")]
    [InlineData(3117, '9', "1559")]
    [InlineData(100000, '9', "50000")]
    public void Encode_RejectsTooLongWithCapacity(int length, char c, string needed)
    {
        var ex = Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(new string(c, length)));

        Assert.Contains(needed, ex.Message);
        Assert.Contains("1558", ex.Message);
    }

    [Fact]
    public void Encode_RejectsHighBytesBeyondCapacity()
    {
        // 1556 Base256 bytes need latch + 2 length bytes: 1559 codewords.
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(new string('é', 1556)));
        AssertSize(_encoder.Encode(new string('é', 1555)).Matrix, 144, 144);
    }

    [Fact]
    public void Encode_Rectangle_RejectsBeyond49Codewords()
    {
        var ex = Assert.Throws<InvalidBarcodeException>(() => new DataMatrixEncoder(DataMatrixShape.Rectangle).Encode(Letters(50)));

        Assert.Contains("49", ex.Message);
    }

    [Fact]
    public void Encode_RejectsUnpairedSurrogate()
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode("ab\uD83Dcd"));
    }

    [Fact]
    public void Constructor_RejectsUnknownShape()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DataMatrixEncoder((DataMatrixShape)42));
    }

    private static TheoryData<int> Indexes(int count)
    {
        var data = new TheoryData<int>();
        for (var i = 0; i < count; i++) data.Add(i);
        return data;
    }

    private static string Letters(int count)
    {
        var chars = new char[count];
        for (var i = 0; i < count; i++) chars[i] = (char)('A' + i % 26);
        return new string(chars);
    }

    private static Result Decode(BarcodeMatrix matrix)
    {
        var result = ZXingDecoder.DecodeResult(matrix, BarcodeFormat.DATA_MATRIX, quietZone: 2);
        Assert.NotNull(result);
        return result;
    }

    private static void AssertSize(BarcodeMatrix matrix, int width, int height)
    {
        Assert.Equal((width, height), (matrix.Width, matrix.Height));
    }

    private static void AssertRoundTrip(DataMatrixEncoder encoder, string content, int width = 0, int height = 0)
    {
        var matrix = encoder.Encode(content).Matrix;
        if (width != 0) AssertSize(matrix, width, height);

        var result = Decode(matrix);
        Assert.Equal(content, result.Text);
        // Any correction would mean our Reed-Solomon or placement is off somewhere.
        Assert.Equal(0, result.ResultMetadata[ResultMetadataType.ERRORS_CORRECTED]);
    }

    // Each region: solid left column and bottom row, alternating top row and right column.
    private static void AssertFinderPatterns(DataMatrixEncoder encoder,
        (int Width, int Height, int RegionWidth, int RegionHeight, int Capacity) size)
    {
        var matrix = encoder.Encode(Letters(size.Capacity)).Matrix;
        AssertSize(matrix, size.Width, size.Height);

        var regionWidth = size.RegionWidth + 2;
        var regionHeight = size.RegionHeight + 2;
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                int rx = x % regionWidth, ry = y % regionHeight;
                bool? expected = ry == regionHeight - 1 || rx == 0 ? true
                    : ry == 0 ? x % 2 == 0
                    : rx == regionWidth - 1 ? ry % 2 == 1
                    : null;
                if (expected is { } dark) Assert.True(matrix[x, y] == dark, $"{size.Width}x{size.Height}: module ({x},{y}) should be {(dark ? "dark" : "light")}.");
            }
        }
    }
}
