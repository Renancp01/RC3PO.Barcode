using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Validation;

namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>
/// ITF-14 (GTIN-14 on Interleaved 2 of 5, wide ratio 3). Accepts 13 digits (check digit is calculated) or
/// 14 digits (check digit is verified). <see cref="BarcodeSymbol.Text"/> holds the 14 digits.
/// </summary>
// shortcut: no bearer bars, add them to BarcodeLayout/renderers when printing ITF-14 on corrugated cartons.
public sealed class Itf14Encoder : IBarcodeEncoder
{
    /// <summary>Minimum quiet zone (10 narrow modules).</summary>
    public const int QuietZone = 10;

    private const int Wide = 3;

    /// <summary>Encodes 13 or 14 digits as an ITF-14 symbol.</summary>
    /// <param name="content">13 digits (the check digit is calculated) or 14 digits (the check digit is verified).</param>
    /// <returns>The symbol; <see cref="BarcodeSymbol.Text"/> holds the 14 digits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is not 13 or 14 ASCII digits, or its 14th digit is not the correct check digit.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length is not (13 or 14))
            throw new InvalidBarcodeException($"ITF-14 requires 13 or 14 digits, got {content.Length}.");
        Interleaved2Of5Encoder.ValidateDigits(content, "ITF-14");

        var check = ChecksumCalculator.Gs1CheckDigit(content.AsSpan(0, 13));
        if (content.Length == 14 && content[13] - '0' != check)
            throw new InvalidBarcodeException($"ITF-14 check digit should be {check}, got {content[13]}.");

        var text = content.Length == 14 ? content : content + (char)('0' + check);
        return Interleaved2Of5Encoder.Encode(text, Wide, QuietZone);
    }
}
