using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Validation;

namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>
/// Code 128 with automatic choice of code sets A, B and C. Accepts ASCII 0-127. The start code, latches (CODE A/B/C)
/// and single-character SHIFTs are chosen by dynamic programming, so the symbol has the fewest possible characters.
/// </summary>
public sealed class Code128Encoder : IBarcodeEncoder
{
    /// <summary>Minimum quiet zone required by ISO/IEC 15417, in modules.</summary>
    public const int QuietZone = 10;

    private const int SetA = 0, SetB = 1, SetC = 2;
    private const int Shift = 98, CodeC = 99, CodeB = 100, CodeA = 101, Fnc1 = 102, StartA = 103, Stop = 106;
    private const int StopPattern = 0b1100011101011;
    private const int Unreachable = int.MaxValue / 2;

    // Dark/light run widths of symbol values 0-105, each 11 modules.
    private static readonly int[] Widths =
    [
        212222, 222122, 222221, 121223, 121322, 131222, 122213, 122312, 132212, 221213,
        221312, 231212, 112232, 122132, 122231, 113222, 123122, 123221, 223211, 221132,
        221231, 213212, 223112, 312131, 311222, 321122, 321221, 312212, 322112, 322211,
        212123, 212321, 232121, 111323, 131123, 131321, 112313, 132113, 132311, 211313,
        231113, 231311, 112133, 112331, 132131, 113123, 113321, 133121, 313121, 211331,
        231131, 213113, 213311, 213131, 311123, 311321, 331121, 312113, 312311, 332111,
        314111, 221411, 431111, 111224, 111422, 121124, 121421, 141122, 141221, 112214,
        112412, 122114, 122411, 142112, 142211, 241211, 221114, 413111, 241112, 134111,
        111242, 121142, 121241, 114212, 124112, 124211, 411212, 421112, 421211, 212141,
        214121, 412121, 111143, 111341, 131141, 114113, 114311, 411113, 411311, 113141,
        114131, 311141, 411131, 211412, 211214, 211232,
    ];

    // 11-bit module patterns, MSB = leftmost module.
    private static readonly ushort[] Patterns = BuildPatterns();

    /// <summary>Encodes a string as a Code 128 symbol, choosing the code sets automatically.</summary>
    /// <param name="content">ASCII 0-127 characters.</param>
    /// <returns>The symbol; <see cref="BarcodeSymbol.Text"/> holds <paramref name="content"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is empty or contains a character above ASCII 127.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length == 0) throw new InvalidBarcodeException("Code 128 content cannot be empty.");
        for (var i = 0; i < content.Length; i++)
        {
            if (content[i] > 127)
                throw new InvalidBarcodeException($"Code 128 accepts ASCII 0-127 only; found U+{(int)content[i]:X4} at position {i}.");
        }

