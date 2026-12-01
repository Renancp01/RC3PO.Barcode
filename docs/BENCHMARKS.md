# Benchmarks

`tests/RC3PO.Barcode.Benchmarks` compares RC3PO.Barcode with ZXing.Net, QRCoder, BarcodeLib and NetBarcode
(BenchmarkDotNet, `net10.0`). IronBarcode and Aspose.BarCode are commercial and need a license, so they are not included.

```bash
# 1. Check that every measured output is a valid, readable symbol
dotnet run -c Release --project tests/RC3PO.Barcode.Benchmarks -- --validate

# 2. Time every scenario (full statistics + memory, threading and exception diagnosers; ~7.5 min)
dotnet run -c Release --project tests/RC3PO.Barcode.Benchmarks -- --filter '*'

# 3. GC under sustained load (collections, pause time, promoted bytes, heap; ~20 s)
dotnet run -c Release --project tests/RC3PO.Barcode.Benchmarks -- --gc-report
```

## Summary

**After the optimisation round (2026-11-30) we lead every scenario in time, memory and file size.**

| Scenario | RC3PO.Barcode | Best other library | We are |
| --- | --- | --- | --- |
| QR (Pix) → PNG | **48.4 µs · 4.2 KB · 433 B file** | QRCoder 128.2 µs · 6.7 KB · 440 B | 2.6× faster, 37% less memory |
| QR (Pix) → SVG | **47.8 µs · 13.6 KB · 5,548 chars** | QRCoder 111.9 µs · 46.6 KB · 7,472 chars | 2.3× faster, 3.4× less memory, 26% smaller |
| QR encode only | **33.6 µs · 2.5 KB** | QRCoder 97.3 µs · 4.8 KB | 2.9× faster, 48% less memory |
| EAN-13 → PNG | **6.2 µs · 1.6 KB** | BarcodeLib 624 µs · 112 KB | 100× faster, 72× less memory |
| Code 128 → PNG | **10.7 µs · 1.9 KB** | BarcodeLib 1,245 µs · 44 KB | 116× faster, 24× less memory |
| EAN-13 → SVG | **1.04 µs · 1.9 KB** | ZXing.Net 33.2 µs · 19.7 KB | 32× faster, 10× less memory |
| PDF417 encode (Pix) | **3.5 µs · 8.7 KB** | ZXing.Net 18.0 µs · 29 KB | 5.1× faster, 3.4× less memory |
| Aztec encode (Pix) | **12.3 µs · 1.8 KB** | ZXing.Net 61.2 µs · 351 KB | 5× faster, 198× less memory |

GC: we still never reach Gen2 and now cause the fewest Gen0 collections of every library in every scenario.

### Before → after (RC3PO.Barcode only)

| Scenario | Time before | Time after | Memory before | Memory after |
| --- | ---: | ---: | ---: | ---: |
| QR encode | 103.6 µs | **33.6 µs** (−68%) | 8,008 B | **2,520 B** (−69%) |
| QR → PNG | 122.4 µs | **48.4 µs** (−60%) | 95.5 KB | **4.2 KB** (−96%) |
| QR → SVG | 127.0 µs | **47.8 µs** (−62%) | 139.9 KB | **13.6 KB** (−90%) |
| EAN-13 → SVG | 1.16 µs | **1.04 µs** (−10%) | 6.8 KB | **1.9 KB** (−73%) |
| EAN-13 → PNG | 5.79 µs | 6.23 µs (+8%) | 7.5 KB | **1.6 KB** (−79%) |
| Code 128 → PNG | 9.69 µs | 10.73 µs (+11%) | 13.9 KB | **1.9 KB** (−86%) |

The 1D PNGs are 0.4–1 µs slower than before. A profile shows 95% of that path is now inside native zlib (deflate
plus its per-call initialisation), so our part is under 5%; the remaining difference could not be attributed to our
code and is left as is (memory dropped 80%+ and we stay 100× ahead).

### What changed

