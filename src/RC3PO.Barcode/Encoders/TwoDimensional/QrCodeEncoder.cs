using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;
using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Encoders.TwoDimensional;

/// <summary>
/// QR Code Model 2 (ISO/IEC 18004), versions 1-40. Picks the smallest version that fits, the cheapest mix of
/// numeric, alphanumeric and byte segments, and the mask with the lowest penalty. Byte mode is UTF-8; content with
/// non-ASCII characters is prefixed with ECI 26 (UTF-8) so decoders do not guess the charset, while plain ASCII
/// stays ECI-free for older scanners. Raw bytes (<see cref="Encode(ReadOnlySpan{byte})"/>) go in one byte segment
/// as-is, without ECI.
/// </summary>
public sealed class QrCodeEncoder : IBinaryBarcodeEncoder
{
    /// <summary>Minimum quiet zone required by ISO/IEC 18004, in modules.</summary>
    public const int QuietZone = 4;

    private const int MaxVersion = 40;
    private const int Versions = MaxVersion + 1; // tables are indexed by version, slot 0 unused

    private const int ModeNumeric = 0;
    private const int ModeAlphanumeric = 1;
    private const int ModeByte = 2;

    // Error correction codewords per block, by level (L, M, Q, H) then version.
    private static readonly byte[] EccPerBlock =
    [
        0, 7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30,
        0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28,
        0, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30,
        0, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30,
    ];

    // Error correction blocks, by level (L, M, Q, H) then version.
    private static readonly byte[] BlockCount =
    [
        0, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8, 8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25,
        0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49,
        0, 1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68,
        0, 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81,
    ];

    // Character count indicator width, by mode then version range (1-9, 10-26, 27-40).
    private static readonly byte[] CountBits = [10, 12, 14, 9, 11, 13, 8, 16, 16];

    private static readonly byte[] ModeIndicator = [0b0001, 0b0010, 0b0100];

    private static readonly string[] ModeUnit = ["digits", "alphanumeric characters", "UTF-8 bytes"];

    private static readonly string AlphanumericChars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";

    // Throws instead of silently replacing lone surrogates with U+FFFD.
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

    private static readonly byte[] Exp = new byte[512]; // doubled so Exp[log a + log b] needs no modulo
    private static readonly byte[] Log = new byte[256];
    private static readonly sbyte[] AlphanumericValue = new sbyte[128];
    private static readonly int[] TotalCodewords = new int[Versions];
    private static readonly int[] DataCodewords = new int[4 * Versions];
    private static readonly byte[][] AlignmentPositions = new byte[Versions][];
    private static readonly int[] VersionInfo = new int[Versions];
    private static readonly int[] FormatInfo = new int[4 * 8];
    private static readonly byte[]?[] GeneratorLogs = new byte[31][];

    // Every mask repeats with period 12 on both axes (lcm of 2, 3, 4, 6), so one 12x12 tile per mask covers any size.
    private const int Tile = 12;
    private static readonly bool[] MaskTiles = new bool[8 * Tile * Tile];

    private readonly int _level;

    // Logo side per level (L, M, Q, H) as a fraction of the width: the measured worst case across symbol sizes,
    // minus a margin (QrCodeLogoTests). The blank area under the logo is what error correction has to recover.
    private static readonly double[] MaxLogoSizes = [0.14, 0.22, 0.28, 0.34];
    private readonly int _minVersion;

