using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class CodabarEncoderTests
{
    [Fact]
    public void Encode_MatchesReferencePattern()
    {
        // A = nnWWnWn, 1 = nnnnWWn, 2 = nnnWnnW, B = nWnWnnW, narrow gap between characters.
        const string expected = "1011100010001" + "0" + "10101110001" + "0" + "10100010111" + "0" + "1000100010111";

        var symbol = new CodabarEncoder().Encode("12");

        Assert.Equal(expected, MatrixBits.ToBits(symbol.Matrix));
        Assert.Equal("12", symbol.Text);
        Assert.Equal(10, symbol.QuietZone);
    }

    [Fact]
    public void Encode_UsesConfiguredStartAndStop()
    {
        var hints = new Dictionary<DecodeHintType, object> { [DecodeHintType.RETURN_CODABAR_START_END] = true };

        var result = ZXingDecoder.DecodeResult(new CodabarEncoder('C', 'D').Encode("40156").Matrix,
            BarcodeFormat.CODABAR, quietZone: 10, extraHints: hints);

        Assert.Equal("C40156D", result?.Text);
    }

    [Theory]
    [InlineData('E')]
    [InlineData('a')]
    [InlineData('*')]
    public void Constructor_RejectsInvalidStartStop(char c)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CodabarEncoder(start: c));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CodabarEncoder(stop: c));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1")] // neither ZXing nor zxing-cpp reads a single data character
    [InlineData("$")]
    [InlineData("A123B")]
    [InlineData("12X4")]
    public void Encode_RejectsInvalidContent(string content)
    {
        Assert.Throws<InvalidBarcodeException>(() => new CodabarEncoder().Encode(content));
    }

    [Fact]
    public void Encode_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => new CodabarEncoder().Encode(null!));
    }

    [Theory]
    [InlineData("40156")]
    [InlineData("0123456789")]
    [InlineData("-$:/.+")]
    [InlineData("31117013206375")]
    public void Encode_RoundTripsThroughZXingWithoutStartStop(string content)
    {
        // ZXing strips the start/stop characters unless RETURN_CODABAR_START_END is set.
        Assert.Equal(content, ZXingDecoder.Decode(new CodabarEncoder().Encode(content).Matrix, BarcodeFormat.CODABAR, quietZone: 10));
    }
}
