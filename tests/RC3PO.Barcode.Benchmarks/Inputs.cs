using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Benchmarks;

/// <summary>One fixed input per scenario, and the pixel size every library is asked to produce.</summary>
public static class Inputs
{
    public const string Ean13 = "590123412345";
    public const string Code128 = "RC3PO-2026-ABC123";
    public const string Pix =
        "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***63041D3D";

    /// <summary>Pixels per module for every raster output.</summary>
    public const int Scale = 2;

    /// <summary>1D bar height in modules (100 px at scale 2).</summary>
    public const int BarHeight = 50;

    // Libraries that take a pixel size get ours: symbol + quiet zone, times the scale.
    public static readonly (int Width, int Height) Ean13Pixels = Size(BarcodeType.Ean13, Ean13);
    public static readonly (int Width, int Height) Code128Pixels = Size(BarcodeType.Code128, Code128);

    private static (int, int) Size(BarcodeType type, string content)
    {
        var symbol = BarcodeBuilder.Create(content, type).Symbol;
        return ((symbol.Matrix.Width + 2 * symbol.QuietZone) * Scale, BarHeight * Scale);
    }
}