    static QrCodeEncoder()
    {
        for (int i = 0, x = 1; i < 255; i++)
        {
            Exp[i] = (byte)x;
            Log[x] = (byte)i;
            x <<= 1;
            if (x >= 256) x ^= 0x11D;
        }

        for (var i = 255; i < Exp.Length; i++) Exp[i] = Exp[i - 255];

        AlphanumericValue.AsSpan().Fill(-1);
        for (var i = 0; i < AlphanumericChars.Length; i++) AlphanumericValue[AlphanumericChars[i]] = (sbyte)i;

        for (var version = 1; version <= MaxVersion; version++)
        {
            var size = 17 + 4 * version;
            var rawModules = (16 * version + 128) * version + 64;
            if (version >= 2)
            {
                var count = version / 7 + 2;
                rawModules -= (25 * count - 10) * count - 55;
                if (version >= 7) rawModules -= 36;

                // Evenly spaced from the bottom-right, first one always at 6.
                var step = (version * 8 + count * 3 + 5) / (count * 4 - 4) * 2;
                var positions = new byte[count];
                positions[0] = 6;
                for (int i = count - 1, pos = size - 7; i >= 1; i--, pos -= step) positions[i] = (byte)pos;
                AlignmentPositions[version] = positions;
            }
            else
            {
                AlignmentPositions[version] = [];
            }

            TotalCodewords[version] = rawModules / 8;
            for (var level = 0; level < 4; level++)
            {
                var index = level * Versions + version;
                DataCodewords[index] = rawModules / 8 - EccPerBlock[index] * BlockCount[index];
                GeneratorLogs[EccPerBlock[index]] ??= GeneratorPolynomialLogs(EccPerBlock[index]);
            }

            if (version >= 7)
            {
                var rem = version;
                for (var i = 0; i < 12; i++) rem = rem << 1 ^ (rem >> 11) * 0x1F25;
                VersionInfo[version] = version << 12 | rem;
            }
        }

        for (var level = 0; level < 4; level++)
        {
            for (var mask = 0; mask < 8; mask++)
            {
                var data = (level ^ 1) << 3 | mask; // indicator bits: L=01, M=00, Q=11, H=10
                var rem = data;
                for (var i = 0; i < 10; i++) rem = rem << 1 ^ (rem >> 9) * 0x537;
                FormatInfo[level * 8 + mask] = (data << 10 | rem) ^ 0x5412;
            }
        }

        for (var mask = 0; mask < 8; mask++)
        {
            for (var y = 0; y < Tile; y++)
            {
                for (var x = 0; x < Tile; x++)
                {
                    MaskTiles[(mask * Tile + y) * Tile + x] = mask switch
                    {
                        0 => (x + y) % 2 == 0,
                        1 => y % 2 == 0,
                        2 => x % 3 == 0,
                        3 => (x + y) % 3 == 0,
                        4 => (x / 3 + y / 2) % 2 == 0,
                        5 => x * y % 2 + x * y % 3 == 0,
                        6 => (x * y % 2 + x * y % 3) % 2 == 0,
                        _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
                    };
                }
            }
        }
    }

    /// <summary>Creates a QR Code encoder with the given error correction level and minimum version.</summary>
    /// <param name="level">Error correction level.</param>
    /// <param name="minVersion">Smallest version (1-40) to use, e.g. to keep a fixed symbol size across contents.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not a defined <see cref="QrErrorCorrectionLevel"/>, or <paramref name="minVersion"/> is outside 1-40.</exception>
    public QrCodeEncoder(QrErrorCorrectionLevel level = QrErrorCorrectionLevel.M, int minVersion = 1)
    {
        if ((uint)level > (uint)QrErrorCorrectionLevel.H)
            throw new ArgumentOutOfRangeException(nameof(level), level, "Unknown error correction level.");
        if (minVersion is < 1 or > MaxVersion)
            throw new ArgumentOutOfRangeException(nameof(minVersion), minVersion, "Version must be between 1 and 40.");
        _level = (int)level;
        _minVersion = minVersion;
    }

    /// <summary>Encodes text as a QR Code symbol.</summary>
    /// <param name="content">The text to encode.</param>
    /// <returns>The encoded symbol.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is empty, contains an unpaired UTF-16 surrogate, or does not fit version 40 at the configured error correction level.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length == 0) throw new InvalidBarcodeException("QR Code content cannot be empty.");

        // Every character gets the mode that minimizes the total bit count (numeric runs inside text, for example),
        // so mixed content such as a Pix payload fits a smaller version than a single mode would allow.
        DetectMode(content, out var ascii);
        if (!ascii)
        {
            try
            {
                StrictUtf8.GetByteCount(content);
            }
            catch (EncoderFallbackException)
            {
                throw new InvalidBarcodeException("QR Code content contains an unpaired surrogate character.");
            }
        }