| Change | Where | Effect |
| --- | --- | --- |
| Mask scoring on bit-packed rows/columns (XOR, popcount, run-to-run walk instead of module by module) | QR encoder | 3× faster encoder; identical output (SHA-256 of 4,574 varied symbols unchanged) |
| Optimal mixed-mode segmentation (numeric / alphanumeric / byte, dynamic programming) | QR encoder | Pix fits version 7 (45×45) instead of 8: smaller files, fewer modules to score |
| Pooled temporaries, no UTF-8 copy for ASCII, Reed-Solomon without per-byte copy | QR encoder | 8 KB → 2.5 KB per encode |
| Bars streamed to renderers through a struct visitor; identical runs of consecutive rows merged | BarcodeLayout | No bar list for PNG/SVG; ~half the rectangles for 2D |
| Thread-cached StringBuilder; relative `m` moves | SVG | Only the result string is allocated; 26% smaller QR SVG than QRCoder's |
| 1-bit grayscale for black/white (no palette), bars cleared on a white canvas, pooled canvas | PNG | 18 bytes smaller files, no inversion pass |

## Libraries

| Library | Version | Renders with | Used for |
| --- | --- | --- | --- |
| RC3PO.Barcode | this repo | nothing (pure C#) | every scenario |
| ZXing.Net | 0.16.11 | nothing (SVG writer, module matrix) | SVG, encode only |
| QRCoder | 1.9.0 | nothing (own PNG/SVG writers) | QR PNG, QR SVG, encode only |
| BarcodeLib | 3.1.5 | SkiaSharp 2.88 | 1D PNG |
| NetBarcode | 1.8.3 | SixLabors.ImageSharp 2.1.11 | 1D PNG |

NetBarcode pins ImageSharp 2.1.11, which has known vulnerabilities (3 high, 2 moderate). The benchmark project
suppresses exactly those advisories by name (it is never shipped and only encodes fixed inputs); see its `.csproj`.

## Fairness rules

- Same content, 2 px per module, 1D bars 100 px high, no text (not every library draws it).
- `--validate` decodes every PNG with ZXing (SkiaSharp → pixels → ZXing). A library is only timed with settings that
  produce a readable symbol. SVGs are size-checked only (not rasterized).
- Each library's own API, as its docs show; generators live in `Generators.cs` and are shared by benchmarks and validation.

## Validation (`--validate`)

| Scenario | Library | Bytes | Verdict |
| --- | --- | --- | --- |
| EAN-13 PNG | RC3PO.Barcode | 144 | OK |
| EAN-13 PNG | BarcodeLib | 459 | OK |
| EAN-13 PNG | NetBarcode | 541 | Not readable as produced (no quiet zone); OK with one added |
| Code 128 PNG | RC3PO.Barcode | 194 | OK |
| Code 128 PNG | BarcodeLib | 627 | OK |
| Code 128 PNG | NetBarcode | 783 | OK |
| QR PNG | RC3PO.Barcode | 509 | OK |
| QR PNG | QRCoder | 440 | OK |
| QR SVG | RC3PO.Barcode / QRCoder / ZXing.Net | 8,947 / 7,472 / 17,544 | vector |
| EAN-13 SVG | RC3PO.Barcode / ZXing.Net | 620 / 1,813 | vector |

**NetBarcode finding:** it draws every bar 1 px wider than its module width (measured: `111` where `11` is expected at
2 px per module) and draws no quiet zone. Of 2, 3, 4 and 6 px per module, only 3 decoded with ZXing, so it is timed at
3 px per module (a 50% larger image than the others).

## Results before the optimisation round (full run, 2026-11-30)

Kept for reference; the current numbers are in the summary above.

BenchmarkDotNet 0.15.8, default job (pilot + 15–100 iterations per benchmark), Apple M4 Pro (12 cores), macOS 26.6,
.NET 10.0.5 Arm64, Workstation GC (concurrent). Error = half of the 99.9% confidence interval.

### Time

| Scenario | Library | Mean | Median | Min | Max | P95 | StdDev | Ops/s | Ratio |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| EAN-13 → PNG | **RC3PO.Barcode** | **5.79 µs** | 5.79 µs | 5.74 µs | 5.84 µs | 5.84 µs | 0.03 µs | 172,689 | 1.00 |
| | BarcodeLib | 624.6 µs | 623.8 µs | 621.5 µs | 630.9 µs | 629.9 µs | 2.9 µs | 1,601 | 107.9× |
| | NetBarcode ¹ | 1,349.7 µs | 1,345.9 µs | 1,337.1 µs | 1,369.8 µs | 1,366.1 µs | 10.1 µs | 741 | 233.1× |
| Code 128 → PNG | **RC3PO.Barcode** | **9.69 µs** | 9.69 µs | 9.62 µs | 9.79 µs | 9.78 µs | 0.05 µs | 103,167 | 1.00 |
| | BarcodeLib | 1,224.5 µs | 1,225.9 µs | 1,217.4 µs | 1,229.4 µs | 1,228.1 µs | 3.6 µs | 817 | 126.3× |
| | NetBarcode ¹ | 3,099.1 µs | 3,084.9 µs | 3,062.9 µs | 3,182.7 µs | 3,148.2 µs | 34.2 µs | 323 | 319.7× |
| EAN-13 → SVG | **RC3PO.Barcode** | **1.16 µs** | 1.15 µs | 1.15 µs | 1.18 µs | 1.18 µs | 0.01 µs | 863,419 | 1.00 |
| | ZXing.Net | 34.35 µs | 34.29 µs | 33.83 µs | 35.22 µs | 35.21 µs | 0.43 µs | 29,109 | 29.7× |
| QR (Pix) → PNG | RC3PO.Barcode | 122.4 µs | 121.8 µs | 121.1 µs | 125.1 µs | 124.6 µs | 1.3 µs | 8,172 | 1.00 |
| | **QRCoder** | **119.0 µs** | 119.2 µs | 114.5 µs | 127.9 µs | 123.4 µs | 3.2 µs | 8,403 | 0.97× |
| QR (Pix) → SVG | RC3PO.Barcode | 127.0 µs | 126.6 µs | 123.5 µs | 130.6 µs | 130.5 µs | 2.2 µs | 7,875 | 1.00 |
| | **QRCoder** | **112.5 µs** | 112.2 µs | 110.2 µs | 115.5 µs | 114.9 µs | 1.5 µs | 8,889 | 0.89× |
| | ZXing.Net ² | 252.5 µs | 249.4 µs | 225.6 µs | 298.6 µs | 279.4 µs | 16.4 µs | 3,961 | 1.99× |
| Encode only: QR (Pix) | RC3PO.Barcode | 103.6 µs | 103.6 µs | 102.1 µs | 105.5 µs | 105.3 µs | 1.0 µs | 9,656 | |
| | **QRCoder** | **101.8 µs** | 101.7 µs | 98.6 µs | 104.0 µs | 103.9 µs | 1.6 µs | 9,821 | |
| | ZXing.Net ² | 210.1 µs | 210.6 µs | 193.2 µs | 226.7 µs | 222.0 µs | 7.4 µs | 4,760 | |
| Encode only: EAN-13 | **RC3PO.Barcode** | **83.8 ns** | 83.6 ns | 82.0 ns | 85.9 ns | 85.9 ns | 1.3 ns | 11,939,870 | |
| | ZXing.Net | 289.4 ns | 290.0 ns | 285.0 ns | 294.1 ns | 293.3 ns | 2.9 ns | 3,455,503 | |
| Encode only: Code 128 | **RC3PO.Barcode** | **303.7 ns** | 303.8 ns | 297.9 ns | 307.6 ns | 307.1 ns | 2.6 ns | 3,292,674 | |
| | ZXing.Net | 539.8 ns | 542.5 ns | 515.1 ns | 558.2 ns | 555.2 ns | 13.2 ns | 1,852,585 | |

¹ Timed at 3 px per module (the only size it produced a readable symbol at); the others at 2.
² BenchmarkDotNet flagged a multimodal distribution for ZXing's QR encoder (wider spread, see Min/Max).

### Memory per operation (BenchmarkDotNet)

Gen0/1/2 = collections per 1,000 operations. Work items and lock contentions are per operation (thread-pool use).
No benchmark threw an exception.

| Scenario | Library | Allocated | Alloc ratio | Gen0 | Gen1 | Gen2 | Thread-pool work items | Lock contentions |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| EAN-13 → PNG | **RC3PO.Barcode** | **7.53 KB** | 1.00 | 0.92 | – | – | – | – |
| | BarcodeLib | 112.34 KB | 14.9× | 13.67 | 6.84 | **0.98** | – | – |
| | NetBarcode | 916.92 KB | 121.8× | 111.33 | 3.91 | – | 5.73 | 0.004 |
| Code 128 → PNG | **RC3PO.Barcode** | **13.86 KB** | 1.00 | 1.69 | 0.02 | – | – | – |
| | BarcodeLib | 44.32 KB | 3.2× | 3.91 | 1.95 | – | – | – |
| | NetBarcode | 2,045.67 KB | 147.6× | 250.00 | – | – | 7.65 | – |
| EAN-13 → SVG | **RC3PO.Barcode** | **6.83 KB** | 1.00 | 0.84 | 0.002 | – | – | – |
| | ZXing.Net | 19.71 KB | 2.9× | 2.38 | 0.06 | – | – | – |
| QR (Pix) → PNG | RC3PO.Barcode | 95.51 KB | 1.00 | 11.47 | 0.98 | – | – | – |
| | **QRCoder** | **6.70 KB** | **0.07×** | 0.73 | – | – | – | – |
| QR (Pix) → SVG | RC3PO.Barcode | 139.93 KB | 1.00 | 17.09 | 1.71 | – | – | – |
| | **QRCoder** | **46.55 KB** | **0.33×** | 5.62 | 0.24 | – | – | – |
| | ZXing.Net | 359.65 KB | 2.6× | 43.95 | 2.44 | – | – | – |
| Encode only: QR (Pix) | RC3PO.Barcode | 8,008 B | | 0.85 | – | – | – | – |
| | **QRCoder** | **4,800 B** | | 0.49 | – | – | – | – |
| | ZXing.Net | 242,960 B | | 28.81 | 0.24 | – | – | – |
| Encode only: EAN-13 | **RC3PO.Barcode** | **456 B** | | 0.05 | – | – | – | – |
| | ZXing.Net | 792 B | | 0.09 | – | – | – | – |
| Encode only: Code 128 | **RC3PO.Barcode** | **312 B** | | 0.04 | – | – | – | – |
| | ZXing.Net | 1,040 B | | 0.12 | – | – | – | – |

### GC under sustained load (`--gc-report`)

Each scenario: 50 warm-up calls, a full compacting GC, then 1 s of back-to-back calls on one thread. Process-wide
counters, so allocations on other threads count. "Heap/LOH after" is the process state after the scenario and carries
what earlier scenarios left behind (native-library caches, for example), so compare jumps rather than absolute values.

GC: Workstation, latency Interactive, 12 logical CPUs, .NET 10.0.5.

| Scenario | Library | Ops/s | µs/op | Alloc B/op | Gen0 | Gen1 | Gen2 | Gen0 /1k ops | GC pause ms | % time in GC | Promoted KB (last GC) | Heap KB after | LOH KB after |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| EAN-13 PNG | RC3PO.Barcode | 129,533 | 7.72 | 7,747 | 119 | 1 | 0 | 0.92 | 8.6 | 0.86% | 3.1 | 96 | 0 |
| EAN-13 PNG | BarcodeLib | 1,408 | 710.20 | 115,044 | 19 | 9 | 2 | 13.34 | 15.3 | 1.52% | 3,414.2 | 7,126 | 128 |
| EAN-13 PNG | NetBarcode | 519 | 1,926.96 | 939,939 | 59 | 2 | 0 | 111.74 | 33.2 | 3.26% | 4.4 | 869 | 128 |
| Code 128 PNG | RC3PO.Barcode | 97,939 | 10.21 | 14,199 | 166 | 0 | 0 | 1.69 | 19.8 | 1.98% | 1.4 | 1,339 | 128 |
| Code 128 PNG | BarcodeLib | 787 | 1,270.23 | 45,434 | 4 | 2 | 0 | 5.00 | 5.7 | 0.56% | 3,843.5 | 4,753 | 128 |
| Code 128 PNG | NetBarcode | 272 | 3,677.26 | 2,095,512 | 68 | 1 | 0 | 250.00 | 38.0 | 3.79% | 3.2 | 2,201 | 640 |
| EAN-13 SVG | RC3PO.Barcode | 666,262 | 1.50 | 6,996 | 557 | 3 | 0 | 0.84 | 60.7 | 6.07% | 1.1 | 1,823 | 640 |
| EAN-13 SVG | ZXing.Net | 24,654 | 40.56 | 20,189 | 59 | 0 | 0 | 2.39 | 6.7 | 0.67% | 11.7 | 2,278 | 640 |
| QR PNG | RC3PO.Barcode | 6,365 | 157.11 | 97,802 | 74 | 6 | 0 | 11.62 | 13.8 | 1.38% | 18.6 | 1,992 | 640 |
| QR PNG | QRCoder | 6,891 | 145.12 | 6,864 | 5 | 0 | 0 | 0.73 | 1.1 | 0.11% | 3.9 | 1,862 | 640 |
| QR SVG | RC3PO.Barcode | 7,595 | 131.66 | 143,298 | 129 | 1 | 0 | 16.97 | 15.3 | 1.53% | 20.0 | 2,381 | 640 |
| QR SVG | QRCoder | 8,578 | 116.58 | 49,970 | 51 | 0 | 0 | 5.94 | 5.6 | 0.56% | 31.5 | 2,378 | 640 |
| QR SVG | ZXing.Net | 3,449 | 289.92 | 368,281 | 152 | 0 | 0 | 43.98 | 21.5 | 2.14% | 18.5 | 2,465 | 640 |
| QR encode | RC3PO.Barcode | 9,506 | 105.20 | 8,008 | 9 | 0 | 0 | 0.95 | 1.7 | 0.17% | 0.2 | 1,951 | 640 |
| QR encode | QRCoder | 10,150 | 98.52 | 4,800 | 5 | 0 | 0 | 0.49 | 1.0 | 0.10% | 6.7 | 1,950 | 640 |
| QR encode | ZXing.Net | 5,145 | 194.36 | 242,990 | 149 | 1 | 0 | 28.92 | 16.2 | 1.62% | 3.2 | 2,334 | 640 |

### What the numbers say

- **RC3PO.Barcode never reached Gen2** in any scenario, and Gen1 is rare (≤ 1 per 1,000 operations): everything it
  allocates dies young, which is the cheapest garbage .NET has.
- **BarcodeLib reaches Gen2** (≈1 per 1,000 EAN-13 PNGs) and promotes ~3.4 MB per GC: SkiaSharp native wrappers with
  finalizers survive Gen0, so its garbage is the expensive kind. Its heap grew to ~7 MB during the EAN-13 run.
- **NetBarcode allocates 0.9–2 MB per barcode** (≈120–150× ours), triggers up to 250 Gen0 collections per 1,000
  operations, spends 3–4% of the time paused in GC, and uses the thread pool (5.7–7.6 work items per barcode, with
  occasional lock contention).
- **QR is where we lose:** 95 KB per QR PNG against QRCoder's 6.7 KB (14×), 140 KB vs 47 KB for SVG; 11.6 Gen0 per 1,000
  QR PNGs against 0.7, and some Gen1. The encoder alone is within 2% of QRCoder (103.6 vs 101.8 µs) and allocates
  8 KB vs 4.8 KB, so the cost is in rendering (the per-run bar list in `BarcodeLayout`).
- **EAN-13 SVG shows 6% time in GC** only because it runs 666,000 operations per second (≈4.7 GB/s of short-lived
  strings); per operation it allocates 3× less than ZXing.Net.

## Optimisation backlog

Done in the optimisation round: see "What changed" in the summary.

Still to do:

- 1D PNG: 95% of the time is native zlib; a managed deflate tuned for bar images (rows repeat) could beat it, but
  only if 1D PNG throughput ever matters.
- `BarcodeBuilder.Create(content, type)` allocates a new encoder per call; encoders without options could be cached.
- Data Matrix: no benchmark yet (and no competitor in this set besides ZXing.Net).
- A throughput scenario (10,000 different EAN-13 values), QR version 40 and Data Matrix 144×144.
- Run in CI to catch performance regressions.
