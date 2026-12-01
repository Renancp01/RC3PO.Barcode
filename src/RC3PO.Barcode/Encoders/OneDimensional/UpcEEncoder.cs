using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Validation;
using static RC3PO.Barcode.Encoders.OneDimensional.UpcEanCodes;

namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>
/// UPC-E (GS1 zero-suppressed UPC-A). Accepts 7 digits (number system 0 or 1 plus six data digits; check digit is
/// calculated) or 8 digits (check digit is verified). The check digit is that of the expanded UPC-A and is encoded
/// only through the parity of the six data characters. Output is 51 modules: number system in the left quiet zone,
/// six digits under the data, check digit in the right quiet zone.
/// </summary>
public sealed class UpcEEncoder : IBarcodeEncoder
{
    private const int ModuleCount = 51;

    // Which of the 6 data digits use G-code (even parity) for number system 0, by check digit (MSB = leftmost).
    // Number system 1 uses the complement.
    private static readonly byte[] GParity = [0x38, 0x34, 0x32, 0x31, 0x2C, 0x26, 0x23, 0x2A, 0x29, 0x25];

    /// <summary>GS1 minimum quiet zone on each side.</summary>
    public const int QuietZone = 9;

    /// <summary>Encodes 7 or 8 digits as a UPC-E symbol.</summary>
    /// <param name="content">The number system (0 or 1) and six data digits (the check digit is calculated), or those 7 digits followed by the check digit (verified).</param>
    /// <returns>The 51-module symbol; <see cref="BarcodeSymbol.Text"/> holds the 8 digits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is not 7 or 8 ASCII digits, its number system is not 0 or 1, or its 8th digit is not the correct check digit.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length is not (7 or 8))
            throw new InvalidBarcodeException($"UPC-E requires 7 or 8 digits, got {content.Length}.");

        Span<int> digits = stackalloc int[8];
        ReadDigits(content, digits, "UPC-E");
        if (digits[0] > 1)
            throw new InvalidBarcodeException($"UPC-E number system must be 0 or 1, got {digits[0]}.");

        Span<char> upcA = stackalloc char[11];
        Expand(content, upcA);
        var check = ChecksumCalculator.Gs1CheckDigit(upcA);
        if (content.Length == 8 && digits[7] != check)
            throw new InvalidBarcodeException($"UPC-E check digit should be {check}, got {digits[7]}.");

        var parity = digits[0] == 0 ? GParity[check] : GParity[check] ^ 0x3F;
        var modules = new bool[ModuleCount];
        var pos = 0;
        Put(modules, ref pos, 0b101, 3);
        for (var i = 1; i <= 6; i++)
        {
            var useG = (parity >> (6 - i) & 1) == 1;
            Put(modules, ref pos, useG ? G[digits[i]] : L[digits[i]], 7);
        }

        Put(modules, ref pos, 0b010101, 6);

        var text = content.Length == 8 ? content : content + (char)('0' + check);
        TextSegment[] segments =
        [
            new(text.Substring(0, 1), -8, -1),
            new(text.Substring(1, 6), 3, 45),
            new(text.Substring(7, 1), 52, 59),
        ];
        return new BarcodeSymbol(BarcodeMatrix.Wrap(ModuleCount, 1, modules), text, QuietZone, segments);
    }

    /// <summary>Zero-suppression expansion of NS + 6 data digits into the 11 UPC-A digits before the check digit.</summary>
    private static void Expand(string e, Span<char> a)
    {
        a.Fill('0');
        a[0] = e[0];
        a[1] = e[1];
        a[2] = e[2];
        switch (e[6])
        {
            case '0' or '1' or '2': // NS d1 d2 d6 0 0 0 0 d3 d4 d5
                a[3] = e[6];
                a[8] = e[3];
                a[9] = e[4];
                a[10] = e[5];
                break;
            case '3': // NS d1 d2 d3 0 0 0 0 0 d4 d5
                a[3] = e[3];
                a[9] = e[4];
                a[10] = e[5];
                break;
            case '4': // NS d1 d2 d3 d4 0 0 0 0 0 d5
                a[3] = e[3];
                a[4] = e[4];
                a[10] = e[5];
                break;
            default: // NS d1 d2 d3 d4 d5 0 0 0 0 d6
                a[3] = e[3];
                a[4] = e[4];
                a[5] = e[5];
                a[10] = e[6];
                break;
        }
    }
}
