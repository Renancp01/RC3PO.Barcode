using System.IO.Compression;
using System.Text;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Renderers;
using RC3PO.Barcode.Tests.Support;
using ZXing;
using ZXing.Common;

namespace RC3PO.Barcode.Tests.Renderers;

public class PngByteRendererTests
{
    private readonly PngByteRenderer _renderer = new();
    private readonly BarcodeSymbol _ean = new Ean13Encoder().Encode("590123412345");

    [Fact]
    public void Render_WritesSignatureAndPixelSizeFromLayoutTimesScale()
    {
        var png = Png.Decode(_renderer.Render(_ean, new BarcodeOptions { Scale = 2, QuietZone = 11, BarHeight = 50, FontSize = 9 }));

        // 117 x 60 modules, as in the SVG renderer
        Assert.Equal(234, png.Width);
        Assert.Equal(120, png.Height);
    }

    [Fact]
    public void Render_ChunksAreWellFormedWithValidCrc()
    {
        var png = Png.Decode(_renderer.Render(_ean, new BarcodeOptions()));

        Assert.Equal(["IHDR", "IDAT", "IEND"], png.ChunkTypes); // black on white: grayscale, no palette
        Assert.Equal(1, png.BitDepth);
        Assert.Equal(0, png.ColorType);
    }

    [Fact]
    public void Render_WhiteOnBlackIsGrayscaleWithoutInversion()
    {
        var matrix = new BarcodeMatrix(3, 1, [true, false, true]);
        var options = new BarcodeOptions { QuietZone = 0, BarHeight = 1, Scale = 1, ShowText = false, Foreground = BarcodeColor.White, Background = BarcodeColor.Black };

        var png = Png.Decode(_renderer.Render(new BarcodeSymbol(matrix, null, 0), options));

        Assert.Equal(0, png.ColorType);
        png.ForegroundIsBlack = false;
        Assert.Equal("#.#", png.Row(0)); // bars are the white (1) samples
    }

    [Fact]
    public void Render_OtherColorsKeepThePalette()
    {
        var png = Png.Decode(_renderer.Render(_ean, new BarcodeOptions { Foreground = new BarcodeColor(0x12, 0x34, 0x56) }));

        Assert.Equal(["IHDR", "PLTE", "IDAT", "IEND"], png.ChunkTypes);
        Assert.Equal(3, png.ColorType);
    }

    [Fact]
    public void Render_TwoDimensionalPixelsMatchModules()
    {
        var matrix = new BarcodeMatrix(3, 2, [true, false, true, false, true, true]);
        var options = new BarcodeOptions { QuietZone = 1, Scale = 3 };

        var png = Png.Decode(_renderer.Render(new BarcodeSymbol(matrix, null, 0), options));

        Assert.Equal(15, png.Width);
        Assert.Equal(12, png.Height);
        for (var y = 0; y < png.Height; y++)
        {
            for (var x = 0; x < png.Width; x++)
            {
                int mx = x / 3 - 1, my = y / 3 - 1;
                var dark = mx >= 0 && mx < matrix.Width && my >= 0 && my < matrix.Height && matrix[mx, my];
                Assert.True(dark == png.IsDark(x, y), $"pixel {x},{y}");
            }
        }
    }

    [Fact]
    public void Render_IntegerScaleKeepsBarWidthsExact()
    {
        var matrix = new BarcodeMatrix(5, 1, [true, true, true, false, true]);
        var options = new BarcodeOptions { QuietZone = 0, BarHeight = 2, Scale = 2, ShowText = false };

        var png = Png.Decode(_renderer.Render(new BarcodeSymbol(matrix, null, 0), options));

        Assert.Equal(10, png.Width);
        Assert.Equal(4, png.Height);
        for (var y = 0; y < png.Height; y++)
        {
            Assert.Equal("######..##", png.Row(y));
        }
    }

    [Fact]
    public void Render_DrawsBitmapGlyphCenteredOnBaseline()
    {
        var matrix = new BarcodeMatrix(10, 1, new bool[10]);
        var options = new BarcodeOptions { QuietZone = 0, BarHeight = 1, FontSize = 10, Scale = 1 };

        // 1 px per font unit; '-' is a single row 3 units above the baseline (canvas bottom, y = 12)
        var png = Png.Decode(_renderer.Render(new BarcodeSymbol(matrix, "-", 0), options));

        Assert.Equal(12, png.Height);
        for (var y = 0; y < png.Height; y++)
        {
            Assert.Equal(y == 8 ? "...#####.." : "..........", png.Row(y));
        }
    }

