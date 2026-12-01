using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class Itf14EncoderTests
{
    private readonly Itf14Encoder _encoder = new();

    [Fact]
    public void Encode_CalculatesCheckDigit()
    {
        var symbol = _encoder.Encode("1001234500001");

        Assert.Equal("10012345000017", symbol.Text);
        Assert.Equal(10, symbol.QuietZone);
    }

    [Fact]
    public void Encode_MatchesInterleaved2Of5WithWideRatio3()
    {
        Assert.Equal(MatrixBits.ToBits(new Interleaved2Of5Encoder(wideRatio: 3).Encode("10012345000017").Matrix),
            MatrixBits.ToBits(_encoder.Encode("10012345000017").Matrix));
    }

    [Fact]
    public void Encode_RejectsWrongCheckDigit()
    {
        var ex = Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode("10012345000018"));
        Assert.Contains("check digit", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("123456789012")]
    [InlineData("123456789012345")]
    [InlineData("100123450000A")]
    public void Encode_RejectsInvalidContent(string content)
    {
        Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(content));
    }

    [Fact]
    public void Encode_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => _encoder.Encode(null!));
    }

    [Theory]
    [InlineData("1001234500001", "10012345000017")]
    [InlineData("15400141288763", "15400141288763")]
    [InlineData("0000000000000", "00000000000000")]
    public void Encode_RoundTripsThroughZXing(string content, string expected)
    {
        Assert.Equal(expected, ZXingDecoder.Decode(_encoder.Encode(content).Matrix, BarcodeFormat.ITF, quietZone: 10));
    }
}
