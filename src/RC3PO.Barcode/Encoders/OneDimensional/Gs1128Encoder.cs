using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Validation;

namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>
/// GS1-128: Code 128 starting with FNC1, carrying GS1 Application Identifiers. Input is written with the AIs in
/// parentheses, e.g. <c>(01)09501101530003(17)250101(10)ABC123</c>, which is also the human-readable text.
/// Predefined fixed-length AIs (00, 01, 02, 11-17, 20, 31nn-36nn, 410-417) are checked for length and digits, and
/// 00/01/02/41n for their GS1 check digit. Every other variable-length field is followed by an FNC1 separator unless it is last.
/// </summary>
public sealed class Gs1128Encoder : IBarcodeEncoder
{
    /// <summary>Minimum quiet zone required by ISO/IEC 15417, in modules.</summary>
    public const int QuietZone = 10;

    /// <summary>GS1 General Specifications limit: AI digits plus data, FNC1 characters excluded.</summary>
    public const int MaxDataLength = 48;

    private const int MaxVariableLength = 90;

    /// <summary>Encodes GS1 Application Identifiers as a GS1-128 symbol.</summary>
    /// <param name="content">Application Identifiers and values with each AI in parentheses, e.g. <c>(01)09501101530003(10)ABC123</c>.</param>
    /// <returns>The symbol; <see cref="BarcodeSymbol.Text"/> holds <paramref name="content"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is empty, malformed, has an AI value that fails its length, digit, check digit or character set rule, or exceeds <see cref="MaxDataLength"/> data characters.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length == 0) throw new InvalidBarcodeException("GS1-128 content cannot be empty.");
        if (content[0] != '(') throw new InvalidBarcodeException("GS1-128 content must start with an Application Identifier in parentheses, e.g. (01).");

        // Parentheses become FNC1 or nothing, so the encoded data is never longer than the input.
        Span<char> data = content.Length <= 256 ? stackalloc char[content.Length] : new char[content.Length];
        var length = 0;
        data[length++] = '\u001D'; // leading FNC1
        var dataChars = 0;
        var pos = 0;
        while (pos < content.Length)
        {
            var close = content.IndexOf(')', pos + 1);
            if (close < 0) throw new InvalidBarcodeException($"Unclosed Application Identifier at position {pos}.");
            var ai = content.AsSpan(pos + 1, close - pos - 1);
            if (ai.Length is < 2 or > 4 || !AllDigits(ai))
                throw new InvalidBarcodeException($"Application Identifier must be 2 to 4 digits; got '({ai.ToString()})'.");

            var next = content.IndexOf('(', close + 1);
            if (next < 0) next = content.Length;
            var value = content.AsSpan(close + 1, next - close - 1);
            if (value.IsEmpty) throw new InvalidBarcodeException($"Application Identifier ({ai.ToString()}) has no data.");

            var fixedLength = Validate(ai, value);
            ai.CopyTo(data.Slice(length));
            length += ai.Length;
            value.CopyTo(data.Slice(length));
            length += value.Length;
            dataChars += ai.Length + value.Length;
            if (fixedLength == 0 && next < content.Length) data[length++] = '\u001D'; // separator after a variable-length field

            pos = next;
        }

        if (dataChars > MaxDataLength)
            throw new InvalidBarcodeException($"GS1-128 holds at most {MaxDataLength} data characters (AIs included), got {dataChars}.");

        return new BarcodeSymbol(Code128Encoder.EncodeModules(data.Slice(0, length), gsIsFnc1: true), content, QuietZone);
    }

    // Returns the fixed data length of a predefined AI, or 0 for a variable-length one.
    private static int Validate(ReadOnlySpan<char> ai, ReadOnlySpan<char> value)
    {
        var prefix = (ai[0] - '0') * 10 + (ai[1] - '0');
        int aiLength, dataLength;
        var checkDigit = false;
        switch (prefix)
        {
            case 0:
                (aiLength, dataLength, checkDigit) = (2, 18, true);
                break;
            case 1 or 2:
                (aiLength, dataLength, checkDigit) = (2, 14, true);
                break;
            case >= 11 and <= 17:
                (aiLength, dataLength) = (2, 6);
                break;
            case 20:
                (aiLength, dataLength) = (2, 2);
                break;
            case >= 31 and <= 36:
                (aiLength, dataLength) = (4, 6);
                break;
            case 41 when ai.Length == 3 && ai[2] <= '7':
                (aiLength, dataLength, checkDigit) = (3, 13, true);
                break;
            default:
                // shortcut: other AIs only get the generic 2-4 digit / 1-90 GS1 character rule, upgrade to the full GS1 AI table when exact per-AI lengths matter.
                if (value.Length > MaxVariableLength)
                    throw new InvalidBarcodeException($"AI ({ai.ToString()}) data exceeds {MaxVariableLength} characters.");
                for (var i = 0; i < value.Length; i++)
                {
                    if (!IsGs1Char(value[i]))
                        throw new InvalidBarcodeException($"AI ({ai.ToString()}) contains '{value[i]}', which is outside the GS1 character set.");
                }

                return 0;
        }

        if (ai.Length != aiLength)
            throw new InvalidBarcodeException($"Application Identifier ({ai.ToString()}) must have {aiLength} digits.");
        if (value.Length != dataLength || !AllDigits(value))
            throw new InvalidBarcodeException($"AI ({ai.ToString()}) requires exactly {dataLength} digits, got '{value.ToString()}'.");
        if (checkDigit)
        {
            var expected = ChecksumCalculator.Gs1CheckDigit(value.Slice(0, dataLength - 1));
            if (value[dataLength - 1] - '0' != expected)
                throw new InvalidBarcodeException($"AI ({ai.ToString()}) check digit should be {expected}, got {value[dataLength - 1]}.");
        }

        return dataLength;
    }

    private static bool AllDigits(ReadOnlySpan<char> s)
    {
        for (var i = 0; i < s.Length; i++)
        {
            if ((uint)(s[i] - '0') > 9) return false;
        }

        return true;
    }

    // GS1 AI encodable character set 82: printable ASCII except space # $ @ [ \ ] ^ ` { | } ~.
    private static bool IsGs1Char(char c) =>
        c is >= '!' and <= 'z' && c is not ('#' or '$' or '@' or '[' or '\\' or ']' or '^' or '`');
}
