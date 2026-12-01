using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Validation;
using static RC3PO.Barcode.Encoders.OneDimensional.UpcEanCodes;

namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>
/// EAN-8 (GS1). Accepts 7 digits (check digit is calculated) or 8 digits (check digit is verified).
/// Output is 67 modules with the GS1 text layout: two groups of four under the halves, guard bars extended.
/// </summary>
public sealed class Ean8Encoder : IBarcodeEncoder
{
    private const int ModuleCount = 67;

    /// <summary>GS1 minimum quiet zone on each side.</summary>
    public const int QuietZone = 7;

    /// <summary>Encodes 7 or 8 digits as an EAN-8 symbol.</summary>
    /// <param name="content">7 digits (the check digit is calculated) or 8 digits (the check digit is verified).</param>
    /// <returns>The 67-module symbol; <see cref="BarcodeSymbol.Text"/> holds the 8 digits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is not 7 or 8 ASCII digits, or its 8th digit is not the correct check digit.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length is not (7 or 8))
            throw new InvalidBarcodeException($"EAN-8 requires 7 or 8 digits, got {content.Length}.");

        Span<int> digits = stackalloc int[8];
        ReadDigits(content, digits, "EAN-8");

        var check = ChecksumCalculator.Gs1CheckDigit(content.AsSpan(0, 7));
        if (content.Length == 8 && digits[7] != check)
            throw new InvalidBarcodeException($"EAN-8 check digit should be {check}, got {digits[7]}.");
        digits[7] = check;

        var modules = new bool[ModuleCount];
        var pos = 0;
        Put(modules, ref pos, 0b101, 3);
        for (var i = 0; i < 4; i++) Put(modules, ref pos, L[digits[i]], 7);
        Put(modules, ref pos, 0b01010, 5);
        for (var i = 4; i < 8; i++) Put(modules, ref pos, R[digits[i]], 7);
        Put(modules, ref pos, 0b101, 3);

        var text = content.Length == 8 ? content : content + (char)('0' + check);
        TextSegment[] segments =
        [
            new(text.Substring(0, 4), 3, 31),
            new(text.Substring(4, 4), 36, 64),
        ];
        return new BarcodeSymbol(BarcodeMatrix.Wrap(ModuleCount, 1, modules), text, QuietZone, segments);
    }
}
