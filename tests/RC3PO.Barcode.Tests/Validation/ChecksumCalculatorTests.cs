using System.Text;
using RC3PO.Barcode.Validation;

namespace RC3PO.Barcode.Tests.Validation;

public class ChecksumCalculatorTests
{
    [Theory]
    [InlineData("400638133393", 1)]
    [InlineData("590123412345", 7)]
    [InlineData("789100031550", 7)]
    [InlineData("000000000000", 0)]
    [InlineData("9638507", 4)] // EAN-8 96385074
    public void Gs1CheckDigit_ReturnsKnownCheckDigit(string digits, int expected)
    {
        Assert.Equal(expected, ChecksumCalculator.Gs1CheckDigit(digits.AsSpan()));
    }

    [Theory]
    [InlineData("001900000", 9)] // Banco do Brasil digitable line, field 1: 00190.00009
    [InlineData("8", 3)]         // 8*2 = 16 -> 1+6 = 7 -> 10-7 = 3
    public void Mod10Febraban_ReturnsKnownCheckDigit(string digits, int expected)
    {
        Assert.Equal(expected, ChecksumCalculator.Mod10Febraban(digits.AsSpan()));
    }

    [Theory]
    [InlineData("1", 9)]  // 1*2 = 2 -> 11-2 = 9
    [InlineData("0", 1)]  // remainder 0 -> 11 -> 1
    [InlineData("5", 1)]  // 5*2 = 10 -> 11-10 = 1
    [InlineData("9", 4)]  // 9*2 = 18 -> r 7 -> 4
    public void Mod11Febraban_MapsZeroTenAndElevenToOne(string digits, int expected)
    {
        Assert.Equal(expected, ChecksumCalculator.Mod11Febraban(digits.AsSpan()));
    }

    [Fact]
    public void Mod11Remainder_CyclesWeightsBackToTwo()
    {
        // from the right: 1*2 + 1*3 + ... + 1*9 + 1*2 = 44 + 2 = 46 -> 46 % 11 = 2
        Assert.Equal(2, ChecksumCalculator.Mod11Remainder("111111111".AsSpan()));
    }

    [Fact]
    public void Mod103_WeighsStartOnceAndDataByPosition()
    {
        // "PJJ123C" in Code B: 104 + 48*1 + 42*2 + 42*3 + 17*4 + 18*5 + 19*6 + 35*7 = 879 -> 879 % 103 = 55
        int[] values = [104, 48, 42, 42, 17, 18, 19, 35];

        Assert.Equal(55, ChecksumCalculator.Mod103(values));
    }

    [Fact]
    public void Crc16Ccitt_MatchesStandardCheckValue()
    {
        Assert.Equal(0x29B1, ChecksumCalculator.Crc16Ccitt(Encoding.ASCII.GetBytes("123456789")));
    }

    [Fact]
    public void Checksums_RejectNonDigits()
    {
        Assert.Throws<ArgumentException>(() => ChecksumCalculator.Mod10Febraban("12a".AsSpan()));
        Assert.Throws<ArgumentException>(() => ChecksumCalculator.Mod11Febraban("12a".AsSpan()));
    }
}
