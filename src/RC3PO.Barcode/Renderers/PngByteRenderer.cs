using System.Buffers;
using System.IO.Compression;
using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Renderers;

/// <summary>
/// PNG raster without dependencies: 1-bit indexed color (index 0 = background, 1 = foreground), so any pair of
/// colors, including alpha (tRNS), costs one bit per pixel. Pixel size = layout size * <see cref="BarcodeOptions.Scale"/>,
/// rounded; every edge is snapped independently, so bar widths stay exact multiples of an integer scale.
/// Text uses a built-in 5x7 bitmap font (<see cref="BarcodeOptions.FontFamily"/> is ignored).
/// </summary>
public sealed class PngByteRenderer : IBarcodeRenderer<byte[]>
{
    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>Renders <paramref name="symbol"/> as a 1-bit PNG image.</summary>
    /// <param name="symbol">The symbol to draw.</param>
    /// <param name="options">Size, colors, text, rotation and logo settings.</param>
    /// <returns>The bytes of the PNG file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="symbol"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="options"/> has a <see cref="BarcodeOptions.Logo"/>; this format cannot draw one.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The image would be too large for a PNG file.</exception>
    public byte[] Render(BarcodeSymbol symbol, BarcodeOptions options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        RenderFormat.RejectLogo(options, "PNG");
        var layout = BarcodeLayout.Compute(symbol, options);
        var scale = options.Scale;
        var width = MonochromeRaster.Pixels(layout.Width, scale);
        var height = MonochromeRaster.Pixels(layout.Height, scale);
        var stride = 1 + (width + 7) / 8; // filter byte + 1 bit per pixel
        if ((long)stride * height > int.MaxValue / 2)
            throw new ArgumentOutOfRangeException(nameof(options), $"{width}x{height} pixels is too large for a PNG buffer.");

        // Zeroed: filter type 0 on every scanline and every pixel on the background index. Only lives in this call.
        var length = stride * height;
        var pixels = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            // Black on white is written as 1-bit grayscale, where 0 is black: start all white (1) and clear the bars,
            // so no inversion pass is needed. Every other color pair uses the palette: start 0, set the bars.
            var blackOnWhite = IsOpaque(options.Foreground, 0) && IsOpaque(options.Background, 255);
            if (blackOnWhite) pixels.AsSpan(0, length).Fill(0xFF);
            else Array.Clear(pixels, 0, length);
            for (var row = 0; row < length; row += stride) pixels[row] = 0; // filter type None
            var canvas = new MonochromeRaster.Canvas(pixels, origin: 1, stride, width, height, clearBars: blackOnWhite);
            MonochromeRaster.Draw(layout, canvas, scale);

            return Encode(canvas, length, options.Background, options.Foreground);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(pixels);
        }
    }

    private static byte[] Encode(MonochromeRaster.Canvas canvas, int length, BarcodeColor background, BarcodeColor foreground)
    {
        // Opaque black and white (the default) fit 1-bit grayscale, which needs no PLTE chunk: 18 bytes smaller.
        var grayscale = (IsOpaque(foreground, 0) && IsOpaque(background, 255)) || (IsOpaque(foreground, 255) && IsOpaque(background, 0));

        var idat = Compress(canvas.Pixels, length);
        var idatLength = (int)idat.Length;
        var hasAlpha = !grayscale && (background.A != 255 || foreground.A != 255);

        var png = new byte[Signature.Length + (12 + 13) + (grayscale ? 0 : 12 + 6) + (hasAlpha ? 12 + 2 : 0) + (12 + idatLength) + 12];
        Buffer.BlockCopy(Signature, 0, png, 0, Signature.Length);
        var offset = Signature.Length;

        var data = offset + 8;
        WriteUInt32(png, data, (uint)canvas.Width);
        WriteUInt32(png, data + 4, (uint)canvas.Height);
        png[data + 8] = 1; // bit depth
        png[data + 9] = grayscale ? (byte)0 : (byte)3; // grayscale or indexed; compression, filter and interlace stay 0
        offset = FinishChunk(png, offset, "IHDR", 13);
        if (grayscale) return FinishImage(png, offset, idat, idatLength);

        data = offset + 8;
        png[data] = background.R;
        png[data + 1] = background.G;
        png[data + 2] = background.B;
        png[data + 3] = foreground.R;
        png[data + 4] = foreground.G;
        png[data + 5] = foreground.B;
        offset = FinishChunk(png, offset, "PLTE", 6);

        if (hasAlpha)
        {
            png[offset + 8] = background.A;
            png[offset + 9] = foreground.A;
            offset = FinishChunk(png, offset, "tRNS", 2);
        }

        return FinishImage(png, offset, idat, idatLength);
    }

    private static byte[] FinishImage(byte[] png, int offset, MemoryStream idat, int idatLength)
    {
        Buffer.BlockCopy(idat.GetBuffer(), 0, png, offset + 8, idatLength);
        offset = FinishChunk(png, offset, "IDAT", idatLength);

        FinishChunk(png, offset, "IEND", 0);
        return png;
    }

    private static bool IsOpaque(BarcodeColor color, byte gray) => color.A == 255 && color.R == gray && color.G == gray && color.B == gray;

    // Data must already sit at offset + 8; writes length, type and CRC around it and returns the next chunk offset.
    private static int FinishChunk(byte[] png, int offset, string type, int length)
    {
        WriteUInt32(png, offset, (uint)length);
        for (var i = 0; i < 4; i++) png[offset + 4 + i] = (byte)type[i];
        var crc = Crc32(png, offset + 4, length + 4);
        WriteUInt32(png, offset + 8 + length, crc);
        return offset + 12 + length;
    }

    // zlib stream (RFC 1950): DeflateStream writes only the raw deflate body, so header and Adler-32 are added here.
    private static MemoryStream Compress(byte[] raw, int length)
    {
        // Most symbols deflate to well under an eighth (1D far less); a QR grows the stream once at most.
        var zlib = new MemoryStream(length / 8 + 64);
        zlib.WriteByte(0x78);
        zlib.WriteByte(0x9C);
        using (var deflate = new DeflateStream(zlib, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(raw, 0, length);
        }

        var adler = Adler32(raw, length);
        zlib.WriteByte((byte)(adler >> 24));
        zlib.WriteByte((byte)(adler >> 16));
        zlib.WriteByte((byte)(adler >> 8));
        zlib.WriteByte((byte)adler);
        return zlib;
    }

    private static uint Adler32(byte[] data, int length)
    {
        const uint mod = 65521;
        const int nmax = 5552; // largest block before the sums can overflow 32 bits
        uint a = 1, b = 0;
        var i = 0;
        while (i < length)
        {
            var end = Math.Min(length, i + nmax);
            for (; i < end; i++)
            {
                a += data[i];
                b += a;
            }

            a %= mod;
            b %= mod;
        }

        return b << 16 | a;
    }

    internal static uint Crc32(byte[] data, int offset, int count)
    {
        var crc = 0xFFFFFFFFu;
        for (var i = offset; i < offset + count; i++)
        {
            crc = CrcTable[(crc ^ data[i]) & 0xFF] ^ crc >> 8;
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ c >> 1 : c >> 1;
            table[n] = c;
        }

        return table;
    }

    private static void WriteUInt32(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }
}