    [Fact]
    public void Render_PaletteCarriesColorsAndTransparency()
    {
        var options = new BarcodeOptions
        {
            Foreground = new BarcodeColor(0x12, 0x34, 0x56, 200),
            Background = BarcodeColor.Transparent,
        };

        var png = Png.Decode(_renderer.Render(_ean, options));

        Assert.Equal(["IHDR", "PLTE", "tRNS", "IDAT", "IEND"], png.ChunkTypes);
        Assert.Equal(new byte[] { 0, 0, 0, 0x12, 0x34, 0x56 }, png.Palette);
        Assert.Equal(new byte[] { 0, 200 }, png.Transparency);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Render_Ean13IsReadableByZXing(int scale)
    {
        var options = new BarcodeOptions { Scale = scale, QuietZone = 11 };

        var png = Png.Decode(_renderer.Render(_ean, options));

        var gray = new byte[png.Width * png.Height];
        for (var y = 0; y < png.Height; y++)
        {
            for (var x = 0; x < png.Width; x++) gray[y * png.Width + x] = png.IsDark(x, y) ? (byte)0 : (byte)255;
        }

        var hints = new Dictionary<DecodeHintType, object>
        {
            [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { BarcodeFormat.EAN_13 },
        };
        var source = new RGBLuminanceSource(gray, png.Width, png.Height, RGBLuminanceSource.BitmapFormat.Gray8);
        var result = new MultiFormatReader().decode(new BinaryBitmap(new HybridBinarizer(source)), hints);

        Assert.Equal("5901234123457", result?.Text);
    }

    [Theory]
    [InlineData(BarcodeRotation.Clockwise90)]
    [InlineData(BarcodeRotation.UpsideDown)]
    [InlineData(BarcodeRotation.Clockwise270)]
    public void Render_RotationTurnsThePixelsExactly(BarcodeRotation rotation)
    {
        var qr = new QrCodeEncoder().Encode("https://example.com/rotate");
        var straight = Png.Decode(_renderer.Render(qr, new BarcodeOptions { Scale = 3 }));

        var turned = Png.Decode(_renderer.Render(qr, new BarcodeOptions { Scale = 3, Rotation = rotation }));

        int w = straight.Width, h = straight.Height;
        Assert.Equal(rotation == BarcodeRotation.UpsideDown ? (w, h) : (h, w), (turned.Width, turned.Height));
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var (tx, ty) = rotation switch
                {
                    BarcodeRotation.Clockwise90 => (h - 1 - y, x),
                    BarcodeRotation.UpsideDown => (w - 1 - x, h - 1 - y),
                    _ => (y, w - 1 - x),
                };
                Assert.True(straight.IsDark(x, y) == turned.IsDark(tx, ty), $"pixel {x},{y}");
            }
        }
    }

    [Fact]
    public void Render_RotatedQrIsReadableByZXing()
    {
        const string content = "https://example.com/produto/12345";
        var png = Png.Decode(_renderer.Render(new QrCodeEncoder().Encode(content), new BarcodeOptions { Scale = 3, Rotation = BarcodeRotation.Clockwise90 }));

        Assert.Equal(content, ZXingDecoder.DecodeImage(png.Width, png.Height, png.IsDark, BarcodeFormat.QR_CODE));
    }

    [Fact]
    public void Render_RotatedEan13IsReadableByZXingTryHarder()
    {
        var options = new BarcodeOptions { Scale = 2, QuietZone = 11, Rotation = BarcodeRotation.Clockwise90 };

        var png = Png.Decode(_renderer.Render(_ean, options));

        Assert.Equal((120, 234), (png.Width, png.Height));
        Assert.Equal("5901234123457", ZXingDecoder.DecodeImage(png.Width, png.Height, png.IsDark, BarcodeFormat.EAN_13, tryHarder: true));
    }

    [Fact]
    public void Render_RotatesBitmapGlyphsAroundTheTextAnchor()
    {
        var matrix = new BarcodeMatrix(10, 1, new bool[10]);
        var options = new BarcodeOptions { QuietZone = 0, BarHeight = 1, FontSize = 10, Scale = 1, Rotation = BarcodeRotation.Clockwise90 };

        // The '-' row 3 units above the baseline (bottom edge) becomes a column 3 px from the left edge.
        var png = Png.Decode(_renderer.Render(new BarcodeSymbol(matrix, "-", 0), options));

        Assert.Equal((12, 10), (png.Width, png.Height));
        for (var y = 0; y < png.Height; y++)
        {
            Assert.Equal(y is >= 3 and < 8 ? "...#........" : "............", png.Row(y));
        }
    }

