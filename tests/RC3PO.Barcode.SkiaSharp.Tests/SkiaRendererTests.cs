using System.Runtime.InteropServices;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using SkiaSharp;
using ZXing;
using ZXing.Common;

namespace RC3PO.Barcode.SkiaSharp.Tests;

public class SkiaRendererTests
{
    private const string Ean = "590123412345";

    [Fact]
    public void ToSkiaPng_WritesPngSignature()
    {
        var png = BarcodeBuilder.Create(Ean, BarcodeType.Ean13).ToSkiaPng();

        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A }, png.Take(8).ToArray());
    }

    [Fact]
    public void ToSkiaJpeg_WritesJpegSignature()
    {
        var jpeg = BarcodeBuilder.Create(Ean, BarcodeType.Ean13).ToSkiaJpeg(80);

        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF }, jpeg.Take(3).ToArray());
    }

    [Fact]
    public void ToSkiaWebp_WritesWebpSignature()
    {
        var webp = BarcodeBuilder.Create(Ean, BarcodeType.Ean13).ToSkiaWebp();

        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(webp, 0, 4));
        Assert.Equal("WEBP", System.Text.Encoding.ASCII.GetString(webp, 8, 4));
    }

    [Theory]
    [InlineData(101)]
    [InlineData(-1)]
    public void ToSkiaJpeg_RejectsQualityOutOfRange(int quality) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => BarcodeBuilder.Create(Ean, BarcodeType.Ean13).ToSkiaJpeg(quality));

    [Theory]
    // EAN-13: 95 + 2*11 = 117 modules wide; 50 bars + 1 gap + 9 text = 60 modules high
    [InlineData(2, 234, 120)]
    [InlineData(1.5, 176, 90)] // 175.5 rounds away from zero
    public void Render_SizesBitmapFromLayoutTimesScale(double scale, int width, int height)
    {
        using var bitmap = BarcodeBuilder.Create(Ean, BarcodeType.Ean13).WithScale(scale).ToSkiaBitmap();

        Assert.Equal(width, bitmap.Width);
        Assert.Equal(height, bitmap.Height);
    }

    [Fact]
    public void Render_FillsExactlyTheDarkModulePixels()
    {
        var symbol = new BarcodeSymbol(new BarcodeMatrix(5, 1, [true, true, false, false, true]), null, 0);
        var foreground = new BarcodeColor(200, 0, 0);
        var background = new BarcodeColor(0, 0, 255);
        var options = new BarcodeOptions
        {
            Scale = 3, QuietZone = 1, BarHeight = 2, Foreground = foreground, Background = background,
        };

        using var bitmap = new SkiaRenderer().Render(symbol, options);

        // 7 modules x 2 modules at 3 px each; modules 1-2 and 5 are dark (quiet zone = module 0 and 6)
        Assert.Equal(21, bitmap.Width);
        Assert.Equal(6, bitmap.Height);
        bool[] darkModules = [false, true, true, false, false, true, false];
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var expected = darkModules[x / 3] ? foreground : background;
                Assert.Equal(new SKColor(expected.R, expected.G, expected.B, expected.A), bitmap.GetPixel(x, y));
            }
        }
    }

    [Fact]
    public void Render_KeepsColorAlpha()
    {
        var options = new BarcodeOptions
        {
            Foreground = new BarcodeColor(0, 0, 0, 128), Background = BarcodeColor.Transparent, QuietZone = 1, ShowText = false,
        };

        using var bitmap = new SkiaRenderer().Render(new Ean13Encoder().Encode(Ean), options);

        Assert.Equal(0, bitmap.GetPixel(0, 0).Alpha);
        Assert.Equal(128, bitmap.GetPixel(2, 0).Alpha); // first guard bar starts at module 1 = pixel 2
    }

    [Theory]
    [InlineData(BarcodeRotation.Clockwise90)]
    [InlineData(BarcodeRotation.UpsideDown)]
    [InlineData(BarcodeRotation.Clockwise270)]
    public void Render_RotationTurnsTheBars(BarcodeRotation rotation)
    {
        // 5 x 2 modules at 3 px, dark modules 1-2 and 5 of 7 (quiet zone 1); no text.
        var symbol = new BarcodeSymbol(new BarcodeMatrix(5, 1, [true, true, false, false, true]), null, 0);
        var options = new BarcodeOptions { Scale = 3, QuietZone = 1, BarHeight = 2, Rotation = rotation };

        using var bitmap = new SkiaRenderer().Render(symbol, options);

        bool[] darkModules = [false, true, true, false, false, true, false];
        var quarter = rotation != BarcodeRotation.UpsideDown;
        Assert.Equal(quarter ? (6, 21) : (21, 6), (bitmap.Width, bitmap.Height));
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var module = rotation switch
                {
                    BarcodeRotation.Clockwise90 => y / 3,
                    BarcodeRotation.UpsideDown => 6 - x / 3,
                    _ => 6 - y / 3,
                };
                Assert.Equal(darkModules[module] ? SKColors.Black : SKColors.White, bitmap.GetPixel(x, y));
            }
        }
    }

    [Fact]
    public void Render_RotatedEan13ScansWithZXingTryHarder()
    {
        using var bitmap = BarcodeBuilder.Create(Ean, BarcodeType.Ean13).WithQuietZone(11).WithRotation(BarcodeRotation.Clockwise90).ToSkiaBitmap();

        Assert.Equal((120, 234), (bitmap.Width, bitmap.Height));
        Assert.Equal("5901234123457", Decode(bitmap, BarcodeFormat.EAN_13, tryHarder: true));
    }

    [Fact]
    public void Render_LooksUpFontFamilyByName()
    {
        // Different families must give different text pixels; hosts without these system fonts have nothing to compare.
        var families = SKFontManager.Default.FontFamilies.ToList();
        var a = families.FirstOrDefault(f => f.Equals("Courier New", StringComparison.OrdinalIgnoreCase) || f.Equals("DejaVu Sans Mono", StringComparison.OrdinalIgnoreCase));
        var b = families.FirstOrDefault(f => f.Equals("Times New Roman", StringComparison.OrdinalIgnoreCase) || f.Equals("DejaVu Serif", StringComparison.OrdinalIgnoreCase));
        if (a is null || b is null)
        {
            Assert.False(RuntimeInformation.IsOSPlatform(OSPlatform.OSX) || RuntimeInformation.IsOSPlatform(OSPlatform.Windows), "macOS and Windows ship Courier New and Times New Roman");
            return;
        }

        using var first = BarcodeBuilder.Create(Ean, BarcodeType.Ean13).WithFontFamily(a).ToSkiaBitmap();
        using var second = BarcodeBuilder.Create(Ean, BarcodeType.Ean13).WithFontFamily(b).ToSkiaBitmap();
        Assert.NotEqual(first.Bytes, second.Bytes);
    }

    [Fact]
    public void Render_MarginGrowsBitmap()
    {
        using var bitmap = BarcodeBuilder.Create(Ean, BarcodeType.Ean13).WithMargin(5).ToSkiaBitmap();

        Assert.Equal((254, 140), (bitmap.Width, bitmap.Height)); // (117 + 10) x (60 + 10) modules at 2 px
    }

    private static string? Decode(SKBitmap bitmap, BarcodeFormat format, bool tryHarder)
    {
        using var rgba = bitmap.Copy(SKColorType.Rgba8888);
        var source = new RGBLuminanceSource(rgba.Bytes, rgba.Width, rgba.Height, RGBLuminanceSource.BitmapFormat.RGBA32);
        var hints = new Dictionary<DecodeHintType, object>
        {
            [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { format },
            [DecodeHintType.TRY_HARDER] = tryHarder,
        };

        return new MultiFormatReader().decode(new BinaryBitmap(new HybridBinarizer(source)), hints)?.Text;
    }

    [Fact]
    public void ToSkiaPng_Ean13ScansWithZXing()
    {
        var png = BarcodeBuilder.Create(Ean, BarcodeType.Ean13).WithQuietZone(11).ToSkiaPng();

        using var bitmap = SKBitmap.Decode(png);
        using var rgba = bitmap.Copy(SKColorType.Rgba8888);
        var source = new RGBLuminanceSource(rgba.Bytes, rgba.Width, rgba.Height, RGBLuminanceSource.BitmapFormat.RGBA32);
        var hints = new Dictionary<DecodeHintType, object>
        {
            [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { BarcodeFormat.EAN_13 },
        };

        var result = new MultiFormatReader().decode(new BinaryBitmap(new HybridBinarizer(source)), hints);

        Assert.NotNull(result);
        Assert.Equal("5901234123457", result.Text);
    }
}
