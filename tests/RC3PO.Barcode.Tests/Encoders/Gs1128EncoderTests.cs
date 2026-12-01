using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

public class Gs1128EncoderTests
{
    private const string StartC = "11010011100";
    private const string Fnc1 = "11110101110";

    private readonly Gs1128Encoder _encoder = new();

    [Fact]
    public void Encode_StartsWithStartCThenFnc1()
    {
        var matrix = _encoder.Encode("(01)09501101530003").Matrix;

        // START C, FNC1, 8 digit pairs, check, stop
        Assert.Equal(StartC + Fnc1, ToBits(matrix).Substring(0, 22));
        Assert.Equal((1 + 1 + 8 + 1) * 11 + 13, matrix.Width);
    }

    [Theory]
    [InlineData("(01)09501101530003(17)250101(10)ABC123", "0109501101530003172501011" + "0ABC123")]
    [InlineData("(10)ABC123(17)250101", "10ABC123\u001D17250101")]
    [InlineData("(21)12345(10)AB-1(3103)000750", "2112345\u001D10AB-1\u001D3103000750")]
    [InlineData("(00)106141411234567897", "00106141411234567897")]
    [InlineData("(02)09501101530003(37)24(400)PO-1", "0209501101530003" + "3724\u001D400PO-1")]
    [InlineData("(414)5412345000013(8200)http://x.io", "4145412345000013" + "8200http://x.io")]
    public void Encode_IsReadableByZXingAsGs1(string content, string expectedData)
    {
        var matrix = _encoder.Encode(content).Matrix;

        // ASSUME_GS1: ZXing reports the leading FNC1 as "]C1" and every separator FNC1 as GS.
        var gs1 = ZXingDecoder.DecodeResult(matrix, BarcodeFormat.CODE_128,
            extraHints: new Dictionary<DecodeHintType, object> { [DecodeHintType.ASSUME_GS1] = true });
        Assert.NotNull(gs1);
        Assert.Equal("]C1" + expectedData, gs1.Text);

        // Without the hint, ZXing drops FNC1 characters entirely.
        Assert.Equal(expectedData.Replace("\u001D", ""), ZXingDecoder.Decode(matrix, BarcodeFormat.CODE_128));
    }

    [Fact]
    public void Encode_ReturnsParenthesizedTextAndQuietZone10()
    {
        const string content = "(01)09501101530003(17)250101(10)ABC123";

        var symbol = _encoder.Encode(content);

        Assert.Equal(content, symbol.Text);
        Assert.Equal(10, symbol.QuietZone);
        Assert.Empty(symbol.TextSegments);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("01)09501101530003", "start with")]
    [InlineData("(01", "Unclosed")]
    [InlineData("(1)23", "2 to 4 digits")]
    [InlineData("(12345)1", "2 to 4 digits")]
    [InlineData("(A1)1", "2 to 4 digits")]
    [InlineData("(10)", "no data")]
    [InlineData("(01)09501101530004", "check digit")]
    [InlineData("(00)106141411234567890", "check digit")]
    [InlineData("(414)5412345000010", "check digit")]
    [InlineData("(01)0950110153000", "exactly 14 digits")]
    [InlineData("(17)25010A", "exactly 6 digits")]
    [InlineData("(20)123", "exactly 2 digits")]
    [InlineData("(310)000750", "must have 4 digits")]
    [InlineData("(017)09501101530003", "must have 2 digits")]
    [InlineData("(10)AB#1", "GS1 character set")]
    [InlineData("(400)PO 1", "GS1 character set")]
    [InlineData("(10)abé", "GS1 character set")]
    [InlineData("(10)12345678901234567890(21)12345678901234567890(30)123", "at most 48")]
    public void Encode_RejectsInvalidInput(string content, string message)
    {
        var ex = Assert.Throws<InvalidBarcodeException>(() => _encoder.Encode(content));
        Assert.Contains(message, ex.Message);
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