    [Fact]
    public void Render_MarginGrowsCanvasByTwiceMarginTimesScale()
    {
        var matrix = new BarcodeMatrix(2, 2, [true, false, false, false]);
        var options = new BarcodeOptions { QuietZone = 0, Scale = 2, Margin = 1 };

        var png = Png.Decode(_renderer.Render(new BarcodeSymbol(matrix, null, 0), options));

        Assert.Equal((8, 8), (png.Width, png.Height));
        string blank = "........", bar = "..##....";
        Assert.Equal([blank, blank, bar, bar, blank, blank, blank, blank], Enumerable.Range(0, 8).Select(png.Row));
    }

    [Fact]
    public void Render_IgnoresFontFamily()
    {
        Assert.Equal(_renderer.Render(_ean, new BarcodeOptions()), _renderer.Render(_ean, new BarcodeOptions { FontFamily = "serif" }));
    }

    /// <summary>
    /// Minimal reader for the 1-bit PNGs the renderer writes (indexed, or grayscale for black and white); checks CRCs
    /// and the zlib wrapper. "Dark" means foreground: palette index 1, or the grayscale sample of the foreground.
    /// </summary>
    private sealed class Png
    {
        private byte[] _raw = [];
        private int _stride;

        public int Width { get; private set; }

        public int Height { get; private set; }

        public int BitDepth { get; private set; }

        public int ColorType { get; private set; }

        public byte[] Palette { get; private set; } = [];

        public byte[]? Transparency { get; private set; }

        public List<string> ChunkTypes { get; } = [];

        // Grayscale is only written for black/white; black-on-white stores the bars as 0 (black).
        public bool ForegroundIsBlack { get; set; } = true;

        public bool IsDark(int x, int y)
        {
            var bit = _raw[y * _stride + 1 + (x >> 3)] >> (7 - (x & 7)) & 1;
            return ColorType == 0 && ForegroundIsBlack ? bit == 0 : bit == 1;
        }

        public string Row(int y)
        {
            var row = new StringBuilder(Width);
            for (var x = 0; x < Width; x++) row.Append(IsDark(x, y) ? '#' : '.');
            return row.ToString();
        }

        public static Png Decode(byte[] bytes)
        {
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, bytes.AsSpan(0, 8).ToArray());

            var png = new Png();
            var idat = new MemoryStream();
            var offset = 8;
            while (offset < bytes.Length)
            {
                var length = ReadUInt32(bytes, offset);
                var type = Encoding.ASCII.GetString(bytes, offset + 4, 4);
                var data = bytes.AsSpan(offset + 8, length).ToArray();
                Assert.Equal(Crc32(bytes.AsSpan(offset + 4, length + 4)), (uint)ReadUInt32(bytes, offset + 8 + length));
                png.ChunkTypes.Add(type);

                switch (type)
                {
                    case "IHDR":
                        png.Width = ReadUInt32(data, 0);
                        png.Height = ReadUInt32(data, 4);
                        png.BitDepth = data[8];
                        png.ColorType = data[9];
                        Assert.Equal(new byte[] { 0, 0, 0 }, data.AsSpan(10, 3).ToArray());
                        break;
                    case "PLTE": png.Palette = data; break;
                    case "tRNS": png.Transparency = data; break;
                    case "IDAT": idat.Write(data, 0, data.Length); break;
                }

                offset += 12 + length;
            }

            Assert.Equal(bytes.Length, offset);
            Assert.Equal("IEND", png.ChunkTypes[png.ChunkTypes.Count - 1]);

            var zlib = idat.ToArray();
            Assert.Equal(0x78, zlib[0]);
            Assert.Equal(0, (zlib[0] << 8 | zlib[1]) % 31);
            using var inflate = new DeflateStream(new MemoryStream(zlib, 2, zlib.Length - 6), CompressionMode.Decompress);
            var raw = new MemoryStream();
            inflate.CopyTo(raw);
            png._raw = raw.ToArray();
            png._stride = 1 + (png.Width + 7) / 8;

            Assert.Equal(png._stride * png.Height, png._raw.Length);
            Assert.Equal((uint)ReadUInt32(zlib, zlib.Length - 4), Adler32(png._raw));
            for (var y = 0; y < png.Height; y++) Assert.Equal(0, png._raw[y * png._stride]); // filter type None
            return png;
        }

        private static int ReadUInt32(byte[] b, int o) => b[o] << 24 | b[o + 1] << 16 | b[o + 2] << 8 | b[o + 3];

        // Bitwise on purpose: independent of the renderer's table-driven implementation.
        private static uint Crc32(ReadOnlySpan<byte> data)
        {
            var crc = 0xFFFFFFFFu;
            foreach (var b in data)
            {
                crc ^= b;
                for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ crc >> 1 : crc >> 1;
            }

            return ~crc;
        }

        private static uint Adler32(byte[] data)
        {
            uint a = 1, b = 0;
            foreach (var d in data)
            {
                a = (a + d) % 65521;
                b = (b + a) % 65521;
            }

            return b << 16 | a;
        }
    }
}
