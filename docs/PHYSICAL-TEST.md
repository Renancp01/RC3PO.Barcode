# Physical test checklist

The automated tests decode every symbol in memory with two software decoders. This checklist covers what they cannot:
real printers, real paper and real scanners. Fill in the tables and record the outcome (date, printer, scanner and result) in the issue or pull request that
closes the check.

## Test sheet

[`physical-test/test-sheet.pdf`](physical-test/test-sheet.pdf) has every symbology at three module sizes, one size
per page (the large size takes two pages):

| Size | 1D module | 2D module | Notes |
| --- | --- | --- | --- |
| Small | 0.25 mm | 0.33 mm | Near the EAN minimum (80%) |
| Nominal | 0.33 mm | 0.50 mm | EAN-13 at 100% |
| Large | 0.50 mm | 0.75 mm | The 44-digit boleto is skipped: it does not fit A4 |

Each symbol shows a number (#1–#16) and the text a scanner should return. When the sheet was generated, every page
was rasterized at 300 dpi and all 47 symbols decoded, and the 100 mm ruler measured 99.99 mm.

Regenerate it after changing a renderer:

```bash
dotnet run --project samples/RC3PO.Barcode.TestSheet            # writes docs/physical-test/test-sheet.html
"/Applications/Google Chrome.app/Contents/MacOS/Google Chrome" --headless=new --no-pdf-header-footer \
  --print-to-pdf="$PWD/docs/physical-test/test-sheet.pdf" "file://$PWD/docs/physical-test/test-sheet.html"
```

## Printing

1. Print at **100% / actual size**. Turn off "fit to page" and "shrink oversized pages".
2. Measure the ruler at the top of each page with a real ruler. It must be **100 mm**. If it is not, the sizes are
   wrong and the results do not count.
3. Print once on a laser printer and, if available, once on an inkjet. Ink spreads and makes bars thicker, so the
   small size is where the two differ.

## What counts as a pass

The scanner returns the text printed under the symbol. Some readers format it differently, and that still passes:

- **UPC-A and UPC-E** may come back as 13 digits (a leading `0`, EAN-13 form). UPC-E may come back expanded to UPC-A.
- **Codabar** may include the start and stop characters (`A40156B`).
- **GS1-128** may come back with parentheses, with `]C1` in front, or with the separators removed.
- **The boleto (#12)** is the published Banco do Brasil example. A bank app passes if it opens the payment screen with
  bank 001 and R$ 1,00, even if it then says the boleto cannot be paid. Do not pay it.

Write `✓` (read on the first try), `~` (read after moving the phone or scanner, or slowly) or `✗` (not read).

## 1. Phone

Readers: the bank app for #12; any barcode scanner app for the rest. The built-in camera only reads QR codes.

App used: ______________________ Phone: ______________________ Printer: ______________________

| # | Symbology | Small | Nominal | Large |
| --- | --- | --- | --- | --- |
| 1 | EAN-13 | | | |
| 2 | EAN-8 | | | |
| 3 | UPC-A | | | |
| 4 | UPC-E | | | |
| 5 | Code 128 | | | |
| 6 | GS1-128 | | | |
| 7 | Code 39 | | | |
| 8 | Code 93 | | | |
| 9 | Codabar | | | |
| 10 | Interleaved 2 of 5 | | | |
| 11 | ITF-14 | | | |
| 12 | Boleto (bank app) | | | n/a |
| 13 | QR Code | | | |
| 14 | Data Matrix | | | |
| 15 | PDF417 | | | |
| 16 | Aztec | | | |

## 2. Handheld scanner (USB)

A laser scanner reads only 1D (#1–#12); a 2D imager reads everything. Plugged into a computer, it types the content
into any text editor. Most scanners ship with some symbologies off (often Codabar, Code 93, I2of5 and Data Matrix);
turn them on with the configuration barcodes in the scanner manual before marking `✗`.

Scanner model: ______________________ Type: laser / 2D imager

| # | Symbology | Small | Nominal | Large |
| --- | --- | --- | --- | --- |
| 1 | EAN-13 | | | |
| 2 | EAN-8 | | | |
| 3 | UPC-A | | | |
| 4 | UPC-E | | | |
| 5 | Code 128 | | | |
| 6 | GS1-128 | | | |
| 7 | Code 39 | | | |
| 8 | Code 93 | | | |
| 9 | Codabar | | | |
| 10 | Interleaved 2 of 5 | | | |
| 11 | ITF-14 | | | |
| 12 | Boleto (44 digits) | | | n/a |
| 13 | QR Code | | | |
| 14 | Data Matrix | | | |
| 15 | PDF417 | | | |
| 16 | Aztec | | | |

## 3. Zebra thermal printer (ZPL), if you use labels

Send `BarcodeBuilder.Create(...).WithScale(dots).ToZpl()` to the printer (for example
`cat label.zpl | nc <printer-ip> 9100`). At 203 dpi one dot is 0.125 mm, so scale 2 or 3 is the usual range; at
300 dpi, scale 3 or 4. Check each row at both resolutions if you have them.

Printer model and dpi: ______________________

| Check | Result |
| --- | --- |
| EAN-13, scale 2: reads, bars do not merge | |
| Code 128, scale 2: reads | |
| QR Code, scale 4: reads | |
| Human-readable text fits under the bars | |
| `WithRotation(Clockwise90)`: bars and text both rotated, reads | |
| `WithRotation(UpsideDown)` and `Clockwise270`: same | |

Labelary (labelary.com) can preview ZPL without a printer, but it sends the label to a third-party server: use
dummy data only.

## 4. Verifier grade (optional)

An ISO/IEC 15416 (1D) / 15415 (2D) verifier grades print quality from A to F. Label suppliers often have one. Retail
and GS1 usually ask for grade C or better. Take the nominal page and note the grade of #1, #6, #11, #13 and #14.

| # | Symbology | Grade | Lowest parameter |
| --- | --- | --- | --- |
| 1 | EAN-13 | | |
| 6 | GS1-128 | | |
| 11 | ITF-14 | | |
| 13 | QR Code | | |
| 14 | Data Matrix | | |

## If something fails

- **Only the small size fails on inkjet, laser is fine:** ink spread. The library has no bar width reduction yet;
  note it and it becomes a PLAN item.
- **A symbology fails at every size on one scanner:** check that it is enabled in the scanner first.
- **Anything else:** note the number, size, printer and reader, and keep the printed page.
