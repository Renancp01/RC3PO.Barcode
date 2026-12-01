using System.Text;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;
using SkiaSharp;
using ZXing;
using ZXing.Common;

namespace RC3PO.Barcode.SkiaSharp.Tests;

public class SkiaLogoTests
{
    private const string Pix =
        "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***63041D3D";

    private static readonly SKColor Red = new(220, 30, 30);
    private static readonly SKColor Blue = new(20, 40, 200);

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public void LogoIsDrawnAndQrStillScans(SKEncodedImageFormat format)
    {
        var logo = MakeLogo(format);

        using var bitmap = BarcodeBuilder.Create(Pix, new QrCodeEncoder(QrErrorCorrectionLevel.H))
            .WithScale(6)
            .WithLogo(logo, 0.34)
            .ToSkiaBitmap();

        var center = bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2);
        Assert.True(IsNear(center, Blue), $"center pixel {center} is not the logo's blue circle");
        Assert.Equal(Pix, Decode(bitmap));
    }

    [Fact]
    public void WideLogoKeepsAspectRatioInsideTheSquare()
    {
        var logo = MakeLogo(SKEncodedImageFormat.Png, width: 128, height: 32);

        using var bitmap = BarcodeBuilder.Create(Pix, new QrCodeEncoder(QrErrorCorrectionLevel.H))
            .WithScale(6)
            .WithLogo(logo, 0.34)
            .ToSkiaBitmap();

        // Above the letterboxed logo the square stays background-white, not stretched logo red.
        var midX = bitmap.Width / 2;
        var aboveLogo = bitmap.GetPixel(midX, bitmap.Height / 2 - bitmap.Height / 10);
        Assert.Equal(SKColors.White, aboveLogo);
        Assert.Equal(Pix, Decode(bitmap));
    }

    [Fact]
    public void SvgLogoIsRejected()
    {
        var svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"/>");
        var builder = BarcodeBuilder.Create(Pix, new QrCodeEncoder(QrErrorCorrectionLevel.H)).WithLogo(svg);

        Assert.Throws<NotSupportedException>(() => builder.ToSkiaPng());
    }

    // Red square with a blue disc in the middle: colorful, so the test fails if the logo is skipped or misplaced.
    private static byte[] MakeLogo(SKEncodedImageFormat format, int width = 64, int height = 64)
    {
        using var surface = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(surface))
        {
            canvas.Clear(Red);
            using var paint = new SKPaint { Color = Blue, IsAntialias = true };
            canvas.DrawCircle(width / 2f, height / 2f, Math.Min(width, height) / 3f, paint);
        }

        using var data = surface.Encode(format, 95);
        return data.ToArray();
    }

    private static bool IsNear(SKColor a, SKColor b) =>
        Math.Abs(a.Red - b.Red) < 40 && Math.Abs(a.Green - b.Green) < 40 && Math.Abs(a.Blue - b.Blue) < 40;

    private static string? Decode(SKBitmap bitmap)
    {
        using var rgba = bitmap.Copy(SKColorType.Rgba8888);
        var source = new RGBLuminanceSource(rgba.Bytes, rgba.Width, rgba.Height, RGBLuminanceSource.BitmapFormat.RGBA32);
        var hints = new Dictionary<DecodeHintType, object>
        {
            [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { BarcodeFormat.QR_CODE },
        };

        return new MultiFormatReader().decode(new BinaryBitmap(new HybridBinarizer(source)), hints)?.Text;
    }
}
