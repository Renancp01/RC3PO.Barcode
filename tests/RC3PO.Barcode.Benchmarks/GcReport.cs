using System.Diagnostics;
using System.Runtime;
using RC3PO.Barcode.Core;
using ZXing;

namespace RC3PO.Barcode.Benchmarks;

/// <summary>
/// Sustained-load GC report: each scenario runs back to back for a fixed time and the whole process is measured
/// (allocations on every thread, collections per generation, pause time, promoted bytes, heap and LOH afterwards).
/// Complements BenchmarkDotNet, whose memory diagnoser reports per operation but not pauses or heap state.
/// </summary>
public static class GcReport
{
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(1);

    public static int Run()
    {
        // The report is pasted into English docs: '.' decimals regardless of the machine's culture.
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;

        (string Scenario, string Library, Func<object> Work)[] scenarios =
        [
            ("EAN-13 PNG", "RC3PO.Barcode", () => Generators.Rc3poPng(BarcodeType.Ean13, Inputs.Ean13)),
            ("EAN-13 PNG", "BarcodeLib", () => Generators.BarcodeLibPng(BarcodeStandard.Type.Ean13, Inputs.Ean13, Inputs.Ean13Pixels)),
            ("EAN-13 PNG", "NetBarcode", () => Generators.NetBarcodePng(NetBarcode.Type.EAN13, Inputs.Ean13)),
            ("Code 128 PNG", "RC3PO.Barcode", () => Generators.Rc3poPng(BarcodeType.Code128, Inputs.Code128)),
            ("Code 128 PNG", "BarcodeLib", () => Generators.BarcodeLibPng(BarcodeStandard.Type.Code128, Inputs.Code128, Inputs.Code128Pixels)),
            ("Code 128 PNG", "NetBarcode", () => Generators.NetBarcodePng(NetBarcode.Type.Code128, Inputs.Code128)),
            ("EAN-13 SVG", "RC3PO.Barcode", () => Generators.Rc3poSvg(BarcodeType.Ean13, Inputs.Ean13)),
            ("EAN-13 SVG", "ZXing.Net", () => Generators.ZXingSvg(BarcodeFormat.EAN_13, Inputs.Ean13, Inputs.Ean13Pixels.Width, Inputs.Ean13Pixels.Height)),
            ("QR PNG", "RC3PO.Barcode", () => Generators.Rc3poPng(BarcodeType.QrCode, Inputs.Pix)),
            ("QR PNG", "QRCoder", () => Generators.QRCoderPng(Inputs.Pix)),
            ("QR SVG", "RC3PO.Barcode", () => Generators.Rc3poSvg(BarcodeType.QrCode, Inputs.Pix)),
            ("QR SVG", "QRCoder", () => Generators.QRCoderSvg(Inputs.Pix)),
            ("QR SVG", "ZXing.Net", () => Generators.ZXingSvg(BarcodeFormat.QR_CODE, Inputs.Pix, 0, 0)),
            ("QR encode", "RC3PO.Barcode", () => Generators.Rc3poEncodeQr(Inputs.Pix)),
            ("QR encode", "QRCoder", () => Generators.QRCoderEncode(Inputs.Pix)),
            ("QR encode", "ZXing.Net", () => Generators.ZXingEncode(BarcodeFormat.QR_CODE, Inputs.Pix)),
        ];

        Console.WriteLine($"GC: {(GCSettings.IsServerGC ? "Server" : "Workstation")}, latency {GCSettings.LatencyMode}, " +
                          $"{Environment.ProcessorCount} logical CPUs, {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
        Console.WriteLine($"Each scenario: warm-up, full GC, then {Duration.TotalSeconds:0} s of back-to-back calls.");
        Console.WriteLine();
        Console.WriteLine("| Scenario | Library | Ops/s | µs/op | Alloc B/op | Gen0 | Gen1 | Gen2 | Gen0 /1k ops | GC pause ms | % time in GC | Promoted KB (last GC) | Heap KB after | LOH KB after |");
        Console.WriteLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");

        foreach (var (scenario, library, work) in scenarios)
        {
            for (var i = 0; i < 50; i++) GC.KeepAlive(work()); // JIT and lazy init out of the measurement

            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);

            var gen0 = GC.CollectionCount(0);
            var gen1 = GC.CollectionCount(1);
            var gen2 = GC.CollectionCount(2);
            var allocated = GC.GetTotalAllocatedBytes(precise: true);
            var pause = GC.GetTotalPauseDuration();
            var stopwatch = Stopwatch.StartNew();

            long ops = 0;
            while (stopwatch.Elapsed < Duration)
            {
                for (var i = 0; i < 16; i++) GC.KeepAlive(work());
                ops += 16;
            }

            stopwatch.Stop();
            var elapsed = stopwatch.Elapsed;
            var allocPerOp = (GC.GetTotalAllocatedBytes(precise: true) - allocated) / (double)ops;
            var c0 = GC.CollectionCount(0) - gen0;
            var c1 = GC.CollectionCount(1) - gen1;
            var c2 = GC.CollectionCount(2) - gen2;
            var pauseMs = (GC.GetTotalPauseDuration() - pause).TotalMilliseconds;
            var info = GC.GetGCMemoryInfo(GCKind.Any);
            var loh = info.GenerationInfo.Length > 3 ? info.GenerationInfo[3].SizeAfterBytes : 0;

            Console.WriteLine($"| {scenario} | {library} | {ops / elapsed.TotalSeconds:N0} | {elapsed.TotalMilliseconds * 1000 / ops:N2} | " +
                              $"{allocPerOp:N0} | {c0} | {c1} | {c2} | {c0 * 1000.0 / ops:N2} | {pauseMs:N1} | " +
                              $"{pauseMs / elapsed.TotalMilliseconds * 100:N2}% | {info.PromotedBytes / 1024.0:N1} | " +
                              $"{info.HeapSizeBytes / 1024.0:N0} | {loh / 1024.0:N0} |");
        }

        return 0;
    }
}
