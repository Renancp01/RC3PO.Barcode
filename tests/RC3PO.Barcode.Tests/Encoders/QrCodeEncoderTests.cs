using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class QrCodeEncoderTests
{
    private const string Pix =
        "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR" +
        "5913Fulano de Tal6008BRASILIA62070503***63041D3D";

    public static TheoryData<QrErrorCorrectionLevel, int> AllVersionsAndLevels()
    {
        var data = new TheoryData<QrErrorCorrectionLevel, int>();
        foreach (var level in Levels)
        {
            for (var version = 1; version <= 40; version++) data.Add(level, version);
        }

        return data;
    }

    private static readonly QrErrorCorrectionLevel[] Levels =
        [QrErrorCorrectionLevel.L, QrErrorCorrectionLevel.M, QrErrorCorrectionLevel.Q, QrErrorCorrectionLevel.H];

    // Exercises every block layout and Reed-Solomon generator: ZXing must decode with zero corrections.
    [Theory]
    [MemberData(nameof(AllVersionsAndLevels))]
    public void Encode_EveryVersionAndLevel_HasIsoSizeAndRoundTrips(QrErrorCorrectionLevel level, int version)
    {
        var symbol = new QrCodeEncoder(level, version).Encode("HELLO 1");

        Assert.Equal(21 + 4 * (version - 1), symbol.Matrix.Width);
        Assert.Equal(symbol.Matrix.Width, symbol.Matrix.Height);
        AssertDecodes(symbol, "HELLO 1", level);
    }

    // ISO/IEC 18004 table 7 capacities for version 1.
    [Theory]
    [InlineData(QrErrorCorrectionLevel.L, '7', 41)]
    [InlineData(QrErrorCorrectionLevel.M, '7', 34)]
    [InlineData(QrErrorCorrectionLevel.Q, '7', 27)]
    [InlineData(QrErrorCorrectionLevel.H, '7', 17)]
    [InlineData(QrErrorCorrectionLevel.L, 'Z', 25)]
    [InlineData(QrErrorCorrectionLevel.M, 'Z', 20)]
    [InlineData(QrErrorCorrectionLevel.Q, 'Z', 16)]
    [InlineData(QrErrorCorrectionLevel.H, 'Z', 10)]
    [InlineData(QrErrorCorrectionLevel.L, 'z', 17)]
    [InlineData(QrErrorCorrectionLevel.M, 'z', 14)]
    [InlineData(QrErrorCorrectionLevel.Q, 'z', 11)]
    [InlineData(QrErrorCorrectionLevel.H, 'z', 7)]
    public void Encode_PicksVersion2OneCharacterPastVersion1Capacity(QrErrorCorrectionLevel level, char c, int capacity)
    {
        var encoder = new QrCodeEncoder(level);
        var full = new string(c, capacity);
        var over = new string(c, capacity + 1);

        var fullSymbol = encoder.Encode(full);
        var overSymbol = encoder.Encode(over);

        Assert.Equal(21, fullSymbol.Matrix.Width);
        Assert.Equal(25, overSymbol.Matrix.Width);
        AssertDecodes(fullSymbol, full, level);
        AssertDecodes(overSymbol, over, level);
    }

    // ISO/IEC 18004 table 7 capacities for version 40.
    [Theory]
    [InlineData(QrErrorCorrectionLevel.L, '7', 7089)]
    [InlineData(QrErrorCorrectionLevel.M, '7', 5596)]
    [InlineData(QrErrorCorrectionLevel.Q, '7', 3993)]
    [InlineData(QrErrorCorrectionLevel.H, '7', 3057)]
    [InlineData(QrErrorCorrectionLevel.L, 'Z', 4296)]
    [InlineData(QrErrorCorrectionLevel.M, 'Z', 3391)]
    [InlineData(QrErrorCorrectionLevel.Q, 'Z', 2420)]
    [InlineData(QrErrorCorrectionLevel.H, 'Z', 1852)]
    [InlineData(QrErrorCorrectionLevel.L, 'z', 2953)]
    [InlineData(QrErrorCorrectionLevel.M, 'z', 2331)]
    [InlineData(QrErrorCorrectionLevel.Q, 'z', 1663)]
    [InlineData(QrErrorCorrectionLevel.H, 'z', 1273)]
    public void Encode_MaxCapacityFitsVersion40AndOneMoreIsRejected(QrErrorCorrectionLevel level, char c, int capacity)
    {
        var encoder = new QrCodeEncoder(level);
        var content = Varied(c, capacity);

        var symbol = encoder.Encode(content);

        Assert.Equal(177, symbol.Matrix.Width);
        AssertDecodes(symbol, content, level);
        var ex = Assert.Throws<InvalidBarcodeException>(() => encoder.Encode(content + c));
        Assert.Contains($"at most {capacity} ", ex.Message);
    }

    [Theory]
    [InlineData("0123456789012345678901234567890123456789", 0x1)] // numeric
    [InlineData("HTTPS://EXAMPLE.COM/A-B $%*+./:", 0x2)] // alphanumeric
    [InlineData("https://example.com/?q=1", 0x4)] // byte, no ECI for ASCII
    [InlineData("Olá, ação — 漢字 🙂", 0x7)] // ECI 26 then UTF-8 bytes
    public void Encode_ChoosesDensestModeAndEciOnlyForNonAscii(string content, int firstModeIndicator)
    {
        foreach (var level in Levels)
        {
            var result = AssertDecodes(new QrCodeEncoder(level).Encode(content), content, level);
            Assert.Equal(firstModeIndicator, result.RawBytes[0] >> 4);
        }
    }

    [Fact]
    public void Encode_Utf8ContentDeclaresEci26()
    {
        var result = AssertDecodes(new QrCodeEncoder().Encode("漢字"), "漢字", QrErrorCorrectionLevel.M);

        Assert.Equal(0x71, result.RawBytes[0]); // ECI mode 0111, then designator 26 = 0001 1010
        Assert.Equal(0xA4, result.RawBytes[1]); // designator low nibble, then byte mode 0100
    }

    [Theory]
    [InlineData(QrErrorCorrectionLevel.L)]
    [InlineData(QrErrorCorrectionLevel.M)]
    [InlineData(QrErrorCorrectionLevel.Q)]
    [InlineData(QrErrorCorrectionLevel.H)]
    public void Encode_PixPayloadRoundTrips(QrErrorCorrectionLevel level)
    {
        AssertDecodes(new QrCodeEncoder(level).Encode(Pix), Pix, level);
    }

    [Fact]
    public void Encode_LongTextNearVersion20RoundTrips()
    {
        var content = string.Concat(Enumerable.Repeat(Pix, 4));

        var symbol = new QrCodeEncoder(QrErrorCorrectionLevel.Q).Encode(content);

        Assert.InRange(symbol.Matrix.Width, 17 + 4 * 18, 17 + 4 * 22);
        AssertDecodes(symbol, content, QrErrorCorrectionLevel.Q);
    }

    // ISO/IEC 18004 Annex I: "01234567" at 1-M.
    [Fact]
    public void Encode_MatchesIsoAnnexDataCodewords()
    {
        byte[] expected = [0x10, 0x20, 0x0C, 0x56, 0x61, 0x80, 0xEC, 0x11, 0xEC, 0x11, 0xEC, 0x11, 0xEC, 0x11, 0xEC, 0x11];

        var symbol = new QrCodeEncoder(QrErrorCorrectionLevel.M).Encode("01234567");

        Assert.Equal(21, symbol.Matrix.Width);
        Assert.Equal(expected, AssertDecodes(symbol, "01234567", QrErrorCorrectionLevel.M).RawBytes);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(40)]
    public void Encode_DrawsFinderSeparatorTimingAndDarkModule(int version)
    {
        var m = new QrCodeEncoder(minVersion: version).Encode("A").Matrix;
        var size = m.Width;

        foreach (var (ox, oy) in new[] { (0, 0), (size - 7, 0), (0, size - 7) })
        {
            for (var y = 0; y < 7; y++)
            {
                for (var x = 0; x < 7; x++)
                {
                    var ring = Math.Max(Math.Abs(x - 3), Math.Abs(y - 3));
                    Assert.Equal(ring != 2, m[ox + x, oy + y]);
                }
            }
        }

        for (var i = 0; i < 8; i++)
        {
            Assert.False(m[i, 7]); // separators of the top-left finder
            Assert.False(m[7, i]);
            Assert.False(m[size - 1 - i, 7]);
            Assert.False(m[i, size - 8]);
        }

        for (var i = 8; i < size - 8; i++)
        {
            Assert.Equal(i % 2 == 0, m[i, 6]);
            Assert.Equal(i % 2 == 0, m[6, i]);
        }

        Assert.True(m[8, size - 8]);
    }

    [Fact]
    public void Encode_Version7DrawsVersionInformation()
    {
        const int versionInfo = 0x07C94; // ISO/IEC 18004 Annex D, version 7

        var m = new QrCodeEncoder(minVersion: 7).Encode("A").Matrix;
        var size = m.Width;

        for (var i = 0; i < 18; i++)
        {
            var bit = (versionInfo >> i & 1) == 1;
            Assert.Equal(bit, m[size - 11 + i % 3, i / 3]); // top-right block
            Assert.Equal(bit, m[i / 3, size - 11 + i % 3]); // bottom-left block
        }
    }

    [Fact]
    public void Encode_ReturnsNoTextAndIsoQuietZone()
    {
        var symbol = new QrCodeEncoder().Encode("hello");

        Assert.Null(symbol.Text);
        Assert.Equal(4, symbol.QuietZone);
        Assert.Equal(QrCodeEncoder.QuietZone, symbol.QuietZone);
    }

    [Fact]
    public void Encode_IsDeterministic()
    {
        var a = new QrCodeEncoder().Encode(Pix).Matrix;
        var b = new QrCodeEncoder().Encode(Pix).Matrix;

        for (var y = 0; y < a.Height; y++) Assert.True(a.Row(y).SequenceEqual(b.Row(y)));
    }

    [Fact]
    public void Encode_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => new QrCodeEncoder().Encode((string)null!));
    }

    [Fact]
    public void Encode_RejectsEmpty()
    {
        Assert.Throws<InvalidBarcodeException>(() => new QrCodeEncoder().Encode(""));
    }

    [Fact]
    public void Encode_RejectsLoneSurrogate()
    {
        // Built in code: xUnit would mangle a lone surrogate in InlineData.
        var ex = Assert.Throws<InvalidBarcodeException>(() => new QrCodeEncoder().Encode("a" + '\uD800'));
        Assert.Contains("surrogate", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(41)]
    public void Constructor_RejectsVersionOutOfRange(int version)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new QrCodeEncoder(minVersion: version));
    }

    [Fact]
    public void Constructor_RejectsUnknownLevel()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new QrCodeEncoder((QrErrorCorrectionLevel)4));
    }

    [Fact]
    public void Builder_AcceptsQrEncoder()
    {
        var svg = BarcodeBuilder.Create(Pix, new QrCodeEncoder(QrErrorCorrectionLevel.H)).ToSvg();

        Assert.StartsWith("<svg", svg);
    }

    [Fact]
    public void Encode_PixPayloadUsesMixedModesAndFitsVersion7AtM()
    {
        // Byte mode alone needs version 8 (49x49); the digit runs in numeric mode bring it down to 7 (45x45).
        var symbol = new QrCodeEncoder(QrErrorCorrectionLevel.M).Encode(Pix);

        Assert.Equal(45, symbol.Matrix.Width);
        AssertDecodes(symbol, Pix, QrErrorCorrectionLevel.M);
    }

    [Fact]
    public void Encode_DigitRunInsideTextMakesASmallerSymbolThanByteModeAlone()
    {
        var mixed = new QrCodeEncoder().Encode("pedido=" + new string('7', 60));
        var allBytes = new QrCodeEncoder().Encode("pedido=" + new string('x', 60));

        Assert.True(mixed.Matrix.Width < allBytes.Matrix.Width, $"{mixed.Matrix.Width} vs {allBytes.Matrix.Width}");
        AssertDecodes(mixed, "pedido=" + new string('7', 60), QrErrorCorrectionLevel.M);
    }

    // Segment boundaries in every combination: digits, uppercase, lowercase, accents, CJK and surrogate pairs.
    [Fact]
    public void Encode_RandomMixedContentRoundTripsWithoutCorrections()
    {
        string[] pieces = ["0", "12", "345", "67890", "A", "BC", "DEF-", " $%", "a", "xy", "é", "ção", "漢", "🙂", "/:", "9"];
        var random = new Random(2026);
        for (var i = 0; i < 400; i++)
        {
            var text = new System.Text.StringBuilder();
            var parts = 1 + random.Next(30);
            for (var p = 0; p < parts; p++) text.Append(pieces[random.Next(pieces.Length)]);
            var level = Levels[i % 4];

            AssertDecodes(new QrCodeEncoder(level).Encode(text.ToString()), text.ToString(), level);
        }
    }

    private static Result AssertDecodes(BarcodeSymbol symbol, string expected, QrErrorCorrectionLevel level)
    {
        var result = ZXingDecoder.DecodeResult(symbol.Matrix, BarcodeFormat.QR_CODE, quietZone: 4);

        Assert.NotNull(result);
        Assert.Equal(expected, result.Text);
        Assert.Equal(level.ToString(), result.ResultMetadata[ResultMetadataType.ERROR_CORRECTION_LEVEL]);
        Assert.Equal(0, result.ResultMetadata[ResultMetadataType.ERRORS_CORRECTED]);
        return result;
    }

    // Same mode as a run of c, but not one repeated character, so the decoder sees realistic data.
    private static string Varied(char c, int length)
    {
        var alphabet = c switch
        {
            '7' => "0123456789",
            'Z' => "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:",
            _ => "abcdefghijklmnopqrstuvwxyz",
        };
        var chars = new char[length];
        for (var i = 0; i < length; i++) chars[i] = alphabet[i * 7 % alphabet.Length];
        return new string(chars);
    }
}
