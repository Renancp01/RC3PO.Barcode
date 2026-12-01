using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>
/// Code 39 with a 3:1 wide-to-narrow ratio. The '*' start/stop characters are added automatically.
/// Standard mode accepts the 43-character set (0-9, A-Z, space, - . $ / + %) and rejects '*'.
/// Full ASCII mode encodes ASCII 0-127 (including '*') as two-character sequences; scanners must have
/// Full ASCII enabled to read them back.
/// </summary>
public sealed class Code39Encoder : IBarcodeEncoder
{
    /// <summary>Minimum quiet zone (10 narrow modules).</summary>
    public const int QuietZone = 10;

    private const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. $/+%";
    private const int StartStop = 0x094;
    private const int Wide = 3;

    // 6 narrow + 3 wide elements, plus the narrow inter-character gap.
    private const int SymbolWidth = 6 + 3 * Wide + 1;

    // 9 elements per character, MSB first, 1 = wide; indexed like Alphabet.
    private static readonly short[] Patterns =
    [
        0x034, 0x121, 0x061, 0x160, 0x031, 0x130, 0x070, 0x025, 0x124, 0x064, // 0-9
        0x109, 0x049, 0x148, 0x019, 0x118, 0x058, 0x00D, 0x10C, 0x04C, 0x01C, // A-J
        0x103, 0x043, 0x142, 0x013, 0x112, 0x052, 0x007, 0x106, 0x046, 0x016, // K-T
        0x181, 0x0C1, 0x1C0, 0x091, 0x190, 0x0D0, 0x085, 0x184, 0x0C4, 0x0A8, // U-Z - . space $
        0x0A2, 0x08A, 0x02A, // / + %
    ];

    private static readonly sbyte[] Values = BuildValues();
    private static readonly string[] FullAscii = BuildFullAscii();

    private readonly bool _extended;
    private readonly bool _checkDigit;

    /// <summary>Creates a Code 39 encoder.</summary>
    /// <param name="extended">Full ASCII mode.</param>
    /// <param name="checkDigit">Append the Modulo 43 check character (computed over the encoded characters).</param>
    public Code39Encoder(bool extended = false, bool checkDigit = false)
    {
        _extended = extended;
        _checkDigit = checkDigit;
    }

    /// <summary>Encodes a string as a Code 39 symbol, adding the <c>*</c> start and stop characters.</summary>
    /// <param name="content">Characters from the standard 43-character set, or ASCII 0-127 in Full ASCII mode.</param>
    /// <returns>The symbol; <see cref="BarcodeSymbol.Text"/> holds <paramref name="content"/> without the check character.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is empty or contains a character that cannot be encoded in the selected mode.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length == 0) throw new InvalidBarcodeException("Code 39 content cannot be empty.");

        var count = 2 + (_checkDigit ? 1 : 0);
        for (var i = 0; i < content.Length; i++)
        {
            var c = content[i];
            if (_extended)
            {
                if (c > 127) throw Invalid(c, i, "Full ASCII mode accepts ASCII 0-127 only");
                count += FullAscii[c].Length;
            }
            else
            {
                if (c > 127 || Values[c] < 0) throw Invalid(c, i, "use Full ASCII mode for other characters");
                count++;
            }
        }

        // The last character has no trailing gap.
        var width = count * SymbolWidth - 1;
        var modules = new bool[width];
        var pos = Put(modules, 0, StartStop);
        var sum = 0;
        foreach (var c in content)
        {
            if (_extended)
            {
                foreach (var e in FullAscii[c])
                {
                    var value = Values[e];
                    sum += value;
                    pos = Put(modules, pos, Patterns[value]);
                }
            }
            else
            {
                var value = Values[c];
                sum += value;
                pos = Put(modules, pos, Patterns[value]);
            }
        }

        if (_checkDigit) pos = Put(modules, pos, Patterns[sum % 43]);
        Put(modules, pos, StartStop);

        return new BarcodeSymbol(BarcodeMatrix.Wrap(width, 1, modules), content, QuietZone);
    }

    private static int Put(bool[] modules, int pos, int pattern) => WideNarrow.Write(modules, pos, pattern, 9, Wide) + 1;

    private static InvalidBarcodeException Invalid(char c, int position, string hint) =>
        new($"Code 39 cannot encode '{c}' at position {position}; {hint}.");

    private static sbyte[] BuildValues()
    {
        var values = new sbyte[128];
        for (var i = 0; i < values.Length; i++) values[i] = -1;
        for (var i = 0; i < Alphabet.Length; i++) values[Alphabet[i]] = (sbyte)i;
        return values;
    }

    private static string[] BuildFullAscii()
    {
        var table = new string[128];
        for (var c = 0; c < table.Length; c++)
        {
            table[c] = c switch
            {
                0 => "%U",
                <= 26 => "$" + (char)('A' + c - 1),
                <= 31 => "%" + (char)('A' + c - 27),
                ' ' or '-' or '.' or >= '0' and <= '9' or >= 'A' and <= 'Z' => ((char)c).ToString(),
                <= '/' => "/" + (char)('A' + c - '!'),
                ':' => "/Z",
                <= '?' => "%" + (char)('F' + c - ';'),
                '@' => "%V",
                <= '_' => "%" + (char)('K' + c - '['),
                '`' => "%W",
                <= 'z' => "+" + (char)('A' + c - 'a'),
                _ => "%" + (char)('P' + c - '{'),
            };
        }

        return table;
    }
}
