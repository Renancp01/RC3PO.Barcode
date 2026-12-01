using System.Text;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Renderers;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Renderers;

public class BmpRendererTests
{
    private readonly BmpRenderer _renderer = new();
    private readonly BarcodeSymbol _ean = new Ean13Encoder().Encode("590123412345");

    [Fact]
    public void Render_WritesFileAndInfoHeaders()
    {
        var bytes = _renderer.Render(_ean, new BarcodeOptions { Scale = 2, QuietZone = 11 });

        Assert.Equal("BM", Encoding.ASCII.GetString(bytes, 0, 2));
        Assert.Equal(bytes.Length, Int32(bytes, 2));
        Assert.Equal(0, Int32(bytes, 6)); // reserved
        Assert.Equal(62, Int32(bytes, 10)); // 14 + 40 + 2 colors * 4
        Assert.Equal(40, Int32(bytes, 14));
        Assert.Equal(234, Int32(bytes, 18));
        Assert.Equal(120, Int32(bytes, 22)); // positive: bottom-up
        Assert.Equal(1, Int16(bytes, 26)); // planes
        Assert.Equal(1, Int16(bytes, 28)); // bits per pixel
        Assert.Equal(0, Int32(bytes, 30)); // BI_RGB
        Assert.Equal(32 * 120, Int32(bytes, 34)); // 234 px = 30 bytes, padded to 32
        Assert.Equal(2, Int32(bytes, 46));
        Assert.Equal(62 + 32 * 120, bytes.Length);
    }

    [Fact]
    public void Render_ColorTableIsBackgroundThenForegroundAsBgrWithoutAlpha()
    {
        var options = new BarcodeOptions { Foreground = new BarcodeColor(0x12, 0x34, 0x56, 100), Background = new BarcodeColor(0xAA, 0xBB, 0xCC) };

        var bytes = _renderer.Render(_ean, options);

        Assert.Equal(new byte[] { 0xCC, 0xBB, 0xAA, 0, 0x56, 0x34, 0x12, 0 }, bytes.AsSpan(54, 8).ToArray());
    }

    [Fact]
    public void Render_StoresRowsBottomUpPaddedToFourBytes()
    {
        // 3 x 2 modules at 1 px: row 0 "##.", row 1 "..#"; each row is one data byte plus three padding bytes.
        var matrix = new BarcodeMatrix(3, 2, [true, true, false, false, false, true]);

        var bytes = _renderer.Render(new BarcodeSymbol(matrix, null, 0), new BarcodeOptions { QuietZone = 0, Scale = 1 });

        Assert.Equal(new byte[] { 0b0010_0000, 0, 0, 0, 0b1100_0000, 0, 0, 0 }, bytes.AsSpan(62).ToArray());
    }

    [Fact]
    public void Render_PixelsMatchModules()
    {
        var matrix = new BarcodeMatrix(3, 2, [true, false, true, false, true, true]);

        var bmp = Bmp.Decode(_renderer.Render(new BarcodeSymbol(matrix, null, 0), new BarcodeOptions { QuietZone = 1, Scale = 3 }));

        Assert.Equal((15, 12), (bmp.Width, bmp.Height));
        for (var y = 0; y < bmp.Height; y++)
        {
            for (var x = 0; x < bmp.Width; x++)
            {
                int mx = x / 3 - 1, my = y / 3 - 1;
                var dark = mx >= 0 && mx < matrix.Width && my >= 0 && my < matrix.Height && matrix[mx, my];
                Assert.True(dark == bmp.IsDark(x, y), $"pixel {x},{y}");
            }
        }
    }

    [Fact]
    public void Render_RotatedEan13WithTextIsReadable()
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, Rotation = BarcodeRotation.Clockwise270 };

        var bmp = Bmp.Decode(_renderer.Render(_ean, options));

        // Glyph pixels exist beside the bars (text band on the right after a 270 turn).
        Assert.Contains(Enumerable.Range(0, bmp.Height), y => bmp.IsDark(bmp.Width - 4, y));
        Assert.Equal("5901234123457", ZXingDecoder.DecodeImage(bmp.Width, bmp.Height, bmp.IsDark, BarcodeFormat.EAN_13, tryHarder: true));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Render_Ean13IsReadableByZXing(int scale)
    {
        var bmp = Bmp.Decode(_renderer.Render(_ean, new BarcodeOptions { Scale = scale, QuietZone = 11 }));

        Assert.Equal("5901234123457", ZXingDecoder.DecodeImage(bmp.Width, bmp.Height, bmp.IsDark, BarcodeFormat.EAN_13));
    }

    [Fact]
    public void Render_RejectsLogos()
    {
        var qr = new QrCodeEncoder(QrErrorCorrectionLevel.H).Encode("https://example.com");
        var logo = new BarcodeLogo([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A], 0.2);

        Assert.Throws<NotSupportedException>(() => _renderer.Render(qr, new BarcodeOptions { Logo = logo }));
    }

    private static int Int32(byte[] b, int o) => b[o] | b[o + 1] << 8 | b[o + 2] << 16 | b[o + 3] << 24;

    private static int Int16(byte[] b, int o) => b[o] | b[o + 1] << 8;

    /// <summary>Reads the 1-bit bottom-up BMPs the renderer writes. "Dark" means color index 1 (foreground).</summary>
    private sealed class Bmp
    {
        private byte[] _bytes = [];
        private int _stride, _offset;

        public int Width { get; private set; }

        public int Height { get; private set; }

        public bool IsDark(int x, int y) => (_bytes[_offset + (Height - 1 - y) * _stride + (x >> 3)] >> (7 - (x & 7)) & 1) == 1;

        public static Bmp Decode(byte[] bytes)
        {
            Assert.Equal(1, Int16(bytes, 28));
            var bmp = new Bmp { _bytes = bytes, Width = Int32(bytes, 18), Height = Int32(bytes, 22), _offset = Int32(bytes, 10) };
            bmp._stride = (bmp.Width + 31) / 32 * 4;
            Assert.Equal(bmp._offset + bmp._stride * bmp.Height, bytes.Length);
            return bmp;
        }
    }
}
