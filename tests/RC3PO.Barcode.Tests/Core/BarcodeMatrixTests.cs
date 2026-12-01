using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Tests.Core;

public class BarcodeMatrixTests
{
    [Fact]
    public void Indexer_ReadsModulesInRowMajorOrder()
    {
        var matrix = new BarcodeMatrix(3, 2, [true, false, false, false, false, true]);

        Assert.Equal(3, matrix.Width);
        Assert.Equal(2, matrix.Height);
        Assert.True(matrix[0, 0]);
        Assert.False(matrix[1, 0]);
        Assert.True(matrix[2, 1]);
    }

    [Fact]
    public void Constructor_RejectsModuleCountThatDoesNotMatchSize()
    {
        Assert.Throws<ArgumentException>(() => new BarcodeMatrix(3, 2, new bool[5]));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-1, 1)]
    public void Constructor_RejectsNonPositiveSize(int width, int height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BarcodeMatrix(width, height, []));
    }
}
