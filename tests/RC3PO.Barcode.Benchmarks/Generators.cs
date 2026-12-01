using QRCoder;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Encoders.TwoDimensional;
using ZXing;
using ZXing.Common;
using ZXing.Rendering;
using BarcodeLibBarcode = BarcodeStandard.Barcode;
using BarcodeLibSaveType = BarcodeStandard.SaveTypes;
using BarcodeLibType = BarcodeStandard.Type;
using NetBarcodeBarcode = NetBarcode.Barcode;
using NetBarcodeFormat = NetBarcode.ImageFormat;
using NetBarcodeType = NetBarcode.Type;

namespace RC3PO.Barcode.Benchmarks;

/// <summary>
/// Every library's way of producing each output, shared by the benchmarks and by <see cref="Validation"/>, so what is
/// timed is exactly what is checked. Text labels are off everywhere because not every library can draw them.
/// </summary>
public static class Generators
{
    // ---- RC3PO.Barcode ----

    public static byte[] Rc3poPng(BarcodeType type, string content) =>
        BarcodeBuilder.Create(content, type).WithScale(Inputs.Scale).WithBarHeight(Inputs.BarHeight).WithText(false).ToPng();

    public static string Rc3poSvg(BarcodeType type, string content) =>
        BarcodeBuilder.Create(content, type).WithScale(Inputs.Scale).WithBarHeight(Inputs.BarHeight).WithText(false).ToSvg();

    public static BarcodeSymbol Rc3poEncodeQr(string content) => new QrCodeEncoder().Encode(content);

    public static BarcodeSymbol Rc3poEncodeEan13(string content) => new Ean13Encoder().Encode(content);

    public static BarcodeSymbol Rc3poEncodeCode128(string content) => new Code128Encoder().Encode(content);

    public static BarcodeSymbol Rc3poEncodePdf417(string content) => new Pdf417Encoder().Encode(content);

    public static BarcodeSymbol Rc3poEncodeAztec(string content) => new AztecEncoder().Encode(content);

    // ---- ZXing.Net (no PNG encoder of its own: SVG and module matrix only) ----

    public static string ZXingSvg(BarcodeFormat format, string content, int width, int height) =>
        new BarcodeWriterSvg
        {
            Format = format,
            Options = new EncodingOptions { Width = width, Height = height, Margin = format == BarcodeFormat.QR_CODE ? 4 : 0, PureBarcode = true },
        }.Write(content).Content;

    public static BitMatrix ZXingEncode(BarcodeFormat format, string content) =>
        new MultiFormatWriter().encode(content, format, 0, 0);

    // ---- QRCoder ----

    public static byte[] QRCoderPng(string content)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(Inputs.Scale);
    }

    public static string QRCoderSvg(string content)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(Inputs.Scale);
    }

    public static QRCodeData QRCoderEncode(string content)
    {
        using var generator = new QRCodeGenerator();
        return generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
    }

    // ---- BarcodeLib (SkiaSharp 2.88) ----

    public static byte[] BarcodeLibPng(BarcodeLibType type, string content, (int Width, int Height) size)
    {
        var barcode = new BarcodeLibBarcode { IncludeLabel = false };
        using var image = barcode.Encode(type, content, size.Width, size.Height);
        return barcode.GetImageData(BarcodeLibSaveType.Png);
    }

    // ---- NetBarcode (ImageSharp 2.1) ----

    // NetBarcode draws every bar 1 px wider than its module width; of 2, 3, 4 and 6 px per module only 3 decoded
    // with ZXing, so it runs at 3 (a 50% larger image than the others). It draws no quiet zone either; Validation
    // reports that. The width is its natural width (2 px per module) scaled to 3, computed once outside the timing.
    public static byte[] NetBarcodePng(NetBarcodeType type, string content) =>
        new NetBarcodeBarcode(content, type, false, NetBarcodeWidth(type, content), Inputs.BarHeight * Inputs.Scale)
            .GetByteArray(NetBarcodeFormat.Png);

    private static readonly Dictionary<(NetBarcodeType, string), int> NetBarcodeWidths = new();

    private static int NetBarcodeWidth(NetBarcodeType type, string content)
    {
        lock (NetBarcodeWidths)
        {
            if (!NetBarcodeWidths.TryGetValue((type, content), out var width))
            {
                using var natural = SkiaSharp.SKBitmap.Decode(new NetBarcodeBarcode(content, type, false).GetByteArray(NetBarcodeFormat.Png));
                width = natural.Width / 2 * 3;
                NetBarcodeWidths[(type, content)] = width;
            }

            return width;
        }
    }
}
