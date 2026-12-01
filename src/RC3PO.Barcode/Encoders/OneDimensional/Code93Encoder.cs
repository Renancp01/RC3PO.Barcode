using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>
/// Code 93 for ASCII 0-127. Characters outside the 43-character set are sent as a shift character
/// ($) (%) (/) (+) plus a letter (Full ASCII). The mandatory C and K check characters are appended.
/// </summary>
public sealed class Code93Encoder : IBarcodeEncoder
{
    /// <summary>Minimum quiet zone (10 modules).</summary>
    public const int QuietZone = 10;

    private const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. $/+%";
    private const int SymbolWidth = 9;
    private const int StartStop = 0x15E;

    // Shift characters by value.
    private const int ShiftDollar = 43, ShiftPercent = 44, ShiftSlash = 45, ShiftPlus = 46;

    // 9 modules per character, MSB first, 1 = dark; values 0-46.
    private static readonly short[] Patterns =
    [
        0x114, 0x148, 0x144, 0x142, 0x128, 0x124, 0x122, 0x150, 0x112, 0x10A, // 0-9
        0x1A8, 0x1A4, 0x1A2, 0x194, 0x192, 0x18A, 0x168, 0x164, 0x162, 0x134, // A-J
        0x11A, 0x158, 0x14C, 0x146, 0x12C, 0x116, 0x1B4, 0x1B2, 0x1AC, 0x1A6, // K-T
        0x196, 0x19A, 0x16C, 0x166, 0x136, 0x13A, // U-Z
        0x12E, 0x1D4, 0x1D2, 0x1CA, 0x16E, 0x176, 0x1AE, // - . space $ / + %
        0x126, 0x1DA, 0x1D6, 0x132, // ($) (%) (/) (+)
    ];

    // Per ASCII code: value of the shift character (-1 when the character is in the base set) and of the data character.
    private static readonly sbyte[] Shifts = new sbyte[128];
    private static readonly sbyte[] Values = new sbyte[128];

    static Code93Encoder()
    {
        for (var c = 0; c < 128; c++)
        {
            var index = Alphabet.IndexOf((char)c);
            var (shift, letter) = index >= 0 ? (-1, '\0') : c switch
            {
                0 => (ShiftPercent, 'U'),
                <= 26 => (ShiftDollar, (char)('A' + c - 1)),
                <= 31 => (ShiftPercent, (char)('A' + c - 27)),
                <= ',' => (ShiftSlash, (char)('A' + c - '!')),
                ':' => (ShiftSlash, 'Z'),
                <= '?' => (ShiftPercent, (char)('F' + c - ';')),
                '@' => (ShiftPercent, 'V'),
                <= '_' => (ShiftPercent, (char)('K' + c - '[')),
                '`' => (ShiftPercent, 'W'),
                <= 'z' => (ShiftPlus, (char)('A' + c - 'a')),
                _ => (ShiftPercent, (char)('P' + c - '{')),
            };
            Shifts[c] = (sbyte)shift;
            Values[c] = (sbyte)(index >= 0 ? index : Alphabet.IndexOf(letter));
        }
    }

    /// <summary>Encodes a string as a Code 93 symbol, appending the C and K check characters.</summary>
    /// <param name="content">ASCII 0-127 characters.</param>
    /// <returns>The symbol; <see cref="BarcodeSymbol.Text"/> holds <paramref name="content"/> without the check characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is empty or contains a character above ASCII 127.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length == 0) throw new InvalidBarcodeException("Code 93 content cannot be empty.");

        var count = 0;
        for (var i = 0; i < content.Length; i++)
        {
            var c = content[i];
            if (c > 127) throw new InvalidBarcodeException($"Code 93 accepts ASCII 0-127 only; found '{c}' at position {i}.");
            count += Shifts[c] < 0 ? 1 : 2;
        }

        // start + data + C + K + stop + termination bar
        var width = (count + 4) * SymbolWidth + 1;
        var modules = new bool[width];
        var pos = Put(modules, 0, StartStop);

        // Weights count from the right (C: 1-20 over the data, K: 1-15 over the data and C), so with the
        // data length known up front both sums are built in this single pass.
        int c93 = 0, k93 = 0, index = 0;
        foreach (var c in content)
        {
            if (Shifts[c] >= 0) Data(Shifts[c]);
            Data(Values[c]);
        }

        c93 %= 47;
        k93 = (k93 + c93) % 47;
        pos = Put(modules, pos, Patterns[c93]);
        pos = Put(modules, pos, Patterns[k93]);
        pos = Put(modules, pos, StartStop);
        modules[pos] = true;

        return new BarcodeSymbol(BarcodeMatrix.Wrap(width, 1, modules), content, QuietZone);

        void Data(int value)
        {
            var fromRight = count - 1 - index++;
            c93 += value * (fromRight % 20 + 1);
            k93 += value * ((fromRight + 1) % 15 + 1);
            pos = Put(modules, pos, Patterns[value]);
        }
    }

    private static int Put(bool[] modules, int pos, int bits)
    {
        for (var i = SymbolWidth - 1; i >= 0; i--)
        {
            modules[pos++] = (bits >> i & 1) == 1;
        }

        return pos;
    }
}
