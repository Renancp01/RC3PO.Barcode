using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Validation;

namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>
/// EAN-13 (GS1). Accepts 12 digits (check digit is calculated) or 13 digits (check digit is verified).
/// Output is 95 modules with the GS1 text layout: first digit in the left quiet zone, then two groups of six
/// under the halves, guard bars extended.
/// </summary>
public sealed class Ean13Encoder : IBarcodeEncoder
{
    private const int ModuleCount = 95;

    // Which of the 6 left digits use G-code, by first digit (MSB = leftmost).
    private static readonly byte[] GParity = [0x00, 0x0B, 0x0D, 0x0E, 0x13, 0x19, 0x1C, 0x15, 0x16, 0x1A];

    /// <summary>GS1 minimum quiet zone (left side; the right side needs 7).</summary>
    public const int QuietZone = 11;

    /// <summary>Encodes 12 or 13 digits as an EAN-13 symbol.</summary>
    /// <param name="content">12 digits (the check digit is calculated) or 13 digits (the check digit is verified).</param>
    /// <returns>The 95-module symbol; <see cref="BarcodeSymbol.Text"/> holds the 13 digits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is not 12 or 13 ASCII digits, or its 13th digit is not the correct check digit.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length is not (12 or 13))
            throw new InvalidBarcodeException($"EAN-13 requires 12 or 13 digits, got {content.Length}.");

        Span<int> digits = stackalloc int[13];
        UpcEanCodes.ReadDigits(content, digits, "EAN-13");

        var check = ChecksumCalculator.Gs1CheckDigit(content.AsSpan(0, 12));
        if (content.Length == 13 && digits[12] != check)
            throw new InvalidBarcodeException($"EAN-13 check digit should be {check}, got {digits[12]}.");
        digits[12] = check;

        var modules = new bool[ModuleCount];
        var pos = 0;
        UpcEanCodes.Put(modules, ref pos, 0b101, 3);

        var parity = GParity[digits[0]];
        for (var i = 1; i <= 6; i++)
        {
            var useG = (parity >> (6 - i) & 1) == 1;
            UpcEanCodes.Put(modules, ref pos, useG ? UpcEanCodes.G[digits[i]] : UpcEanCodes.L[digits[i]], 7);
        }

        UpcEanCodes.Put(modules, ref pos, 0b01010, 5);

        for (var i = 7; i <= 12; i++)
        {
            UpcEanCodes.Put(modules, ref pos, UpcEanCodes.R[digits[i]], 7);
        }

        UpcEanCodes.Put(modules, ref pos, 0b101, 3);

        var text = content.Length == 13 ? content : content + (char)('0' + check);
        TextSegment[] segments =
        [
            new(text.Substring(0, 1), -8, -1),
            new(text.Substring(1, 6), 3, 45),
            new(text.Substring(7, 6), 50, 92),
        ];
        return new BarcodeSymbol(BarcodeMatrix.Wrap(ModuleCount, 1, modules), text, QuietZone, segments);
    }
}
