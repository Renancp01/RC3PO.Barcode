using System.Text;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;
using ZXing.Aztec;

namespace RC3PO.Barcode.Tests.Encoders;

public class AztecEncoderTests
{
    private const string Pix =
        "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR" +
        "5913Fulano de Tal6008BRASILIA62070503***63041D3D";

    // ISO/IEC 24778 Table 1: full-range symbol side by layer count (reference grid lines included).
    private static readonly int[] FullSizes =
    [
        19, 23, 27, 31, 37, 41, 45, 49, 53, 57, 61, 67, 71, 75, 79, 83,
        87, 91, 95, 101, 105, 109, 113, 117, 121, 125, 131, 135, 139, 143, 147, 151,
    ];

    private static readonly Encoding Latin1 = Encoding.GetEncoding("ISO-8859-1");

    private readonly AztecEncoder _encoder = new();

    public static TheoryData<int> FullLayers()
    {
        var data = new TheoryData<int>();
        for (var layers = 1; layers <= 32; layers++) data.Add(layers);
        return data;
    }

    [Theory]
    [InlineData(1, 15)]
    [InlineData(2, 19)]
    [InlineData(3, 23)]
    [InlineData(4, 27)]
    public void Encode_CompactLayers_HaveIsoSizeAndRoundTrip(int layers, int size)
    {
        var result = AssertRoundTrip(new AztecEncoder(format: AztecFormat.Compact, layers: layers), "AZTEC 24778", size);

        AssertShape(result, compact: true, layers);
    }

    // Every word size (6, 8, 10, 12 bits) and Reed-Solomon field, and every reference grid layout.
    [Theory]
    [MemberData(nameof(FullLayers))]
    public void Encode_FullLayers_HaveIsoSizeAndRoundTrip(int layers)
    {
        var result = AssertRoundTrip(new AztecEncoder(format: AztecFormat.Full, layers: layers), "Full range 123", FullSizes[layers - 1]);

        AssertShape(result, compact: false, layers);
    }

    [Fact]
    public void Encode_SingleCharacter_IsSmallestCompactSymbol()
    {
        var result = AssertRoundTrip(_encoder, "A", 15);

        AssertShape(result, compact: true, layers: 1);
        Assert.Equal(1, Metadata(result).Datablocks);
    }

    // Digits cost D/L (5 bits) + 4 bits each; at 23% the data capacity is 60, 162, 288, 440 bits for compact 1-4,
    // then 512 (full 4) and 712 (full 5).
    [Theory]
    [InlineData(13, 15)]
    [InlineData(14, 19)]
    [InlineData(39, 19)]
    [InlineData(40, 23)]
    [InlineData(70, 23)]
    [InlineData(71, 27)]
    [InlineData(108, 27)]
    [InlineData(109, 31)]
    [InlineData(126, 31)]
    [InlineData(127, 37)]
    public void Encode_Auto_PicksSmallestSymbolAtCapacityBoundary(int digits, int size)
    {
        var result = AssertRoundTrip(_encoder, new string('7', digits), size);

        Assert.Equal(size <= 27, Metadata(result).Compact);
    }

    [Fact]
    public void Encode_Full_SkipsCompactSymbols()
    {
        AssertShape(AssertRoundTrip(new AztecEncoder(format: AztecFormat.Full), "A", 19), compact: false, layers: 1);
    }

