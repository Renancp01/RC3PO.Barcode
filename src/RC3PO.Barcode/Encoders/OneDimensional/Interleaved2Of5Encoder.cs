using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Validation;

namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>
/// Interleaved 2 of 5 (ITF), the symbology of FEBRABAN boletos (44 digits). Requires an even number of digits.
/// With <c>checkDigit</c>, a GS1 Modulo 10 check digit is appended and a leading zero is added when needed to
/// keep the count even, so any length is accepted. <see cref="BarcodeSymbol.Text"/> holds the encoded digits.
/// </summary>
public sealed class Interleaved2Of5Encoder : IBarcodeEncoder
{
    /// <summary>Minimum quiet zone (10 narrow modules).</summary>
    public const int QuietZone = 10;

    // 5 elements per digit, MSB first, 1 = wide.
    private static readonly byte[] Patterns = [0x06, 0x11, 0x09, 0x18, 0x05, 0x14, 0x0C, 0x03, 0x12, 0x0A];

    private readonly bool _checkDigit;
    private readonly int _wideRatio;

    /// <summary>Creates an Interleaved 2 of 5 encoder.</summary>
    /// <param name="checkDigit">Append a GS1 Modulo 10 check digit.</param>
    /// <param name="wideRatio">Wide element width in modules: 2 or 3.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="wideRatio"/> is not 2 or 3.</exception>
    public Interleaved2Of5Encoder(bool checkDigit = false, int wideRatio = 3)
    {
        if (wideRatio is not (2 or 3))
            throw new ArgumentOutOfRangeException(nameof(wideRatio), wideRatio, "Wide ratio must be 2 or 3.");
        _checkDigit = checkDigit;
        _wideRatio = wideRatio;
    }

    /// <summary>Encodes a string of digits as an Interleaved 2 of 5 symbol.</summary>
    /// <param name="content">ASCII digits only; an even count unless <c>checkDigit</c> was set in the constructor.</param>
    /// <returns>The symbol; <see cref="BarcodeSymbol.Text"/> holds the encoded digits, including the check digit and any leading zero added for it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is empty, contains a non-digit, or has an odd length while no check digit is requested.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        ValidateDigits(content, "Interleaved 2 of 5");

        var text = content;
        if (_checkDigit)
        {
            var pad = content.Length % 2 == 0 ? 1 : 0;
            var digits = new char[pad + content.Length + 1];
            if (pad == 1) digits[0] = '0';
            content.CopyTo(0, digits, pad, content.Length);
            digits[digits.Length - 1] = (char)('0' + ChecksumCalculator.Gs1CheckDigit(content.AsSpan()));
            text = new string(digits);
        }
        else if (content.Length % 2 != 0)
        {
            throw new InvalidBarcodeException(
                $"Interleaved 2 of 5 requires an even number of digits, got {content.Length}; enable checkDigit to accept odd lengths.");
        }

        return Encode(text, _wideRatio, QuietZone);
    }

    /// <summary>Symbol for already validated digits of even length.</summary>
    internal static BarcodeSymbol Encode(string digits, int wide, int quietZone)
    {
        // start (4 narrow) + pairs (6 narrow, 4 wide) + stop (wide bar, 2 narrow)
        var width = 4 + digits.Length / 2 * (6 + 4 * wide) + wide + 2;
        var modules = new bool[width];
        modules[0] = true;
        modules[2] = true;
        var pos = 4;
        for (var i = 0; i < digits.Length; i += 2)
        {
            // The first digit of a pair sets the bar widths, the second the space widths.
            int bars = Patterns[digits[i] - '0'], spaces = Patterns[digits[i + 1] - '0'];
            for (var bit = 4; bit >= 0; bit--)
            {
                var bar = (bars >> bit & 1) == 1 ? wide : 1;
                for (var k = 0; k < bar; k++) modules[pos + k] = true;
                pos += bar + ((spaces >> bit & 1) == 1 ? wide : 1);
            }
        }

        for (var k = 0; k < wide; k++) modules[pos + k] = true;
        modules[pos + wide + 1] = true;

        return new BarcodeSymbol(BarcodeMatrix.Wrap(width, 1, modules), digits, quietZone);
    }

    internal static void ValidateDigits(string content, string symbology)
    {
        if (content.Length == 0) throw new InvalidBarcodeException($"{symbology} content cannot be empty.");
        for (var i = 0; i < content.Length; i++)
        {
            if ((uint)(content[i] - '0') > 9)
                throw new InvalidBarcodeException($"{symbology} accepts digits only; found '{content[i]}' at position {i}.");
        }
    }
}
