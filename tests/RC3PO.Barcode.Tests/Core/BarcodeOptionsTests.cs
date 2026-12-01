using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Tests.Core;

public class BarcodeOptionsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Scale_RejectsNonPositiveOrNonFinite(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BarcodeOptions { Scale = value });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(double.NaN)]
    public void BarHeight_RejectsNonPositiveOrNonFinite(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BarcodeOptions { BarHeight = value });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(double.NaN)]
    public void FontSize_RejectsNonPositiveOrNonFinite(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BarcodeOptions { FontSize = value });
    }

    [Fact]
    public void QuietZone_RejectsNegative()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BarcodeOptions { QuietZone = -1 });
    }

    [Fact]
    public void QuietZone_AllowsZero()
    {
        Assert.Equal(0, new BarcodeOptions { QuietZone = 0 }.QuietZone);
    }

    [Fact]
    public void Margin_RejectsNegativeAndDefaultsToZero()
    {
        Assert.Equal(0, new BarcodeOptions().Margin);
        Assert.Throws<ArgumentOutOfRangeException>(() => new BarcodeOptions { Margin = -1 });
    }

    [Theory]
    [InlineData(45)]
    [InlineData(-90)]
    [InlineData(360)]
    public void Rotation_RejectsAnglesThatAreNotQuarterTurns(int degrees)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BarcodeOptions { Rotation = (BarcodeRotation)degrees });
    }

    [Fact]
    public void FontFamily_DefaultsToMonospaceAndRejectsEmpty()
    {
        Assert.Equal("monospace", new BarcodeOptions().FontFamily);
        Assert.Throws<ArgumentNullException>(() => new BarcodeOptions { FontFamily = null! });
        Assert.Throws<ArgumentException>(() => new BarcodeOptions { FontFamily = " " });
    }

    [Fact]
    public void Builder_WithMethodsValidateToo()
    {
        var builder = BarcodeBuilder.Create("590123412345", BarcodeType.Ean13);

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithScale(0));
    }
}
