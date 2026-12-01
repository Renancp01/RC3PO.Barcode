# RC3PO.Barcode

Barcode and QR code generation for .NET with no dependencies: 15 symbologies, 7 output formats (SVG, PNG, BMP, PDF,
EPS, ZPL, ASCII) and Brazilian payment payloads (Pix and boleto).

> **Contributions are welcome.** Found a bug, need a symbology or an output? [Open an
> issue](https://github.com/Renancp01/RC3PO.Barcode/issues/new/choose) or send a pull request: see
> [CONTRIBUTING.md](https://github.com/Renancp01/RC3PO.Barcode/blob/main/CONTRIBUTING.md).

<p>
  <img src="tests/RC3PO.Barcode.Tests/Golden/ean13.svg" height="90" alt="EAN-13">&nbsp;
  <img src="tests/RC3PO.Barcode.Tests/Golden/qr-colors.svg" height="90" alt="QR Code">&nbsp;
  <img src="tests/RC3PO.Barcode.Tests/Golden/aztec.svg" height="90" alt="Aztec">&nbsp;
  <img src="tests/RC3PO.Barcode.Tests/Golden/datamatrix.svg" height="45" alt="Data Matrix">&nbsp;
  <img src="tests/RC3PO.Barcode.Tests/Golden/pdf417.svg" height="45" alt="PDF417">
</p>

The images above are the library's own SVG output: the [golden files](https://github.com/Renancp01/RC3PO.Barcode/tree/main/tests/RC3PO.Barcode.Tests/Golden) the test suite
compares every build against.

The core package draws every format itself in C#, has no dependencies (only `System.Memory` on `netstandard2.0`) and
works with trimming and Native AOT.

## Install

```bash
dotnet add package RC3PO.Barcode
```

| Package | Add it when you need |
| --- | --- |
| `RC3PO.Barcode` | Always: encoders, payloads and the 7 built-in outputs. |
| `RC3PO.Barcode.SkiaSharp` | JPEG or WebP, or PNG with anti-aliased TrueType text. Brings in SkiaSharp. |
| `RC3PO.Barcode.McpServer` | Barcodes from AI agents (Claude Code, Cursor, VS Code). A .NET tool, see [MCP server](#mcp-server). |

The packages target `netstandard2.0` and `net8.0`. CI runs the tests on .NET 8, 9, 10 and 11 (Linux and Windows) and on
.NET Framework 4.7.2 (Windows).

## Quick start

```csharp
using RC3PO.Barcode.Core;

// EAN-13: the check digit is calculated, the text uses the GS1 layout.
string svg = BarcodeBuilder.Create("590123412345", BarcodeType.Ean13)
    .WithScale(3)
    .ToSvg();

byte[] png = BarcodeBuilder.Create("https://example.com", BarcodeType.QrCode).ToPng();
byte[] pdf = BarcodeBuilder.Create("ABC-123", BarcodeType.Code128).ToPdf();
string zpl = BarcodeBuilder.Create("(01)09501101530003(10)LOT42", BarcodeType.Gs1128).ToZpl();
```

`Create` validates the content right away; see [Errors](#errors).

## Symbologies

| Symbology | `BarcodeType` | Accepts | Typical use |
| --- | --- | --- | --- |
| EAN-13 | `Ean13` | 12 digits (check digit added) or 13 | Retail products |
| EAN-8 | `Ean8` | 7 digits (check digit added) or 8 | Small retail packages |
| UPC-A | `UpcA` | 11 digits (check digit added) or 12 | Retail in North America |
| UPC-E | `UpcE` | 7 digits starting with 0 or 1 (check digit added) or 8 | Small packages in North America |
| Code 128 | `Code128` | ASCII 0–127 | Shipping labels, NF-e access key |
| GS1-128 | `Gs1128` | Application Identifiers in parentheses: `(01)…(10)…` | Cartons and pallets (GTIN, lot, SSCC) |
| Code 39 | `Code39` | `0-9 A-Z space - . $ / + %`, or all ASCII in Full ASCII mode | Industry, asset tags |
| Code 93 | `Code93` | ASCII 0–127 | Logistics, older systems |
| Codabar | `Codabar` | Digits and `- $ : / . +`, at least 2 | Blood banks, libraries |
| Interleaved 2 of 5 | `Interleaved2Of5` | An even number of digits | Boletos (FEBRABAN) |
| ITF-14 | `Itf14` | 13 digits (check digit added) or 14 | Shipping cartons (GTIN-14) |
| QR Code | `QrCode` | Text (UTF-8) or bytes, versions 1–40 | Pix, URLs, Wi-Fi, vCard |
| Data Matrix | `DataMatrix` | Text or bytes, GS1 mode | Medicine traceability, parts marking |
| PDF417 | `Pdf417` | Text or bytes | Boarding passes, ID cards |
| Aztec | `Aztec` | Text or bytes | Transport tickets |

Which one to pick for a given job (retail, logistics, healthcare, tickets, payments) is in
[docs/USE-CASES.md](docs/USE-CASES.md).

## Outputs

| Method | Returns | Notes |
| --- | --- | --- |
| `ToSvg()` | `string` | Vector, all bars in one path. Draws QR logos. |
| `ToPng()` | `byte[]` | 1-bit PNG written in pure C#, built-in 5×7 font for the text. |
| `ToBmp()` | `byte[]` | 1-bit Windows BMP, same pixels as `ToPng()`, no alpha. |
| `ToPdf()` | `byte[]` | PDF 1.4, one page the size of the symbol; Courier, Helvetica or Times text. |
| `ToEps()` | `string` | EPSF-3.0 for print shops. |
| `ToZpl()` | `string` | Zebra label printers; one `^GB` per bar, black and white only. |
| `ToAscii()` | `string` | Unicode blocks, scannable from a terminal. |
| `ToSkiaPng()`, `ToSkiaJpeg()`, `ToSkiaWebp()` | `byte[]` | `RC3PO.Barcode.SkiaSharp` package; anti-aliased TrueType text, QR logos. |

Other image libraries can load the PNG bytes. With ImageSharp, for example:

```csharp
using var image = SixLabors.ImageSharp.Image.Load(BarcodeBuilder.Create("ABC-123", BarcodeType.Code128).ToPng());
```

There is no ImageSharp adapter package because recent ImageSharp versions need a Six Labors license above a revenue
threshold, and that requirement would pass on to everyone who installs this one.

For a format of your own, implement [`IBarcodeRenderer<T>`](https://github.com/Renancp01/RC3PO.Barcode/blob/main/src/RC3PO.Barcode/Abstractions/IBarcodeRenderer.cs), draw
`BarcodeLayout.Compute(symbol, options)` (the geometry every built-in renderer uses) and call `builder.Render(renderer)`.

## Options

### Size, text and colors

```csharp
BarcodeBuilder.Create("590123412345", BarcodeType.Ean13)
    .WithScale(2)           // output units (px, pt, dots) per module
    .WithBarHeight(60)      // modules, 1D only
    .WithQuietZone(11)      // modules; defaults to the symbology's minimum
    .WithMargin(2)          // modules on every side, outside the quiet zone and text
    .WithRotation(BarcodeRotation.Clockwise90) // 90, 180 or 270 degrees clockwise, text included
    .WithFontFamily("Arial") // SVG/SkiaSharp: any family; PDF/EPS: Courier, Helvetica or Times; PNG/BMP/ZPL/ASCII: built-in font
    .WithText(false)
    .WithColors(new BarcodeColor(0x1A, 0x1A, 0x1A), BarcodeColor.Transparent)
    .ToSvg();
```

All options are in [`BarcodeOptions.cs`](https://github.com/Renancp01/RC3PO.Barcode/blob/main/src/RC3PO.Barcode/Core/BarcodeOptions.cs).

### Encoder options

Settings that belong to one symbology are constructor parameters of its encoder. Pass the encoder instead of a
`BarcodeType`:

```csharp
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Encoders.TwoDimensional;

BarcodeBuilder.Create("contact@example.com", new QrCodeEncoder(QrErrorCorrectionLevel.H)).ToPng();
BarcodeBuilder.Create("lower case", new Code39Encoder(extended: true, checkDigit: true)).ToSvg();
BarcodeBuilder.Create("0123456789", new Interleaved2Of5Encoder(checkDigit: false, wideRatio: 2)).ToSvg();
BarcodeBuilder.Create("SN 4711", new DataMatrixEncoder(DataMatrixShape.Rectangle)).ToSvg();
BarcodeBuilder.Create("M1DOE/JOHN EABC123", new Pdf417Encoder(errorCorrectionLevel: 5, columns: 6)).ToSvg();
BarcodeBuilder.Create("TICKET 42", new AztecEncoder(errorCorrectionPercent: 33)).ToSvg();
```

One file per encoder: [`Encoders/OneDimensional`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/src/RC3PO.Barcode/Encoders/OneDimensional) and
[`Encoders/TwoDimensional`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/src/RC3PO.Barcode/Encoders/TwoDimensional).

### QR Code with a logo

```csharp
BarcodeBuilder.Create("https://example.com", new QrCodeEncoder(QrErrorCorrectionLevel.H))
    .WithLogo(File.ReadAllBytes("logo.png"), size: 0.3)
    .ToSvg();
```

`size` is the logo's side as a fraction of the symbol width. Level H allows up to 0.34; a logo larger than the level
allows throws instead of producing a code that does not scan. Only `ToSvg()` and the SkiaSharp outputs draw logos, and
the other outputs throw `NotSupportedException` rather than drop it. Limits per level are in
[docs/USE-CASES.md](docs/USE-CASES.md#qr-code-with-a-logo).

### Binary content

QR Code, Data Matrix, PDF417 and Aztec encode raw bytes as they are, with no text conversion:

```csharp
using var sha = SHA256.Create();
byte[] token = sha.ComputeHash(Encoding.UTF8.GetBytes("order 42")); // signatures, ciphertext, compressed data...
byte[] png = BarcodeBuilder.Create(token, BarcodeType.QrCode).ToPng();
```

## Payloads: Pix, boleto, Wi-Fi, vCard

```csharp
using RC3PO.Barcode.Payloads;

// Pix: the string is both the QR content and the "copia e cola" code.
var pix = PixPayload.Static("123e4567-e12b-12d1-a456-426655440000", "Fulano de Tal", "BRASILIA", amount: 10.50m);
byte[] qr = BarcodeBuilder.Create(pix.ToString(), BarcodeType.QrCode).ToPng();

// Boleto: digitable line <-> 44-digit barcode, with every check digit verified.
var boleto = BoletoPayload.FromDigitableLine("00190.50095 40144.816069 06809.350314 3 37370000000100");
string svg = BarcodeBuilder.Create(boleto.Barcode, BarcodeType.Interleaved2Of5).ToSvg();

// Wi-Fi and vCard, for QR codes.
var wifi = new WifiPayload("Office", "s3cret", WifiAuthentication.Wpa);
var card = new VCardPayload { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };
```

| Class | Does |
| --- | --- |
| [`PixPayload`](https://github.com/Renancp01/RC3PO.Barcode/blob/main/src/RC3PO.Barcode/Payloads/PixPayload.cs) | Static and dynamic Pix (Banco Central BR Code, EMV + CRC16). `Parse` reads an existing code back. |
| [`BoletoPayload`](https://github.com/Renancp01/RC3PO.Barcode/blob/main/src/RC3PO.Barcode/Payloads/BoletoPayload.cs) | Bank and collection boletos (FEBRABAN). `FromDigitableLine` / `FromBarcode` return the bank, amount and due date, or say which check digit is wrong. |
| [`WifiPayload`](https://github.com/Renancp01/RC3PO.Barcode/blob/main/src/RC3PO.Barcode/Payloads/WifiPayload.cs) | Wi-Fi network for phone cameras (WPA, WEP or no password; hidden networks too). |
| [`VCardPayload`](https://github.com/Renancp01/RC3PO.Barcode/blob/main/src/RC3PO.Barcode/Payloads/VCardPayload.cs) | vCard 3.0 contact. |

## Errors

Content that a symbology cannot hold throws `InvalidBarcodeException` from `Create`, with a message that names the
problem (length, character, check digit or capacity):

```csharp
try
{
    BarcodeBuilder.Create("5901234123458", BarcodeType.Ean13);
}
catch (InvalidBarcodeException ex)
{
    Console.WriteLine(ex.Message); // EAN-13 check digit should be 7, got 8.
}
```

## Performance

Compared with ZXing.Net, QRCoder, BarcodeLib and NetBarcode using BenchmarkDotNet, after checking that every
library's output scans:

| Scenario | RC3PO.Barcode | Fastest other library |
| --- | --- | --- |
| QR Code (Pix) → PNG | 48.4 µs, 4.2 KB allocated | QRCoder: 128.2 µs, 6.7 KB |
| EAN-13 → PNG | 6.2 µs, 1.6 KB | BarcodeLib: 624 µs, 112 KB |
| EAN-13 → SVG | 1.04 µs, 1.9 KB | ZXing.Net: 33.2 µs, 19.7 KB |

All scenarios, the machine and how to reproduce them: [docs/BENCHMARKS.md](docs/BENCHMARKS.md).

## MCP server

`RC3PO.Barcode.McpServer` lets AI agents (Claude Code, Claude Desktop, Cursor, VS Code) generate and check barcodes
through the [Model Context Protocol](https://modelcontextprotocol.io).

It is a small program that your AI client starts on your own machine and talks to over stdin/stdout (stdio). There is no
hosted service: it does no network calls and reads or writes no files, so the content you ask it to encode (a Pix key, a
boleto) never leaves your computer.

| Tool | Does |
| --- | --- |
| `generate_barcode` | Any symbology (`type`: `ean13`, `qr-code`, `gs1_128`...) as `svg`, `png`, `bmp`, `pdf`, `eps`, `zpl` or `ascii`; optional scale, bar height, quiet zone, text and rotation. |
| `validate_barcode` | Returns `valid`, the normalized text (with the check digit, for example) and the size, or the error. `type: "boleto"` reads a digitable line or barcode. |
| `generate_pix` | Static Pix QR Code plus the copy-and-paste code. |

The input comes from a model, so sizes are capped: scale up to 50, output up to 4096×4096 units. Source:
[`Tools/BarcodeMcpTools.cs`](https://github.com/Renancp01/RC3PO.Barcode/blob/main/src/RC3PO.Barcode.McpServer/Tools/BarcodeMcpTools.cs).

### Install

The server runs on .NET. Pick one of the two ways to get it:

- **`dnx`, nothing to install first.** It downloads the package from NuGet on first use. Needs the .NET 10 SDK or later.
- **Global tool.** Needs the .NET 8 runtime or later:

  ```bash
  dotnet tool install -g RC3PO.Barcode.McpServer
  ```

  The command is then `rc3po-barcode-mcp`. Update it with `dotnet tool update -g RC3PO.Barcode.McpServer`.

### Register it in your AI client

**Claude Code**

```bash
claude mcp add rc3po-barcode -- dnx RC3PO.Barcode.McpServer --yes
# or, with the global tool installed
claude mcp add rc3po-barcode -- rc3po-barcode-mcp
```

**Claude Desktop** (`claude_desktop_config.json`) and **Cursor** (`.cursor/mcp.json`, or `~/.cursor/mcp.json` for every
project) use the same format:

```json
{
  "mcpServers": {
    "rc3po-barcode": {
      "command": "dnx",
      "args": ["RC3PO.Barcode.McpServer", "--yes"]
    }
  }
}
```

**VS Code** (`.vscode/mcp.json`) uses `servers`, not `mcpServers`:

```json
{
  "servers": {
    "rc3po-barcode": {
      "type": "stdio",
      "command": "dnx",
      "args": ["RC3PO.Barcode.McpServer", "--yes"]
    }
  }
}
```

With the global tool, use `"command": "rc3po-barcode-mcp"` and drop `args`. Some desktop apps do not see your shell's
`PATH`; if the server does not start, put the full path to `dnx` or `rc3po-barcode-mcp` in `command`. To pin a version,
write `RC3PO.Barcode.McpServer@0.1.0` in `args`. The package is also listed as an MCP server on nuget.org, whose "MCP
Server" tab generates the VS Code configuration.

### Try it

After registering, ask the agent in plain language, for example:

- "Generate a Code 128 barcode for `ABC-12345` as SVG."
- "Is `590123412345` a valid EAN-13? What is the check digit?"
- "Create a Pix QR code for R$ 25.00 to the key `pix@example.com`, merchant Loja Teste, city Sao Paulo."
- "Read this boleto line and tell me the amount and due date: `...`."

## Documentation

| Document | What is in it |
| --- | --- |
| [API reference](https://renancp01.github.io/RC3PO.Barcode/) | Every public type, generated from the XML comments. |
| [Live demo](https://renancp01.github.io/RC3PO.Barcode/demo/) | Every symbology, option and output in the browser (Blazor WebAssembly, nothing sent to a server). |
| [docs/USE-CASES.md](docs/USE-CASES.md) | Which symbology and output to use per scenario, with code. |
| [docs/BENCHMARKS.md](docs/BENCHMARKS.md) | Full results, method and fairness rules. |
| [CHANGELOG.md](CHANGELOG.md) | Changes per version. |
| [docs/TEST-PLAN.md](docs/TEST-PLAN.md) | What the tests prove and what they cannot. |
| [docs/PHYSICAL-TEST.md](docs/PHYSICAL-TEST.md) | Checklist for real printers and scanners. |

## Repository layout

| Path | Contents |
| --- | --- |
| [`src/RC3PO.Barcode/Core`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/src/RC3PO.Barcode/Core) | `BarcodeBuilder`, options, symbol and layout. |
| [`src/RC3PO.Barcode/Encoders`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/src/RC3PO.Barcode/Encoders) | One encoder per symbology, split into 1D and 2D. |
| [`src/RC3PO.Barcode/Renderers`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/src/RC3PO.Barcode/Renderers) | SVG, PNG, BMP, PDF, EPS, ZPL and ASCII. |
| [`src/RC3PO.Barcode/Payloads`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/src/RC3PO.Barcode/Payloads) | Pix, boleto, Wi-Fi and vCard. |
| [`src/RC3PO.Barcode/Validation`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/src/RC3PO.Barcode/Validation) | Check digits: Modulo 10, Modulo 11, Modulo 103, CRC-16. |
| [`src/RC3PO.Barcode.SkiaSharp`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/src/RC3PO.Barcode.SkiaSharp) | SkiaSharp renderer and the `ToSkia*` extensions. |
| [`src/RC3PO.Barcode.McpServer`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/src/RC3PO.Barcode.McpServer) | MCP server (.NET tool). |
| [`samples/RC3PO.Barcode.Demo.Web`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/samples/RC3PO.Barcode.Demo.Web) | The live demo. |
| [`samples/RC3PO.Barcode.TestSheet`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/samples/RC3PO.Barcode.TestSheet) | Generates the printable sheet for the physical test. |
| [`tests`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/tests) | Unit, golden-file and scanner tests (ZXing.Net and zxing-cpp), and the benchmarks. |
| [`docfx`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/docfx) | Configuration of the API reference site. |

Encoders produce a `BarcodeSymbol` and know nothing about drawing; renderers draw a `BarcodeLayout` and know nothing
about symbologies:

```text
content ──► IBarcodeEncoder ──► BarcodeSymbol ──► BarcodeLayout ──► IBarcodeRenderer<T> ──► SVG / PNG / PDF / ...
            (validation,        (modules, text,    (bars and text
             check digits)       quiet zone)        in modules)
```

## Building and contributing

See also [CONTRIBUTING.md](https://github.com/Renancp01/RC3PO.Barcode/blob/main/CONTRIBUTING.md) for the pull request flow.

You need the .NET 11 SDK (pinned in [`global.json`](https://github.com/Renancp01/RC3PO.Barcode/blob/main/global.json)); running the tests also needs the .NET 8, 9 and 10
runtimes.

```bash
dotnet build RC3PO.Barcode.slnx
dotnet test RC3PO.Barcode.slnx
dotnet run --project samples/RC3PO.Barcode.Demo.Web   # demo on localhost
```

Three things fail the build on purpose:

| Check | When it fails | What to do |
| --- | --- | --- |
| Public API | A public member was added, removed or changed | Update the package's `PublicAPI.Unshipped.txt` (IDE fix, or `dotnet format analyzers <project> --diagnostics RS0016`) and record the change in [CHANGELOG.md](CHANGELOG.md) |
| Golden files | A renderer's output differs from [`tests/RC3PO.Barcode.Tests/Golden`](https://github.com/Renancp01/RC3PO.Barcode/tree/main/tests/RC3PO.Barcode.Tests/Golden) | If the change is intended, run `UPDATE_GOLDEN=1 dotnet test` and review the diff |
| README snippets | The API the snippets above use has changed | Update the README and its copy in [`ReadmeExamplesTests.cs`](https://github.com/Renancp01/RC3PO.Barcode/blob/main/tests/RC3PO.Barcode.Tests/ReadmeExamplesTests.cs) together |

## Buy me a coffee

<p align="center">
  <img src="assets/pix-coffee.svg" width="636" alt="Pix QR code to buy the author a coffee">
</p>

<p align="center">
  <b>Buy me a coffee.</b> RC3PO.Barcode is free and MIT-licensed. If it saved you time, a Pix of any amount helps keep
  it going.<br>
  Scan the QR code with your bank app (zoom the page to 100% if it does not read), or paste this "copia e cola" code:<br>
  <code>00020126580014br.gov.bcb.pix0136034f960a-7c03-4b6d-93b1-c6acef18089e5204000053039865802BR5912Renan Carlos6006BRASIL62070503***630451A7</code><br>
  <sub>The QR code was generated by this library: <code>PixPayload.Static</code> with a random Pix key, then
  <code>BarcodeBuilder.Create(pix.ToString(), BarcodeType.QrCode).ToSvg()</code>.</sub>
</p>

## License

[MIT](https://github.com/Renancp01/RC3PO.Barcode/blob/main/LICENSE). The PDF417 codeword table comes from ZXing.Net, ZXing and Barcode4J (Apache 2.0); see
[THIRD-PARTY-NOTICES.md](https://github.com/Renancp01/RC3PO.Barcode/blob/main/THIRD-PARTY-NOTICES.md).
