# RC3PO.Barcode

Barcode and QR code generation for .NET with no dependencies: 15 symbologies, 7 output formats (SVG, PNG, BMP, PDF,
EPS, ZPL, ASCII) and Brazilian payment payloads (Pix and boleto).

```csharp
using RC3PO.Barcode.Core;

string svg = BarcodeBuilder.Create("590123412345", BarcodeType.Ean13).ToSvg();
byte[] png = BarcodeBuilder.Create("https://example.com", BarcodeType.QrCode).ToPng();
string zpl = BarcodeBuilder.Create("(01)09501101530003(10)LOT42", BarcodeType.Gs1128).ToZpl();
```

| Package | Add it when you need |
| --- | --- |
| `RC3PO.Barcode` | Always: encoders, payloads and the 7 built-in outputs. |
| `RC3PO.Barcode.SkiaSharp` | JPEG or WebP, or PNG with anti-aliased TrueType text. |
| `RC3PO.Barcode.McpServer` | Barcodes from AI agents over MCP (`dotnet tool install -g RC3PO.Barcode.McpServer`). |

Symbologies: EAN-13, EAN-8, UPC-A, UPC-E, Code 128, GS1-128, Code 39, Code 93, Codabar, Interleaved 2 of 5, ITF-14,
QR Code, Data Matrix, PDF417 and Aztec.

Built for .NET 10 and 11, and for .NET Standard 2.0, which also runs on .NET 8 and 9, .NET Framework 4.7.2 and later,
Unity and Mono. CI tests every one of them. The .NET 10 and 11 builds work with trimming and Native AOT.

- [Documentation and examples](https://github.com/Renancp01/RC3PO.Barcode#readme)
- [Use cases](https://github.com/Renancp01/RC3PO.Barcode/blob/main/docs/USE-CASES.md)
- [API reference](https://renancp01.github.io/RC3PO.Barcode/)
- [Changelog](https://github.com/Renancp01/RC3PO.Barcode/blob/main/CHANGELOG.md)