        return new BarcodeSymbol(EncodeModules(content.AsSpan(), gsIsFnc1: false), content, QuietZone);
    }

    /// <summary>
    /// Encodes pre-validated ASCII. With <paramref name="gsIsFnc1"/>, every GS (U+001D) becomes the FNC1 function
    /// character, which is how GS1-128 injects the leading FNC1 and the field separators.
    /// </summary>
    internal static BarcodeMatrix EncodeModules(ReadOnlySpan<char> data, bool gsIsFnc1)
    {
        var n = data.Length;

        // cost[i * 3 + s]: fewest symbols for data[i..] when set s is active at i. Latching twice in a row never helps,
        // so "direct" (encode or shift in s) is solved first and a single latch is layered on top.
        var cells = (n + 1) * 3;
        Span<int> cost = cells <= 384 ? stackalloc int[cells] : new int[cells];
        Span<int> direct = cells <= 384 ? stackalloc int[cells] : new int[cells];
        Span<sbyte> latchTo = cells <= 384 ? stackalloc sbyte[cells] : new sbyte[cells];
        Span<bool> useShift = cells <= 384 ? stackalloc bool[cells] : new bool[cells];
        cost[n * 3] = cost[n * 3 + 1] = cost[n * 3 + 2] = 0;
        direct[n * 3] = direct[n * 3 + 1] = direct[n * 3 + 2] = 0;

        for (var i = n - 1; i >= 0; i--)
        {
            var c = data[i];
            var fnc1 = gsIsFnc1 && c == '\u001D';
            var pair = i + 1 < n && IsDigit(c) && IsDigit(data[i + 1]);
            var inA = fnc1 || c < 96;
            var inB = fnc1 || c >= 32;
            var row = i * 3;
            var next = row + 3;

            direct[row + SetA] = inA ? 1 + cost[next + SetA] : 2 + cost[next + SetA];
            direct[row + SetB] = inB ? 1 + cost[next + SetB] : 2 + cost[next + SetB];
            useShift[row + SetA] = !inA;
            useShift[row + SetB] = !inB;
            direct[row + SetC] = fnc1 ? 1 + cost[next + SetC] : pair ? 1 + cost[next + 3 + SetC] : Unreachable;

            for (var s = 0; s < 3; s++)
            {
                var best = direct[row + s];
                sbyte to = -1;
                for (var t = 0; t < 3; t++)
                {
                    // Strict "<" keeps the current set on ties, so latches only happen when they save a symbol.
                    if (t != s && 1 + direct[row + t] < best)
                    {
                        best = 1 + direct[row + t];
                        to = (sbyte)t;
                    }
                }

                cost[row + s] = best;
                latchTo[row + s] = to;
            }
        }

        var set = SetC;
        for (var s = SetB; s >= SetA; s--)
        {
            // Ties prefer C, then B, then A.
            if (direct[s] < direct[set]) set = s;
        }

        var count = 2 + direct[set]; // start + data symbols + check (stop is separate)
        Span<int> values = count <= 256 ? stackalloc int[count] : new int[count];
        var v = 0;
        values[v++] = StartA + set;
        for (var i = 0; i < n;)
        {
            var row = i * 3;
            if (i > 0 && latchTo[row + set] >= 0)
            {
                set = latchTo[row + set];
                values[v++] = set == SetA ? CodeA : set == SetB ? CodeB : CodeC;
            }

            var c = data[i];
            if (gsIsFnc1 && c == '\u001D')
            {
                values[v++] = Fnc1;
                i++;
            }
            else if (set == SetC)
            {
                values[v++] = (c - '0') * 10 + (data[i + 1] - '0');
                i += 2;
            }
            else
            {
                if (useShift[row + set])
                {
                    values[v++] = Shift;
                    values[v++] = set == SetA ? c - 32 : AValue(c);
                }
                else values[v++] = set == SetA ? AValue(c) : c - 32;

                i++;
            }
        }

        values[v] = ChecksumCalculator.Mod103(values.Slice(0, v));

        var width = count * 11 + 13;
        var modules = new bool[width];
        var pos = 0;
        for (var i = 0; i < count; i++)
        {
            Put(modules, ref pos, Patterns[values[i]], 11);
        }

        Put(modules, ref pos, StopPattern, 13);
        return BarcodeMatrix.Wrap(width, 1, modules);
    }

    private static bool IsDigit(char c) => (uint)(c - '0') <= 9;

    // Set A maps ASCII 32-95 to 0-63 and control characters 0-31 to 64-95.
    private static int AValue(char c) => c < 32 ? c + 64 : c - 32;

    private static void Put(bool[] modules, ref int pos, int bits, int count)
    {
        for (var i = count - 1; i >= 0; i--)
        {
            modules[pos++] = (bits >> i & 1) == 1;
        }
    }

    private static ushort[] BuildPatterns()
    {
        var patterns = new ushort[Widths.Length];
        for (var v = 0; v < Widths.Length; v++)
        {
            var bits = 0;
            var dark = true;
            for (var divisor = 100000; divisor > 0; divisor /= 10)
            {
                var run = Widths[v] / divisor % 10;
                for (var k = 0; k < run; k++)
                {
                    bits = bits << 1 | (dark ? 1 : 0);
                }

                dark = !dark;
            }

            patterns[v] = (ushort)bits;
        }

        return patterns;
    }
}
