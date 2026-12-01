using RC3PO.Barcode.Core;
using SkiaSharp;
using ZXing;
using ZXing.Common;

namespace RC3PO.Barcode.Benchmarks;

/// <summary>
/// Decodes every PNG the benchmarks produce (SkiaSharp to pixels, ZXing to text) and prints size and verdict, so the
/// timings compare valid symbols only. SVGs are listed with their size; they are not rasterized here.
/// </summary>
public static class Validation
{
    public static int Run()
    {
        var rows = new List<(string Scenario, string Library, int Bytes, string Verdict)>();

        void Png(string scenario, string library, string expected, BarcodeFormat format, Func<byte[]> render)
        {
            try
            {
                var png = render();
                var text = Decode(png, format, margin: 0);
                // Unreadable as produced: retry with a white margin to tell a wrong symbol from a missing quiet zone.
                var verdict = text == expected ? "OK"
                    : Decode(png, format, margin: 24) == expected ? "NOT READABLE as produced (no quiet zone); OK with one added"
                    : $"WRONG: decoded '{text ?? "nothing"}'";
                rows.Add((scenario, library, png.Length, verdict));
            }
            catch (Exception ex)
            {
                rows.Add((scenario, library, 0, $"FAILED: {ex.GetType().Name}: {ex.Message}"));
            }
        }

        void Svg(string scenario, string library, Func<string> render)
        {
            try
            {
                rows.Add((scenario, library, render().Length, "vector (not decoded)"));
            }
            catch (Exception ex)
            {
                rows.Add((scenario, library, 0, $"FAILED: {ex.GetType().Name}: {ex.Message}"));
            }
        }

        const string ean13Text = Inputs.Ean13 + "7";
        Png("EAN-13 PNG", "RC3PO.Barcode", ean13Text, BarcodeFormat.EAN_13, () => Generators.Rc3poPng(BarcodeType.Ean13, Inputs.Ean13));
        Png("EAN-13 PNG", "BarcodeLib", ean13Text, BarcodeFormat.EAN_13, () => Generators.BarcodeLibPng(BarcodeStandard.Type.Ean13, Inputs.Ean13, Inputs.Ean13Pixels));
        Png("EAN-13 PNG", "NetBarcode", ean13Text, BarcodeFormat.EAN_13, () => Generators.NetBarcodePng(NetBarcode.Type.EAN13, Inputs.Ean13));

        Png("Code 128 PNG", "RC3PO.Barcode", Inputs.Code128, BarcodeFormat.CODE_128, () => Generators.Rc3poPng(BarcodeType.Code128, Inputs.Code128));
        Png("Code 128 PNG", "BarcodeLib", Inputs.Code128, BarcodeFormat.CODE_128, () => Generators.BarcodeLibPng(BarcodeStandard.Type.Code128, Inputs.Code128, Inputs.Code128Pixels));
        Png("Code 128 PNG", "NetBarcode", Inputs.Code128, BarcodeFormat.CODE_128, () => Generators.NetBarcodePng(NetBarcode.Type.Code128, Inputs.Code128));

        Png("QR PNG", "RC3PO.Barcode", Inputs.Pix, BarcodeFormat.QR_CODE, () => Generators.Rc3poPng(BarcodeType.QrCode, Inputs.Pix));
        Png("QR PNG", "QRCoder", Inputs.Pix, BarcodeFormat.QR_CODE, () => Generators.QRCoderPng(Inputs.Pix));

        Svg("QR SVG", "RC3PO.Barcode", () => Generators.Rc3poSvg(BarcodeType.QrCode, Inputs.Pix));
        Svg("QR SVG", "QRCoder", () => Generators.QRCoderSvg(Inputs.Pix));
        Svg("QR SVG", "ZXing.Net", () => Generators.ZXingSvg(BarcodeFormat.QR_CODE, Inputs.Pix, 0, 0));
        Svg("EAN-13 SVG", "RC3PO.Barcode", () => Generators.Rc3poSvg(BarcodeType.Ean13, Inputs.Ean13));
        Svg("EAN-13 SVG", "ZXing.Net", () => Generators.ZXingSvg(BarcodeFormat.EAN_13, Inputs.Ean13, Inputs.Ean13Pixels.Width, Inputs.Ean13Pixels.Height));

        Console.WriteLine($"{"Scenario",-14} {"Library",-14} {"Bytes",8}  Verdict");
        foreach (var row in rows)
        {
            Console.WriteLine($"{row.Scenario,-14} {row.Library,-14} {row.Bytes,8}  {row.Verdict}");
        }

        return rows.Any(r => r.Verdict.StartsWith("FAILED", StringComparison.Ordinal) || r.Verdict.StartsWith("WRONG", StringComparison.Ordinal)) ? 1 : 0; // a missing quiet zone is reported, not fatal
    }

    private static string? Decode(byte[] png, BarcodeFormat format, int margin)
    {
        using var decoded = SKBitmap.Decode(png) ?? throw new InvalidDataException("Not a decodable image.");
        using var rgba = new SKBitmap(decoded.Width + 2 * margin, decoded.Height + 2 * margin, SKColorType.Rgba8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(rgba))
        {
            canvas.Clear(SKColors.White);
            canvas.DrawBitmap(decoded, margin, margin);
        }

        var source = new RGBLuminanceSource(rgba.Bytes, rgba.Width, rgba.Height, RGBLuminanceSource.BitmapFormat.RGBA32);
        var hints = new Dictionary<DecodeHintType, object>
        {
            [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { format },
            [DecodeHintType.TRY_HARDER] = true,
        };
        return new MultiFormatReader().decode(new BinaryBitmap(new HybridBinarizer(source)), hints)?.Text;
    }
}
