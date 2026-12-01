using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Validation;
using static RC3PO.Barcode.Encoders.OneDimensional.UpcEanCodes;

namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>
/// UPC-A (GS1). Accepts 11 digits (check digit is calculated) or 12 digits (check digit is verified).
/// Output is 95 modules with the GS1 text layout: number-system digit in the left quiet zone, five digits under
/// each half, check digit in the right quiet zone; the first and last symbol characters are guard-height bars.
/// </summary>
public sealed class UpcAEncoder : IBarcodeEncoder
{
    private const int ModuleCount = 95;

    /// <summary>GS1 minimum quiet zone on each side.</summary>
    public const int QuietZone = 9;

    /// <summary>Encodes 11 or 12 digits as a UPC-A symbol.</summary>
    /// <param name="content">11 digits (the check digit is calculated) or 12 digits (the check digit is verified).</param>
    /// <returns>The 95-module symbol; <see cref="BarcodeSymbol.Text"/> holds the 12 digits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is not 11 or 12 ASCII digits, or its 12th digit is not the correct check digit.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length is not (11 or 12))
            throw new InvalidBarcodeException($"UPC-A requires 11 or 12 digits, got {content.Length}.");

        Span<int> digits = stackalloc int[12];
        ReadDigits(content, digits, "UPC-A");

        var check = ChecksumCalculator.Gs1CheckDigit(content.AsSpan(0, 11));
        if (content.Length == 12 && digits[11] != check)
            throw new InvalidBarcodeException($"UPC-A check digit should be {check}, got {digits[11]}.");
        digits[11] = check;

        // UPC-A is EAN-13 with a leading 0, so the left half is all L-code.
        var modules = new bool[ModuleCount];
        var pos = 0;
        Put(modules, ref pos, 0b101, 3);
        for (var i = 0; i < 6; i++) Put(modules, ref pos, L[digits[i]], 7);
        Put(modules, ref pos, 0b01010, 5);
        for (var i = 6; i < 12; i++) Put(modules, ref pos, R[digits[i]], 7);
        Put(modules, ref pos, 0b101, 3);

        var text = content.Length == 12 ? content : content + (char)('0' + check);
        TextSegment[] segments =
        [
            new(text.Substring(0, 1), -8, -1),
            new(text.Substring(1, 5), 10, 45),
            new(text.Substring(6, 5), 50, 85),
            new(text.Substring(11, 1), 96, 103),
        ];
        return new BarcodeSymbol(BarcodeMatrix.Wrap(ModuleCount, 1, modules), text, QuietZone, segments);
    }
}
