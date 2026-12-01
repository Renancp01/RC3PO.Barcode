using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using ZXing;
using RC3PO.Barcode.Tests.Support;

namespace RC3PO.Barcode.Tests;

/// <summary>Encodes with RC3PO.Barcode and decodes with ZXing.Net to prove real scanners can read the output.</summary>
public class ScannerCompatibilityTests
{
    [Theory]
    [InlineData("590123412345", "5901234123457")]
    [InlineData("4006381333931", "4006381333931")]
    [InlineData("789100031550", "7891000315507")]
    [InlineData("000000000000", "0000000000000")]
    public void Ean13_IsReadableByZXing(string content, string expectedText)
    {
        var symbol = new Ean13Encoder().Encode(content);

        Assert.Equal(expectedText, Decode(symbol, BarcodeFormat.EAN_13));
    }

    // The first digit is encoded only through left-half parity, so every value 0-9 needs its own check.
    [Theory]
    [InlineData('0')]
    [InlineData('1')]
    [InlineData('2')]
    [InlineData('3')]
    [InlineData('4')]
    [InlineData('5')]
    [InlineData('6')]
    [InlineData('7')]
    [InlineData('8')]
    [InlineData('9')]
    public void Ean13_EveryFirstDigitParityIsReadableByZXing(char firstDigit)
    {
        var content = firstDigit + "23456789012";

        var text = Decode(new Ean13Encoder().Encode(content), BarcodeFormat.EAN_13);

        Assert.NotNull(text);
        Assert.Equal(content, text.Substring(0, 12)); // ZXing verifies the check digit itself
    }

    private static string? Decode(BarcodeSymbol symbol, BarcodeFormat format) => ZXingDecoder.Decode(symbol.Matrix, format);
}