        var eciBits = ascii ? 0 : 12;
        var modes = ArrayPool<byte>.Shared.Rent(content.Length * 4); // per char: chosen mode, then 3 back pointers
        var version = 0;
        try
        {
            var charModes = modes.AsSpan(0, content.Length);
            var back = modes.AsSpan(content.Length, content.Length * 3);
            for (var group = 0; group < 3 && version == 0; group++)
            {
                if (LastVersion(group) < _minVersion) continue;

                ChooseModes(content, group, charModes, back);
                var bits = SegmentBits(content, charModes, group);
                if (bits < 0) continue; // a segment overflows this range's character count field
                version = FitVersion(group, bits + eciBits);
            }

            if (version == 0) throw TooLong(content);

            var data = new byte[DataCodewords[_level * Versions + version]];
            var pos = 0;
            if (!ascii)
            {
                Put(data, ref pos, 0b0111, 4);
                Put(data, ref pos, 26, 8);
            }

            var countGroup = CountGroup(version);
            for (var start = 0; start < content.Length;)
            {
                var mode = charModes[start];
                var end = start + 1;
                while (end < content.Length && charModes[end] == mode) end++;
                WriteSegment(data, ref pos, content, start, end - start, mode, CountBits[mode * 3 + countGroup]);
                start = end;
            }

            return Build(data, pos, version);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(modes);
        }
    }

    /// <summary>Encodes raw bytes as-is as a QR Code symbol, with no character set conversion and no ECI.</summary>
    /// <param name="data">The bytes to encode.</param>
    /// <returns>The encoded symbol.</returns>
    /// <exception cref="InvalidBarcodeException"><paramref name="data"/> is empty or does not fit version 40 at the configured error correction level.</exception>
    public BarcodeSymbol Encode(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) throw new InvalidBarcodeException("QR Code data cannot be empty.");

        const int countBase = ModeByte * 3;
        var version = 0;
        for (var group = 0; group < 3 && version == 0; group++)
        {
            // A count too large for the field is also past the range's capacity (255 > 230 bytes at 9-L), so one
            // segment always suffices and splitting would never pick a smaller version.
            var countBits = CountBits[countBase + group];
            if (LastVersion(group) >= _minVersion && data.Length < 1 << countBits)
                version = FitVersion(group, 4 + countBits + data.Length * 8);
        }

        if (version == 0) throw TooLong(ModeByte, data.Length, 4 + CountBits[countBase + 2], "bytes");

        var codewords = new byte[DataCodewords[_level * Versions + version]];
        var pos = 0;
        Put(codewords, ref pos, ModeIndicator[ModeByte], 4);
        Put(codewords, ref pos, data.Length, CountBits[countBase + CountGroup(version)]);
        foreach (var b in data) Put(codewords, ref pos, b, 8);
        return Build(codewords, pos, version);
    }

    private static int CountGroup(int version) => version <= 9 ? 0 : version <= 26 ? 1 : 2;

    private static int LastVersion(int group) => group == 0 ? 9 : group == 1 ? 26 : 40;

    // Smallest version of count-field range `group`, and not below minVersion, whose data capacity holds `bits`; 0 if none.
    private int FitVersion(int group, int bits)
    {
        for (int v = Math.Max(group == 0 ? 1 : LastVersion(group - 1) + 1, _minVersion), last = LastVersion(group); v <= last; v++)
        {
            if (bits <= DataCodewords[_level * Versions + v] * 8) return v;
        }

        return 0;
    }

    // Shared tail of both entry points: pads the data codewords (`bits` used so far), then error correction,
    // placement and mask selection.
    private BarcodeSymbol Build(byte[] data, int bits, int version)
    {
        // Terminator (up to 4 zero bits) and byte alignment are already zero; then alternate the pad codewords.
        for (int i = (Math.Min(bits + 4, data.Length * 8) + 7) >> 3, pad = 0xEC; i < data.Length; i++, pad ^= 0xEC ^ 0x11)
        {
            data[i] = (byte)pad;
        }

        var size = 17 + 4 * version;
        var modules = new bool[size * size];

        // The function map only lives inside this call: rent it instead of allocating.
        var function = ArrayPool<bool>.Shared.Rent(modules.Length);
        int bestMask;
        try
        {
            Array.Clear(function, 0, modules.Length);
            DrawFunctionPatterns(modules, function, size, version);
            PlaceCodewords(modules, function, size, Interleave(data, version));
            bestMask = ChooseMask(modules, function, size);
            ApplyMask(modules, modules, function, size, bestMask);
        }
        finally
        {
            ArrayPool<bool>.Shared.Return(function);
        }

        DrawFormat(modules, null, size, FormatInfo[_level * 8 + bestMask]);
        return new BarcodeSymbol(BarcodeMatrix.Wrap(size, size, modules), null, QuietZone, maxLogoSize: MaxLogoSizes[_level]);
    }

    private static int DetectMode(string content, out bool ascii)
    {
        bool numeric = true, alphanumeric = true;
        foreach (var c in content)
        {
            if (c >= 128)
            {
                ascii = false;
                return ModeByte;
            }

            if ((uint)(c - '0') > 9) numeric = false;
            if (AlphanumericValue[c] < 0) alphanumeric = false;
        }

        ascii = true;
        return numeric ? ModeNumeric : alphanumeric ? ModeAlphanumeric : ModeByte;
    }

    // Reports the capacity in the content's densest single mode, the unit people reason in ("7089 digits").
    private InvalidBarcodeException TooLong(string content)
    {
        var mode = DetectMode(content, out var ascii);
        var count = mode == ModeByte ? StrictUtf8.GetByteCount(content) : content.Length;
        return TooLong(mode, count, (ascii ? 0 : 12) + 4 + CountBits[mode * 3 + 2], ModeUnit[mode]);
    }

    private const int Unencodable = int.MaxValue / 4;

    // Optimal segmentation by dynamic programming over characters, in sixths of a bit (numeric costs 10/3 bits per
    // char, alphanumeric 11/2). cost[m] = cheapest encoding of the prefix ending with the current char in mode m;
    // switching modes rounds the open segment up to whole bits and pays the new segment's header.
    private static void ChooseModes(string content, int group, Span<byte> result, Span<byte> back)
    {
        int head0 = (4 + CountBits[group]) * 6, head1 = (4 + CountBits[3 + group]) * 6, head2 = (4 + CountBits[6 + group]) * 6;
        int cost0 = 0, cost1 = 0, cost2 = 0;
        for (var i = 0; i < content.Length; i++)
        {
            var c = content[i];
            int step0 = (uint)(c - '0') <= 9 ? 20 : Unencodable;
            int step1 = c < 128 && AlphanumericValue[c] >= 0 ? 33 : Unencodable;
            var step2 = 48 * Utf8Length(c);

            int next0, next1, next2;
            byte from0, from1, from2;
            if (i == 0)
            {
                (next0, next1, next2) = (head0, head1, head2);
                from0 = 0;
                from1 = 1;
                from2 = 2;
            }
            else
            {
                int closed0 = (cost0 + 5) / 6 * 6, closed1 = (cost1 + 5) / 6 * 6, closed2 = (cost2 + 5) / 6 * 6;
                next0 = Best(cost0, 0, closed1 + head0, 1, closed2 + head0, 2, out from0);
                next1 = Best(closed0 + head1, 0, cost1, 1, closed2 + head1, 2, out from1);
                next2 = Best(closed0 + head2, 0, closed1 + head2, 1, cost2, 2, out from2);
            }

            cost0 = step0 == Unencodable ? Unencodable : next0 + step0;
            cost1 = step1 == Unencodable ? Unencodable : next1 + step1;
            cost2 = next2 + step2;
            back[i * 3] = from0;
            back[i * 3 + 1] = from1;
            back[i * 3 + 2] = from2;
        }

        int final0 = (cost0 + 5) / 6, final1 = (cost1 + 5) / 6, final2 = (cost2 + 5) / 6;
        var mode = final0 <= final1 && final0 <= final2 ? 0 : final1 <= final2 ? 1 : 2;
        for (var i = content.Length - 1; i >= 0; i--)
        {
            result[i] = (byte)mode;
            mode = back[i * 3 + mode];
        }
    }

    // Lowest of three candidate costs (unencodable ones never win) and the mode it came from.
    private static int Best(int a, byte aMode, int b, byte bMode, int c, byte cMode, out byte from)
    {
        a = Math.Min(a, Unencodable);
        b = Math.Min(b, Unencodable);
        c = Math.Min(c, Unencodable);
        if (a <= b && a <= c)
        {
            from = aMode;
            return a;
        }

        from = b <= c ? bMode : cMode;
        return Math.Min(b, c);
    }

    // Exact bits of the segments (without ECI), or -1 when a segment's count does not fit this range's count field.
    private static int SegmentBits(string content, ReadOnlySpan<byte> charModes, int group)
    {
        var bits = 0;
        for (var start = 0; start < content.Length;)
        {
            var mode = charModes[start];
            var end = start + 1;
            while (end < content.Length && charModes[end] == mode) end++;

            var count = end - start;
            int payload;
            switch (mode)
            {
                case ModeNumeric:
                    payload = count / 3 * 10 + (count % 3 == 0 ? 0 : count % 3 * 3 + 1);
                    break;
                case ModeAlphanumeric:
                    payload = count / 2 * 11 + count % 2 * 6;
                    break;
                default:
                    count = 0;
                    for (var i = start; i < end; i++) count += Utf8Length(content[i]);
                    payload = count * 8;
                    break;
            }

            var countBits = CountBits[mode * 3 + group];
            if (count >= 1 << countBits) return -1;
            bits += 4 + countBits + payload;
            start = end;
        }

        return bits;
    }

    private static void WriteSegment(byte[] data, ref int pos, string content, int start, int length, int mode, int countBits)
    {
        Put(data, ref pos, ModeIndicator[mode], 4);
        switch (mode)
        {
            case ModeNumeric:
                Put(data, ref pos, length, countBits);
                for (var i = 0; i < length; i += 3)
                {
                    var digits = Math.Min(3, length - i);
                    var value = 0;
                    for (var j = 0; j < digits; j++) value = value * 10 + content[start + i + j] - '0';
                    Put(data, ref pos, value, digits * 3 + 1);
                }

                break;
            case ModeAlphanumeric:
                Put(data, ref pos, length, countBits);
                for (var i = 0; i + 1 < length; i += 2)
                {
                    Put(data, ref pos, AlphanumericValue[content[start + i]] * 45 + AlphanumericValue[content[start + i + 1]], 11);
                }

                if (length % 2 == 1) Put(data, ref pos, AlphanumericValue[content[start + length - 1]], 6);
                break;
            default:
                var ascii = true;
                for (var i = start; i < start + length; i++) ascii &= content[i] < 128;
                if (ascii)
                {
                    Put(data, ref pos, length, countBits); // ASCII chars are their own UTF-8 bytes
                    for (var i = start; i < start + length; i++) Put(data, ref pos, content[i], 8);
                }
                else
                {
                    var bytes = StrictUtf8.GetBytes(content.Substring(start, length));
                    Put(data, ref pos, bytes.Length, countBits);
                    foreach (var b in bytes) Put(data, ref pos, b, 8);
                }

                break;
        }
    }

    // UTF-8 bytes per UTF-16 char; each half of a surrogate pair counts 2 (4 for the pair).
    private static int Utf8Length(char c) => c < 0x80 ? 1 : c < 0x800 || char.IsSurrogate(c) ? 2 : 3;

    private InvalidBarcodeException TooLong(int mode, int count, int overheadBits, string unit)
    {
        var available = DataCodewords[_level * Versions + MaxVersion] * 8 - overheadBits;
        var max = mode switch
        {
            ModeNumeric => available / 10 * 3 + (available % 10 >= 7 ? 2 : available % 10 >= 4 ? 1 : 0),
            ModeAlphanumeric => available / 11 * 2 + (available % 11 >= 6 ? 1 : 0),
            _ => available / 8,
        };
        return new InvalidBarcodeException(
            $"QR Code level {(QrErrorCorrectionLevel)_level} holds at most {max} {unit}, got {count}.");
    }

    private static void Put(byte[] buffer, ref int pos, int bits, int count)
    {
        for (var i = count - 1; i >= 0; i--, pos++)
        {
            if ((bits >> i & 1) != 0) buffer[pos >> 3] |= (byte)(0x80 >> (pos & 7));
        }
    }

    // Splits data into blocks (short ones first), appends Reed-Solomon codewords and interleaves column-wise.
    private byte[] Interleave(byte[] data, int version)
    {
        var index = _level * Versions + version;
        int blocks = BlockCount[index], ecc = EccPerBlock[index], total = TotalCodewords[version];
        var shortBlocks = blocks - total % blocks;
        var shortData = total / blocks - ecc;
        var generator = GeneratorLogs[ecc]!;

        var result = new byte[total];
        Span<byte> remainder = stackalloc byte[ecc];
        for (int b = 0, offset = 0; b < blocks; b++)
        {
            var length = b < shortBlocks ? shortData : shortData + 1;
            var block = new ReadOnlySpan<byte>(data, offset, length);
            offset += length;

            for (var i = 0; i < shortData; i++) result[i * blocks + b] = block[i];
            if (b >= shortBlocks) result[shortData * blocks + b - shortBlocks] = block[shortData];

            ReedSolomonRemainder(block, generator, remainder);
            for (var i = 0; i < ecc; i++) result[data.Length + i * blocks + b] = remainder[i];
        }

        return result;
    }

    // Coefficients (as logs, highest degree first, leading 1 omitted) of prod(x - a^i) for i in [0, degree).
    private static byte[] GeneratorPolynomialLogs(int degree)
    {
        var coefficients = new byte[degree];
        coefficients[degree - 1] = 1;
        var rootLog = 0;
        for (var i = 0; i < degree; i++, rootLog++)
        {
            for (var j = 0; j < degree; j++)
            {
                var c = coefficients[j];
                coefficients[j] = c == 0 ? (byte)0 : Exp[Log[c] + rootLog];
                if (j + 1 < degree) coefficients[j] ^= coefficients[j + 1];
            }
        }

        // QR generator coefficients are never zero (ISO/IEC 18004 Annex A), so every one has a log.
        for (var j = 0; j < degree; j++) coefficients[j] = Log[coefficients[j]];
        return coefficients;
    }

    private static void ReedSolomonRemainder(ReadOnlySpan<byte> data, byte[] generatorLogs, Span<byte> result)
    {
        result.Clear();
        var last = result.Length - 1;
        foreach (var d in data)
        {
            // Shift left by one and add factor * generator in the same pass (no separate copy).
            var factor = d ^ result[0];
            if (factor == 0)
            {
                for (var i = 0; i < last; i++) result[i] = result[i + 1];
                result[last] = 0;
                continue;
            }

            var factorLog = Log[factor];
            for (var i = 0; i < last; i++) result[i] = (byte)(result[i + 1] ^ Exp[generatorLogs[i] + factorLog]);
            result[last] = Exp[generatorLogs[last] + factorLog];
        }
    }

    private static void DrawFunctionPatterns(bool[] modules, bool[] function, int size, int version)
    {
        for (var i = 0; i < size; i++)
        {
            SetFunction(modules, function, size, 6, i, i % 2 == 0);
            SetFunction(modules, function, size, i, 6, i % 2 == 0);
        }

        DrawFinder(modules, function, size, 3, 3);
        DrawFinder(modules, function, size, size - 4, 3);
        DrawFinder(modules, function, size, 3, size - 4);

        var positions = AlignmentPositions[version];
        var last = positions.Length - 1;
        for (var i = 0; i <= last; i++)
        {
            for (var j = 0; j <= last; j++)
            {
                if ((i == 0 && j == 0) || (i == 0 && j == last) || (i == last && j == 0)) continue; // finder corners
                for (var dy = -2; dy <= 2; dy++)
                {
                    for (var dx = -2; dx <= 2; dx++)
                    {
                        SetFunction(modules, function, size, positions[i] + dx, positions[j] + dy,
                            Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                    }
                }
            }
        }

        DrawFormat(modules, function, size, 0); // reserves the area; real bits are drawn per mask
        SetFunction(modules, function, size, 8, size - 8, true);

        if (version >= 7)
        {
            var bits = VersionInfo[version];
            for (var i = 0; i < 18; i++)
            {
                var dark = (bits >> i & 1) != 0;
                int a = size - 11 + i % 3, b = i / 3;
                SetFunction(modules, function, size, a, b, dark);
                SetFunction(modules, function, size, b, a, dark);
            }
        }
    }

    // Finder plus its light separator ring, clipped to the symbol.
    private static void DrawFinder(bool[] modules, bool[] function, int size, int cx, int cy)
    {
        for (var dy = -4; dy <= 4; dy++)
        {
            for (var dx = -4; dx <= 4; dx++)
            {
                int x = cx + dx, y = cy + dy;
                if ((uint)x >= (uint)size || (uint)y >= (uint)size) continue;
                var distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
                SetFunction(modules, function, size, x, y, distance != 2 && distance != 4);
            }
        }
    }

    private static void DrawFormat(bool[] modules, bool[]? function, int size, int bits)
    {
        for (var i = 0; i <= 5; i++) Set(8, i, i);
        Set(8, 7, 6);
        Set(8, 8, 7);
        Set(7, 8, 8);
        for (var i = 9; i < 15; i++) Set(14 - i, 8, i);
        for (var i = 0; i < 8; i++) Set(size - 1 - i, 8, i);
        for (var i = 8; i < 15; i++) Set(8, size - 15 + i, i);

        void Set(int x, int y, int bit)
        {
            var index = y * size + x;
            modules[index] = (bits >> bit & 1) != 0;
            if (function is not null) function[index] = true;
        }
    }

    private static void SetFunction(bool[] modules, bool[] function, int size, int x, int y, bool dark)
    {
        var index = y * size + x;
        modules[index] = dark;
        function[index] = true;
    }

    // Two-column zigzag from the bottom-right, skipping the vertical timing column; remainder bits stay light.
    private static void PlaceCodewords(bool[] modules, bool[] function, int size, byte[] codewords)
    {
        var bitCount = codewords.Length * 8;
        var bit = 0;
        for (var right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            var upward = ((right + 1) & 2) == 0;
            for (var vertical = 0; vertical < size; vertical++)
            {
                var y = upward ? size - 1 - vertical : vertical;
                for (var j = 0; j < 2; j++)
                {
                    var index = y * size + right - j;
                    if (function[index] || bit >= bitCount) continue;
                    modules[index] = (codewords[bit >> 3] >> (7 - (bit & 7)) & 1) != 0;
                    bit++;
                }
            }
        }
    }

    private static void ApplyMask(bool[] source, bool[] target, bool[] function, int size, int mask)
    {
        var tile = MaskTiles;
        for (var y = 0; y < size; y++)
        {
            var tileRow = (mask * Tile + y % Tile) * Tile;
            for (int x = 0, index = y * size, tx = 0; x < size; x++, index++)
            {
                target[index] = source[index] ^ (tile[tileRow + tx] & !function[index]);
                if (++tx == Tile) tx = 0;
            }
        }
    }

    // Scores the 8 masks on bit-packed rows and columns (64 modules per operation) and returns the lowest penalty.
    // Same rules and tie-breaking as scoring module by module, so the chosen mask (and the symbol) does not change.
    private int ChooseMask(bool[] modules, bool[] function, int size)
    {
        var words = (size + 63) >> 6;
        var n = size * words;
        var buffer = ArrayPool<ulong>.Shared.Rent(n * 6 + 24 * words);
        try
        {
            var all = buffer.AsSpan(0, n * 6 + 24 * words);
            all.Clear();
            var dataRows = all.Slice(0, n);
            var functionRows = all.Slice(n, n);
            var dataColumns = all.Slice(2 * n, n);
            var functionColumns = all.Slice(3 * n, n);
            var rows = all.Slice(4 * n, n);
            var columns = all.Slice(5 * n, n);
            var maskRows = all.Slice(6 * n, 12 * words);
            var maskColumns = all.Slice(6 * n + 12 * words, 12 * words);

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var index = y * size + x;
                    if (modules[index])
                    {
                        dataRows[y * words + (x >> 6)] |= 1UL << x;
                        dataColumns[x * words + (y >> 6)] |= 1UL << y;
                    }

                    if (function[index])
                    {
                        functionRows[y * words + (x >> 6)] |= 1UL << x;
                        functionColumns[x * words + (y >> 6)] |= 1UL << y;
                    }
                }
            }

            int bestMask = 0, bestPenalty = int.MaxValue;
            for (var mask = 0; mask < 8; mask++)
            {
                // The mask tile repeats every 12 modules, so 12 row patterns and 12 column patterns cover the symbol.
                maskRows.Clear();
                maskColumns.Clear();
                for (var r = 0; r < Tile; r++)
                {
                    for (var i = 0; i < size; i++)
                    {
                        if (MaskTiles[(mask * Tile + r) * Tile + i % Tile]) maskRows[r * words + (i >> 6)] |= 1UL << i;
                        if (MaskTiles[(mask * Tile + i % Tile) * Tile + r]) maskColumns[r * words + (i >> 6)] |= 1UL << i;
                    }
                }

                for (var line = 0; line < size; line++)
                {
                    var tile = line % Tile * words;
                    for (var w = 0; w < words; w++)
                    {
                        var at = line * words + w;
                        rows[at] = dataRows[at] ^ (maskRows[tile + w] & ~functionRows[at]);
                        columns[at] = dataColumns[at] ^ (maskColumns[tile + w] & ~functionColumns[at]);
                    }
                }

                SetFormatBits(rows, columns, size, words, FormatInfo[_level * 8 + mask]);
                var penalty = Penalty(rows, columns, size, words);
                if (penalty < bestPenalty)
                {
                    bestPenalty = penalty;
                    bestMask = mask;
                }
            }

            return bestMask;
        }
        finally
        {
            ArrayPool<ulong>.Shared.Return(buffer);
        }
    }

    // Same positions as DrawFormat, written into the packed rows and columns.
    private static void SetFormatBits(Span<ulong> rows, Span<ulong> columns, int size, int words, int bits)
    {
        for (var i = 0; i <= 5; i++) SetBit(rows, columns, words, 8, i, bits >> i & 1);
        SetBit(rows, columns, words, 8, 7, bits >> 6 & 1);
        SetBit(rows, columns, words, 8, 8, bits >> 7 & 1);
        SetBit(rows, columns, words, 7, 8, bits >> 8 & 1);
        for (var i = 9; i < 15; i++) SetBit(rows, columns, words, 14 - i, 8, bits >> i & 1);
        for (var i = 0; i < 8; i++) SetBit(rows, columns, words, size - 1 - i, 8, bits >> i & 1);
        for (var i = 8; i < 15; i++) SetBit(rows, columns, words, 8, size - 15 + i, bits >> i & 1);
    }

    private static void SetBit(Span<ulong> rows, Span<ulong> columns, int words, int x, int y, int value)
    {
        ref var row = ref rows[y * words + (x >> 6)];
        ref var column = ref columns[x * words + (y >> 6)];
        if (value != 0)
        {
            row |= 1UL << x;
            column |= 1UL << y;
        }
        else
        {
            row &= ~(1UL << x);
            column &= ~(1UL << y);
        }
    }

    // ISO/IEC 18004 7.8.3: N1 runs, N2 2x2 blocks, N3 finder-like patterns, N4 dark/light balance.
    private static int Penalty(ReadOnlySpan<ulong> rows, ReadOnlySpan<ulong> columns, int size, int words)
    {
        var penalty = 0;
        for (var i = 0; i < size; i++)
        {
            penalty += LinePenalty(rows.Slice(i * words, words), size);
            penalty += LinePenalty(columns.Slice(i * words, words), size);
        }

        // N2: x where a[x] == a[x+1] == b[x] == b[x+1], for every pair of adjacent rows a, b.
        var blocks = 0;
        for (var y = 0; y + 1 < size; y++)
        {
            var a = rows.Slice(y * words, words);
            var b = rows.Slice((y + 1) * words, words);
            for (var w = 0; w < words; w++)
            {
                ulong aNext = w + 1 < words ? a[w + 1] : 0, bNext = w + 1 < words ? b[w + 1] : 0;
                var vertical = ~(a[w] ^ b[w]);
                var verticalNext = (vertical >> 1) | (~(aNext ^ bNext) << 63);
                var horizontal = ~(a[w] ^ ((a[w] >> 1) | (aNext << 63)));
                blocks += PopCount(vertical & verticalNext & horizontal & ValidBits(w, size - 1));
            }
        }

        var dark = 0;
        foreach (var word in rows) dark += PopCount(word);

        var total = size * size;
        return penalty + blocks * 3 + ((Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1) * 10;
    }

    // Walks a line run by run (from one colour change to the next) instead of module by module.
    private static int LinePenalty(ReadOnlySpan<ulong> line, int size)
    {
        var history = default(RunHistory);
        var penalty = 0;
        var dark = false;
        if ((line[0] & 1) != 0)
        {
            history.Add(0, size); // the line starts dark: an empty light run (the quiet zone) comes first
            penalty += history.FinderLikeCount() * 40;
            dark = true;
        }

        var start = 0;
        for (var w = 0; w < line.Length; w++)
        {
            var next = w + 1 < line.Length ? line[w + 1] : 0;
            var changes = (line[w] ^ ((line[w] >> 1) | (next << 63))) & ValidBits(w, size - 1);
            while (changes != 0)
            {
                var end = (w << 6) + TrailingZeroCount(changes) + 1;
                changes &= changes - 1;
                var run = end - start;
                start = end;
                if (run >= 5) penalty += run - 2; // N1: 3 for five in a row, +1 for each one after
                history.Add(run, size);
                if (!dark) penalty += history.FinderLikeCount() * 40;
                dark = !dark;
            }
        }

        var last = size - start;
        if (last >= 5) penalty += last - 2;

        // The quiet zone counts as a light run after the last module.
        if (dark)
        {
            history.Add(last, size);
            last = 0;
        }

        history.Add(last + size, size);
        return penalty + history.FinderLikeCount() * 40;
    }

    // Bits [0, count) of word w set; count is in modules across the whole line.
    private static ulong ValidBits(int w, int count)
    {
        var bits = count - (w << 6);
        return bits >= 64 ? ulong.MaxValue : bits <= 0 ? 0 : (1UL << bits) - 1;
    }

#if NETCOREAPP3_0_OR_GREATER
    private static int PopCount(ulong value) => System.Numerics.BitOperations.PopCount(value);

    private static int TrailingZeroCount(ulong value) => System.Numerics.BitOperations.TrailingZeroCount(value);
#else
    private static int PopCount(ulong value)
    {
        value -= (value >> 1) & 0x5555555555555555UL;
        value = (value & 0x3333333333333333UL) + ((value >> 2) & 0x3333333333333333UL);
        value = (value + (value >> 4)) & 0x0F0F0F0F0F0F0F0FUL;
        return (int)((value * 0x0101010101010101UL) >> 56);
    }

    private static int TrailingZeroCount(ulong value)
    {
        var count = 0;
        while ((value & 1) == 0)
        {
            value >>= 1;
            count++;
        }

        return count;
    }
#endif

    // Last seven run lengths, newest in R0. Plain fields so the shift stays in registers (a span shift was a memmove
    // per run and a third of the encoder's time).
    private struct RunHistory
    {
        private int _r0, _r1, _r2, _r3, _r4, _r5, _r6;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Add(int run, int size)
        {
            if (_r0 == 0) run += size; // the quiet zone counts as light before the first module
            _r6 = _r5;
            _r5 = _r4;
            _r4 = _r3;
            _r3 = _r2;
            _r2 = _r1;
            _r1 = _r0;
            _r0 = run;
        }

        // Dark-light-dark(3)-light-dark at 1:1:3:1:1 with 4 light modules on either side.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly int FinderLikeCount()
        {
            var n = _r1;
            var core = n > 0 && _r2 == n && _r3 == n * 3 && _r4 == n && _r5 == n;
            return (core && _r0 >= n * 4 && _r6 >= n ? 1 : 0) + (core && _r6 >= n * 4 && _r0 >= n ? 1 : 0);
        }
    }
}
