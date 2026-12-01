using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Tests.Support;

public static class MatrixBits
{
    /// <summary>First row as '1' (dark) and '0' (light).</summary>
    public static string ToBits(BarcodeMatrix matrix)
    {
        var chars = new char[matrix.Width];
        for (var x = 0; x < matrix.Width; x++) chars[x] = matrix[x, 0] ? '1' : '0';
        return new string(chars);
    }
}
