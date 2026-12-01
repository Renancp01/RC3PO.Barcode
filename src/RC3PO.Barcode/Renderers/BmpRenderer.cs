using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Renderers;

/// <summary>
/// Uncompressed Windows BMP without dependencies: 1 bit per pixel (BITMAPINFOHEADER) with a two-entry color table,
/// index 0 = background and 1 = foreground; rows bottom-up, padded to 4 bytes. Same pixels as
/// <see cref="PngByteRenderer"/> (shared rasterizer and 5x7 font; <see cref="BarcodeOptions.FontFamily"/> is ignored).
/// </summary>
/// <remarks>The BMP color table has no alpha: both colors are written opaque and their alpha is ignored.</remarks>
public sealed class BmpRenderer : IBarcodeRenderer<byte[]>
{
    private const int FileHeaderSize = 14;
    private const int InfoHeaderSize = 40;
    private const int PixelOffset = FileHeaderSize + InfoHeaderSize + 2 * 4;

    /// <summary>Renders <paramref name="symbol"/> as a 1-bit BMP file.</summary>
    /// <param name="symbol">The symbol to draw.</param>
    /// <param name="options">Size, colors, text, rotation and logo settings.</param>
    /// <returns>The bytes of the BMP file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="symbol"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="options"/> has a <see cref="BarcodeOptions.Logo"/>; this format cannot draw one.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The image would be too large for a BMP file.</exception>
    public byte[] Render(BarcodeSymbol symbol, BarcodeOptions options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        RenderFormat.RejectLogo(options, "BMP");
        var layout = BarcodeLayout.Compute(symbol, options);
        var scale = options.Scale;
        var width = MonochromeRaster.Pixels(layout.Width, scale);
        var height = MonochromeRaster.Pixels(layout.Height, scale);
        var stride = (int)((width + 31L) / 32 * 4);
        if ((long)stride * height > int.MaxValue - PixelOffset)
            throw new ArgumentOutOfRangeException(nameof(options), $"{width}x{height} pixels is too large for a BMP file.");

        // Rasterized straight into the file: a new array is all background (index 0), padding included.
        var imageSize = stride * height;
        var bmp = new byte[PixelOffset + imageSize];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        WriteInt32(bmp, 2, bmp.Length);
        WriteInt32(bmp, 10, PixelOffset);
        WriteInt32(bmp, 14, InfoHeaderSize);
        WriteInt32(bmp, 18, width);
        WriteInt32(bmp, 22, height); // positive: bottom-up rows
        bmp[26] = 1; // planes
        bmp[28] = 1; // bits per pixel; compression (30) stays BI_RGB = 0
        WriteInt32(bmp, 34, imageSize);
        WriteInt32(bmp, 46, 2); // colors used
        WriteInt32(bmp, 50, 2); // colors important
        WriteColor(bmp, 54, options.Background);
        WriteColor(bmp, 58, options.Foreground);

        // Last row of the file is the top of the image: start there and step backwards.
        var canvas = new MonochromeRaster.Canvas(bmp, PixelOffset + (height - 1) * stride, -stride, width, height, clearBars: false);
        MonochromeRaster.Draw(layout, canvas, scale);
        return bmp;
    }

    // RGBQUAD: blue, green, red, reserved.
    private static void WriteColor(byte[] bmp, int offset, BarcodeColor color)
    {
        bmp[offset] = color.B;
        bmp[offset + 1] = color.G;
        bmp[offset + 2] = color.R;
    }

    private static void WriteInt32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)value;
        buffer[offset + 1] = (byte)(value >> 8);
        buffer[offset + 2] = (byte)(value >> 16);
        buffer[offset + 3] = (byte)(value >> 24);
    }
}
