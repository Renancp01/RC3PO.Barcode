# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).
Since 1.0 the public API only breaks in a major version; every such change is listed under **Changed**.

## [Unreleased]

## [1.0.0] - 2026-12-03

First stable release. The code is the same as 0.1.2.

### Changed

- The public API is stable. From now on a change that breaks it raises the major version, a compatible feature raises
  the minor version and a fix raises the patch version.

## [0.1.2] - 2026-12-01

### Changed

- `RC3PO.Barcode` and `RC3PO.Barcode.SkiaSharp` follow the layout of Microsoft's own packages: builds for `net10.0`,
  `net11.0` and `netstandard2.0`. The `net8.0` and `net9.0` builds are gone (both runtimes are out of support since
  2026-11-10); apps on .NET 8 and 9 keep working through the `netstandard2.0` build, which brings in `System.Memory`
  and has no trimming/AOT annotations. CI still tests .NET 8 and 9. The public API and behaviour are unchanged.

## [0.1.1] - 2026-12-01

### Changed

- `RC3PO.Barcode` and `RC3PO.Barcode.SkiaSharp` now include builds for `net9.0`, `net10.0` and `net11.0` next to
  `net8.0` and `netstandard2.0`, so nuget.org lists every supported .NET version. The code, the public API and the
  behaviour are the same; .NET 9 to 11 already ran the `net8.0` build before.

## [0.1.0] - 2026-12-01

First release.

### Added

- **15 symbologies:** EAN-13, EAN-8, UPC-A, UPC-E, Code 128, GS1-128, Code 39, Code 93, Codabar, Interleaved 2 of 5,
  ITF-14, QR Code, Data Matrix, PDF417 and Aztec. Check digits are computed; invalid content throws
  `InvalidBarcodeException` with the reason. `CodabarEncoder` requires at least 2 data characters: common decoders do
  not read a single one.
- **Binary content** for QR Code, Data Matrix, PDF417 and Aztec: `BarcodeBuilder.Create(ReadOnlySpan<byte>, ...)` and
  `IBinaryBarcodeEncoder`. `QrCodeEncoder`, `DataMatrixEncoder`, `Pdf417Encoder` and `AztecEncoder` therefore have an
  `Encode(ReadOnlySpan<byte>)` overload next to `Encode(string)`, so `encoder.Encode(null)` with a literal `null` does
  not compile (ambiguous call). Pass a typed `string` variable or cast: `Encode((string)null!)`.
- **7 built-in outputs** with no dependencies: SVG, PNG, BMP, PDF, EPS, ZPL and ASCII, all drawn from one shared
  `BarcodeLayout`.
- **Options:** scale, bar height, quiet zone, margin, rotation (90/180/270, text included), font family, colors,
  human-readable text, and a centered logo on QR codes (`WithLogo`).
- **Payloads:** Pix (BR Code, static and dynamic, parse with CRC check), boleto (digitable line ⇄ barcode, bank and
  collection layouts, every check digit verified), Wi-Fi and vCard. Boleto details:
  - `BoletoPayload.GetDueDate(factor, referenceDate)` returns `DateTime?` and follows the market window of the
    ABBC/FEBRABAN "Manual Operacional do Fator de Vencimento" (up to 3,000 days past due, up to 5,500 days ahead).
    Factors in the 500-day safety range in between return `null`. `BoletoPayload.DueDate` uses the same rule against
    today and returns `null` instead of throwing for factors 0001–0999.
  - `FromDigitableLine` and `FromBarcode` reject bank boletos whose currency code (position 4) is not 9 (real), as BCB
    Carta-Circular 2.926/2000 requires. The one exception is the FEBRABAN "Situação 2" slip (bank 988, currency 0),
    whose `Amount` is `null` because the field holds the ISPB.
- **Packages:** `RC3PO.Barcode.SkiaSharp` (PNG, JPEG and WebP with TrueType text) and `RC3PO.Barcode.McpServer`
  (.NET tool exposing `generate_barcode`, `validate_barcode` and `generate_pix` to AI agents over MCP; tagged as an
  MCP server package for nuget.org).
- **Runtime support:** `netstandard2.0` and `net8.0` builds, tested on .NET 8, 9, 10, 11 and .NET Framework 4.7.2. The
  core and SkiaSharp packages are trimming and Native AOT compatible (`IsAotCompatible`).

[Unreleased]: https://github.com/Renancp01/RC3PO.Barcode/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/Renancp01/RC3PO.Barcode/compare/v0.1.2...v1.0.0
[0.1.2]: https://github.com/Renancp01/RC3PO.Barcode/compare/v0.1.1...v0.1.2
[0.1.1]: https://github.com/Renancp01/RC3PO.Barcode/compare/v0.1.0...v0.1.1
[0.1.0]: https://github.com/Renancp01/RC3PO.Barcode/releases/tag/v0.1.0