    [Fact]
    public void Encode_FixedLayers_KeepsSizeForSmallContent()
    {
        var encoder = new AztecEncoder(format: AztecFormat.Full, layers: 10);

        AssertRoundTrip(encoder, "1", 57);
        AssertRoundTrip(encoder, Pix, 57);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, true)]
    [InlineData(5, false)]
    [InlineData(32, false)]
    public void Encode_DrawsBullseyeAndOrientationMarks(int layers, bool compact)
    {
        var encoder = new AztecEncoder(format: compact ? AztecFormat.Compact : AztecFormat.Full, layers: layers);
        var matrix = encoder.Encode("ORIENTATION").Matrix;
        var center = matrix.Width / 2;
        var radius = compact ? 5 : 7;

        // Dark squares at even distances from the center, light at odd ones, up to the mode message ring.
        for (var y = center - radius + 1; y < center + radius; y++)
        {
            for (var x = center - radius + 1; x < center + radius; x++)
            {
                var distance = Math.Max(Math.Abs(x - center), Math.Abs(y - center));
                Assert.True(matrix[x, y] == (distance % 2 == 0), $"bullseye module ({x},{y})");
            }
        }

        // Corners of the mode message ring: 3 dark modules top-left, 2 top-right, 1 bottom-right, none bottom-left.
        int near = center - radius, far = center + radius;
        (int X, int Y, bool Dark)[] marks =
        [
            (near, near, true), (near + 1, near, true), (near, near + 1, true),
            (far, near, true), (far, near + 1, true), (far - 1, near, false),
            (far, far - 1, true), (far, far, false), (far - 1, far, false),
            (near, far, false), (near + 1, far, false), (near, far - 1, false),
        ];
        foreach (var (x, y, dark) in marks) Assert.True(matrix[x, y] == dark, $"orientation module ({x},{y})");
    }

    [Theory]
    [InlineData(4, 1)]
    [InlineData(5, 3)]
    [InlineData(12, 5)] // 67x67: the outermost lines run through the outer layer, 1 module from the edge
    [InlineData(27, 9)]
    [InlineData(32, 9)]
    public void Encode_FullSymbol_DrawsReferenceGrid(int layers, int lines)
    {
        var matrix = new AztecEncoder(format: AztecFormat.Full, layers: layers).Encode("REFERENCE GRID").Matrix;
        var center = matrix.Width / 2;

        for (var line = 0; line < lines; line++)
        {
            var offset = (line + 1) / 2 * 16 * (line % 2 == 0 ? 1 : -1);
            for (var k = 0; k < matrix.Width; k++)
            {
                var dark = (k - center) % 2 == 0;
                Assert.True(matrix[center + offset, k] == dark, $"vertical grid line {offset}, module {k}");
                Assert.True(matrix[k, center + offset] == dark, $"horizontal grid line {offset}, module {k}");
            }
        }

        Assert.True((lines + 1) / 2 * 16 > center); // and no room for another pair
    }

    [Theory]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ")]
    [InlineData("abcdefghijklmnopqrstuvwxyz")]
    [InlineData("\u0001\u0002\u0007\b\t\n\u000B\f\r\u001B\u001C\u001D\u001E\u001F @\\^_`|~\u007F")]
    [InlineData("!\"#$%&'()*+,-./:;<=>?[]{}")]
    [InlineData("0123456789 ,.")]
    [InlineData("aBcDeFgHiJ")] // single upper case letters: U/S from Lower
    [InlineData("A1b2C3d4E5f6")]
    [InlineData("12:30 1.5, 2.5 3,4")] // Digit with punctuation shifts
    [InlineData("lower UPPER 123 mixed@~ punct!? end")]
    [InlineData("Hello, World. Ok: done.\r\nNext line\r\n")]
    [InlineData("a. b, c: d\r\ne")]
    [InlineData("\0\0\0 NUL bytes")]
    [InlineData("https://example.com/path?query=value&x=1#frag")]
    [InlineData("ÀÉÎÕÜ àéîõü ÿ ±½ © binary")]
    [InlineData(Pix)]
    public void Encode_ModeSwitching_RoundTripsNoLongerThanZXing(string content)
    {
        var result = AssertRoundTrip(_encoder, content);

        AssertNotLongerThanZXing(Latin1.GetBytes(content), result);
    }

    [Theory]
    [InlineData(": : : : : : ")] // ':' only exists in Punct: pairs cost 5 bits, singles 15
    [InlineData("\r\n\r\n\r\n\r\n\r\n\r\n\r\n\r\n")]
    [InlineData(". . . . . . . . . ")] // 9 pairs: Digit mode would need 77 bits
    [InlineData(", , , , , , , , , ")]
    public void Encode_PunctuationPairs_UseOneCode(string content)
    {
        // Latch to Punct (10 bits) + 5 bits per pair fits the 60 data bits of the smallest symbol; one code per
        // character would not.
        AssertRoundTrip(_encoder, content, 15);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(31)] // longest 5-bit length
    [InlineData(32)] // two short runs beat one 11-bit length
    [InlineData(62)]
    [InlineData(63)] // the 11-bit length wins from here
    [InlineData(200)]
    [InlineData(1000)]
    public void Encode_BinaryShiftRuns_RoundTripNoLongerThanZXing(int length)
    {
        var data = new byte[length + 4];
        data[0] = (byte)'A';
        for (var i = 1; i <= length; i++) data[i] = (byte)(0x80 + i % 0x80);
        "xyz"u8.CopyTo(data.AsSpan(length + 1));

        var result = AssertRoundTrip(_encoder, data);

        AssertNotLongerThanZXing(data, result);
    }

    [Fact]
    public void Encode_BinaryRunBeyond2078Bytes_ChainsBinaryShifts()
    {
        var data = new byte[2100];
        for (var i = 0; i < data.Length; i++) data[i] = (byte)(0x80 + i % 0x80);

        AssertRoundTrip(new AztecEncoder(errorCorrectionPercent: 5), data, 143);
    }

    [Fact]
    public void Encode_AllByteValues_RoundTripAsIs()
    {
        var data = new byte[256];
        for (var i = 0; i < data.Length; i++) data[i] = (byte)i;

        AssertRoundTrip(_encoder, data);
        Array.Reverse(data);
        AssertRoundTrip(_encoder, data);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Encode_RandomBytes_RoundTripNoLongerThanZXing(int seed)
    {
        var random = new Random(seed);
        var data = new byte[random.Next(1, 1200)];
        random.NextBytes(data);

        AssertNotLongerThanZXing(data, AssertRoundTrip(_encoder, data));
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
    public void Encode_RandomMixedText_RoundTripsNoLongerThanZXing(int seed)
    {
        // Runs of each character class, so every mode, shift, latch and Binary Shift gets exercised.
        const string upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ ", lower = "abcdefghijklmnopqrstuvwxyz ", digit = "0123456789 ,.",
            punct = "!\"#$%&'()*+,-./:;<=>?[]{}\r", mixed = "\u0001\t\n\u001B@\\^_`|~\u007F ";
        string[] classes = [upper, lower, digit, punct, mixed];
        var random = new Random(seed);
        var chars = new char[random.Next(1, 900)];
        var cls = 0;
        for (var i = 0; i < chars.Length; i++)
        {
            if (random.Next(6) == 0) cls = random.Next(classes.Length + 1);
            chars[i] = cls < classes.Length ? classes[cls][random.Next(classes[cls].Length)] : (char)random.Next(0x80, 0x100);
        }

        var content = new string(chars);
        AssertNotLongerThanZXing(Latin1.GetBytes(content), AssertRoundTrip(_encoder, content));
    }

    [Theory]
    [InlineData("Olá, 日本語! Привет 🎉")]
    [InlineData("€")]
    [InlineData("Ω≈ç√∫ ünïcödé 1234567890 ABC abc")]
    public void Encode_NonLatin1_UsesUtf8Eci(string content)
    {
        var result = AssertRoundTrip(_encoder, content);

        // P/S, FLG(n), n = 2, digits 2 and 6 (4 bits each, digit + 2): 00000 00000 010 0100 1000.
        Assert.Equal(0x00, result.RawBytes[0]);
        Assert.Equal(0x12, result.RawBytes[1]);
        Assert.Equal(0x40, result.RawBytes[2] & 0xF8);
    }

    [Fact]
    public void Encode_Latin1_HasNoEci()
    {
        var result = AssertRoundTrip(_encoder, "café");

        Assert.NotEqual(0x00, result.RawBytes[0]);
    }

    [Fact]
    public void Encode_BytesNeverGetEci()
    {
        var data = Encoding.UTF8.GetBytes("日本");

        var result = AssertRoundTrip(_encoder, data);
        Assert.NotEqual(0x00, result.RawBytes[0]);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(23)]
    [InlineData(50)]
    [InlineData(95)]
    public void Encode_ErrorCorrectionPercent_IsAtLeastRequested(int percent)
    {
        var result = AssertRoundTrip(new AztecEncoder(percent), Pix);

        // ZXing reports the check codewords' share of the symbol, as a string.
        Assert.True(int.Parse((string)result.ResultMetadata[ResultMetadataType.ERROR_CORRECTION_LEVEL]) >= percent);
    }

    [Fact]
    public void Encode_MoreErrorCorrection_NeedsLargerSymbol()
    {
        var sizes = new[] { 5, 23, 50, 95 }.Select(p => new AztecEncoder(p).Encode(Pix).Matrix.Width).ToArray();

        Assert.Equal([37, 41, 49, 139], sizes);
    }

    [Fact]
    public void Encode_LargestSymbolNearMaxCapacity_RoundTrips()
    {
        // 1278 data codewords of 12 bits = 15336 bits: D/L + 3832 digits = 15333 bits.
        AssertRoundTrip(_encoder, new string('7', 3832), 151);

        // B/S with 11-bit length + 1914 bytes = 15333 bits; 0xAA never needs bit stuffing.
        var data = new byte[1914];
        data.AsSpan().Fill(0xAA);
        AssertRoundTrip(_encoder, data, 151);
    }

    [Fact]
    public void Encode_RejectsBeyondMaxCapacity()
    {
        var digits = Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(new string('7', 3833)));
        Assert.Contains("15348", digits.Message); // 1279 codewords
        Assert.Contains("15336", digits.Message);

        var bytes = new byte[1915];
        bytes.AsSpan().Fill(0xAA);
        Assert.Contains("15336", Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(bytes)).Message);

        var huge = Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(new string('7', 1_000_000)));
        Assert.Contains("at least", huge.Message);
    }

    [Fact]
    public void Encode_Compact_RejectsBeyond4Layers()
    {
        var encoder = new AztecEncoder(format: AztecFormat.Compact);

        AssertRoundTrip(encoder, new string('7', 108), 27);
        Assert.Contains("440", Assert.Throws<InvalidBarcodeException>(() => encoder.Encode(new string('7', 109))).Message);
    }

    [Fact]
    public void Encode_FixedLayers_RejectsContentThatDoesNotFit()
    {
        var encoder = new AztecEncoder(format: AztecFormat.Compact, layers: 1);

        AssertRoundTrip(encoder, new string('7', 13), 15);
        var ex = Assert.Throws<InvalidBarcodeException>(() => encoder.Encode(new string('7', 14)));
        Assert.Contains("1-layer compact", ex.Message);
        Assert.Contains("60", ex.Message);
    }

    [Fact]
    public void Encode_ReturnsNoTextAndOneModuleQuietZone()
    {
        var symbol = _encoder.Encode("ABC");

        Assert.Null(symbol.Text);
        Assert.Equal(1, symbol.QuietZone);
    }

    [Fact]
    public void Encode_RejectsNullAndEmpty()
    {
        Assert.Throws<ArgumentNullException>(() => _encoder.Encode((string)null!));
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(""));
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void Encode_RejectsUnpairedSurrogate()
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode("ab\uD83Dcd"));
    }

    [Theory]
    [InlineData(4, AztecFormat.Auto, 0)]
    [InlineData(96, AztecFormat.Auto, 0)]
    [InlineData(23, (AztecFormat)42, 0)]
    [InlineData(23, AztecFormat.Compact, 5)]
    [InlineData(23, AztecFormat.Full, 33)]
    [InlineData(23, AztecFormat.Full, -1)]
    public void Constructor_RejectsOutOfRangeOptions(int percent, AztecFormat format, int layers)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AztecEncoder(percent, format, layers));
    }

    [Fact]
    public void Constructor_RejectsFixedLayersWithAutoFormat()
    {
        Assert.Throws<ArgumentException>(() => new AztecEncoder(layers: 2));
    }

    private static AztecResultMetadata Metadata(Result result) =>
        (AztecResultMetadata)result.ResultMetadata[ResultMetadataType.AZTEC_EXTRA_METADATA];

    private static void AssertShape(Result result, bool compact, int layers)
    {
        var metadata = Metadata(result);
        Assert.Equal(compact, metadata.Compact);
        Assert.Equal(layers, metadata.Layers);
    }

    // ZXing searches every encoder state exhaustively; at the same layer count (same word size) we must not need
    // more data codewords.
    private static void AssertNotLongerThanZXing(byte[] data, Result result)
    {
        var metadata = Metadata(result);
        var zxing = ZXing.Aztec.Internal.Encoder.encode(data, 0, metadata.Compact ? -metadata.Layers : metadata.Layers);
        Assert.True(metadata.Datablocks <= zxing.CodeWords, $"{metadata.Datablocks} data codewords, ZXing needs {zxing.CodeWords}.");
    }

    private static Result Decode(BarcodeMatrix matrix)
    {
        var result = ZXingDecoder.DecodeResult(matrix, BarcodeFormat.AZTEC, quietZone: 2);
        Assert.NotNull(result);
        // Any correction would mean our Reed-Solomon or placement is off somewhere.
        Assert.Equal(0, result.ResultMetadata[ResultMetadataType.ERRORS_CORRECTED]);
        return result;
    }

    private static Result AssertRoundTrip(AztecEncoder encoder, string content, int size = 0)
    {
        var matrix = encoder.Encode(content).Matrix;
        if (size != 0) Assert.Equal((size, size), (matrix.Width, matrix.Height));

        var result = Decode(matrix);
        Assert.Equal(content, result.Text);
        return result;
    }

    // ZXing reads Binary Shift bytes without ECI as ISO-8859-1, one char per byte.
    private static Result AssertRoundTrip(AztecEncoder encoder, byte[] data, int size = 0)
    {
        var matrix = encoder.Encode(data).Matrix;
        if (size != 0) Assert.Equal((size, size), (matrix.Width, matrix.Height));

        var result = Decode(matrix);
        Assert.Equal(Latin1.GetString(data), result.Text);
        return result;
    }
}
