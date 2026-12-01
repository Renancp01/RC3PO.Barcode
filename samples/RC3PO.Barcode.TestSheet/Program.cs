// Printable test sheet for physical scanning (docs/PHYSICAL-TEST.md): every symbology at three module sizes, drawn
// as SVG at exact millimetre sizes. Print the HTML (or the PDF made from it) at 100% scale, never "fit to page".
//
//   dotnet run --project samples/RC3PO.Barcode.TestSheet -- [output.html]
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Renderers;

const double PrintableWidthMm = 185; // A4 (210 mm) minus 10 mm margins, with slack

var output = args.Length > 0 ? args[0] : Path.Combine("docs", "physical-test", "test-sheet.html");

// content, and what a scanner should return (check digits included)
var samples = new (string Name, BarcodeType Type, string Content)[]
{
    ("EAN-13", BarcodeType.Ean13, "590123412345"),
    ("EAN-8", BarcodeType.Ean8, "9638507"),
    ("UPC-A", BarcodeType.UpcA, "03600029145"),
    ("UPC-E", BarcodeType.UpcE, "0425261"),
    ("Code 128", BarcodeType.Code128, "Hello 128"),
    ("GS1-128", BarcodeType.Gs1128, "(01)09501101530003(10)ABC123"),
    ("Code 39", BarcodeType.Code39, "CODE-39"),
    ("Code 93", BarcodeType.Code93, "Code 93"),
    ("Codabar", BarcodeType.Codabar, "40156"),
    ("Interleaved 2 of 5", BarcodeType.Interleaved2Of5, "12345678"),
    ("ITF-14", BarcodeType.Itf14, "1540014128876"),
    // published Banco do Brasil example (R$ 1,00): a bank app reads it as a boleto, even if it cannot pay it
    ("Boleto (ITF, 44 digits)", BarcodeType.Interleaved2Of5, "00193373700000001000500940144816060680935031"),
    ("QR Code", BarcodeType.QrCode, "https://example.com"),
    ("Data Matrix", BarcodeType.DataMatrix, "DataMatrix 123"),
    ("PDF417", BarcodeType.Pdf417, "PDF417 boarding pass 0123456789"),
    ("Aztec", BarcodeType.Aztec, "Aztec ticket 0123456789"),
};

// module (narrowest bar or 2D cell) in millimetres: small, nominal, large
var sizes = new (string Label, double OneD, double TwoD)[]
{
    ("Small", 0.25, 0.33),
    ("Nominal", 0.33, 0.50),
    ("Large", 0.50, 0.75),
};

var renderer = new SvgRenderer();
var html = new StringBuilder();
html.Append("""
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<title>RC3PO.Barcode physical test sheet</title>
<style>
  @page { size: A4; margin: 10mm; }
  * { box-sizing: border-box; }
  body { font: 9pt/1.3 Helvetica, Arial, sans-serif; color: #000; margin: 0; }
  section { page-break-after: always; }
  section:last-child { page-break-after: auto; }
  h1 { font-size: 14pt; margin: 0 0 2mm; }
  .note { margin: 0 0 3mm; }
  .ruler { width: 100mm; height: 3mm; border: 0.3mm solid #000; border-top: none; margin: 0 0 1mm;
           background: repeating-linear-gradient(to right, #000 0 0.3mm, transparent 0.3mm 10mm); }
  .grid { display: flex; flex-wrap: wrap; gap: 4mm 6mm; align-items: flex-end; }
  .card { break-inside: avoid; }
  .card svg { display: block; }
  .id { font-weight: bold; }
  .expect { font-family: Menlo, Consolas, monospace; font-size: 7pt; word-break: break-all; max-width: 90mm; }
</style>
</head>
<body>
""");

var number = 0;
var skipped = 0;
foreach (var size in sizes)
{
    html.Append(CultureInfo.InvariantCulture, $"""
<section>
<h1>{size.Label}: 1D module {Mm(size.OneD)} mm, 2D module {Mm(size.TwoD)} mm</h1>
<p class="note">Print at 100% (no "fit to page"). The ruler below must measure exactly 100 mm; if not, the sizes are wrong.</p>
<div class="ruler"></div><p class="note">0 – 100 mm</p>
<div class="grid">

""");

    foreach (var sample in samples)
    {
        number++;
        var builder = BarcodeBuilder.Create(sample.Content, sample.Type);
        var symbol = builder.Symbol;
        var options = new BarcodeOptions { Scale = 1, QuietZone = symbol.QuietZone };
        var layout = BarcodeLayout.Compute(symbol, options);
        var module = symbol.Matrix.Height == 1 ? size.OneD : size.TwoD;

        // wider than A4's printable width: the browser would shrink the whole page and every size would be wrong
        if (layout.Width * module > PrintableWidthMm)
        {
            html.Append(CultureInfo.InvariantCulture, $"""
<div class="card"><div class="id">#{number} {WebUtility.HtmlEncode(sample.Name)}</div>
<div class="expect">skipped: {Mm(layout.Width * module)} mm wide does not fit A4</div></div>

""");
            skipped++;
            continue;
        }

        // the SVG is drawn in modules (viewBox); CSS sets its printed size
        var svg = Regex.Replace(renderer.Render(symbol, options), "^<svg ",
            $"<svg style=\"width:{Mm(layout.Width * module)}mm;height:{Mm(layout.Height * module)}mm\" ");

        html.Append(CultureInfo.InvariantCulture, $"""
<div class="card">
{svg}
<div class="id">#{number} {WebUtility.HtmlEncode(sample.Name)}</div>
<div class="expect">{WebUtility.HtmlEncode(symbol.Text ?? sample.Content)}</div>
</div>

""");
    }

    html.Append("</div>\n</section>\n");
}

html.Append("</body>\n</html>\n");

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
File.WriteAllText(output, html.ToString());
Console.WriteLine($"{output}: {number - skipped} symbols in {sizes.Length} sizes, {skipped} too wide for A4");

static string Mm(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
