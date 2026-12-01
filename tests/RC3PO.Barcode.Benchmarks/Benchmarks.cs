using BenchmarkDotNet.Attributes;
using RC3PO.Barcode.Core;
using ZXing;

namespace RC3PO.Barcode.Benchmarks;

// Ratios are against RC3PO.Barcode (Baseline = true). Run `dotnet run -c Release -- --validate` first: it decodes
// every PNG measured here, so no library wins by producing an unreadable symbol.

public class Ean13Png
{
    [Benchmark(Baseline = true)] public byte[] Rc3po() => Generators.Rc3poPng(BarcodeType.Ean13, Inputs.Ean13);
    [Benchmark] public byte[] BarcodeLib() => Generators.BarcodeLibPng(BarcodeStandard.Type.Ean13, Inputs.Ean13, Inputs.Ean13Pixels);
    [Benchmark] public byte[] NetBarcode() => Generators.NetBarcodePng(global::NetBarcode.Type.EAN13, Inputs.Ean13);
}

public class Code128Png
{
    [Benchmark(Baseline = true)] public byte[] Rc3po() => Generators.Rc3poPng(BarcodeType.Code128, Inputs.Code128);
    [Benchmark] public byte[] BarcodeLib() => Generators.BarcodeLibPng(BarcodeStandard.Type.Code128, Inputs.Code128, Inputs.Code128Pixels);
    [Benchmark] public byte[] NetBarcode() => Generators.NetBarcodePng(global::NetBarcode.Type.Code128, Inputs.Code128);
}

public class QrPng
{
    [Benchmark(Baseline = true)] public byte[] Rc3po() => Generators.Rc3poPng(BarcodeType.QrCode, Inputs.Pix);
    [Benchmark] public byte[] QRCoder() => Generators.QRCoderPng(Inputs.Pix);
}

public class QrSvg
{
    [Benchmark(Baseline = true)] public string Rc3po() => Generators.Rc3poSvg(BarcodeType.QrCode, Inputs.Pix);
    [Benchmark] public string QRCoder() => Generators.QRCoderSvg(Inputs.Pix);
    [Benchmark] public string ZXing() => Generators.ZXingSvg(BarcodeFormat.QR_CODE, Inputs.Pix, 0, 0);
}

public class Ean13Svg
{
    [Benchmark(Baseline = true)] public string Rc3po() => Generators.Rc3poSvg(BarcodeType.Ean13, Inputs.Ean13);
    [Benchmark] public string ZXing() => Generators.ZXingSvg(BarcodeFormat.EAN_13, Inputs.Ean13, Inputs.Ean13Pixels.Width, Inputs.Ean13Pixels.Height);
}

/// <summary>Modules only, no output format: the encoders head to head.</summary>

public class EncodeOnly
{
    [Benchmark] public object Rc3poQr() => Generators.Rc3poEncodeQr(Inputs.Pix);
    [Benchmark] public object ZXingQr() => Generators.ZXingEncode(BarcodeFormat.QR_CODE, Inputs.Pix);
    [Benchmark] public object QRCoderQr() => Generators.QRCoderEncode(Inputs.Pix);
    [Benchmark] public object Rc3poEan13() => Generators.Rc3poEncodeEan13(Inputs.Ean13);
    [Benchmark] public object ZXingEan13() => Generators.ZXingEncode(BarcodeFormat.EAN_13, Inputs.Ean13);
    [Benchmark] public object Rc3poCode128() => Generators.Rc3poEncodeCode128(Inputs.Code128);
    [Benchmark] public object ZXingCode128() => Generators.ZXingEncode(BarcodeFormat.CODE_128, Inputs.Code128);
    [Benchmark] public object Rc3poPdf417() => Generators.Rc3poEncodePdf417(Inputs.Pix);
    [Benchmark] public object ZXingPdf417() => Generators.ZXingEncode(BarcodeFormat.PDF_417, Inputs.Pix);
    [Benchmark] public object Rc3poAztec() => Generators.Rc3poEncodeAztec(Inputs.Pix);
    [Benchmark] public object ZXingAztec() => Generators.ZXingEncode(BarcodeFormat.AZTEC, Inputs.Pix);
}
