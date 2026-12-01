using System.Buffers;
using System.Text;
using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Encoders.TwoDimensional;

/// <summary>
/// Data Matrix ECC 200 (ISO/IEC 16022), always the smallest symbol of the configured <see cref="DataMatrixShape"/>.
/// Characters up to U+00FF are encoded as ISO-8859-1 bytes, the default Data Matrix character set, so binary data
/// can be passed as a Latin-1 string (or as bytes through <see cref="Encode(ReadOnlySpan{byte})"/>). Content with any
/// other character is encoded as UTF-8 behind ECI 000026.
/// </summary>
/// <remarks>
/// shortcut: only ASCII (digit pairs, Upper Shift) and Base256 encodation; C40/Text/X12/EDIFACT would shrink long
/// upper-case or alphanumeric content by up to a third, upgrade when symbol size matters for such data.
/// </remarks>
public sealed class DataMatrixEncoder : IBinaryBarcodeEncoder
{
    /// <summary>ISO/IEC 16022 minimum quiet zone on every side.</summary>
    public const int QuietZone = 1;

    private const int MaxDataCodewords = 1558;
    private const int MaxTotalCodewords = 1558 + 620;
    private const int MaxBlockErrorCodewords = 68;

    private const byte Pad = 129;
    private const byte Base256Latch = 231;
    private const byte Fnc1 = 232;
    private const byte UpperShift = 235;
    private const byte EciLatch = 241;
    private const byte Utf8Eci = 26 + 1;
    private const byte GroupSeparator = 0x1D;

    // Placement map values that are not a codeword bit.
    private const short Light = -1;
    private const short Dark = -2;
    private const short Unset = short.MinValue;

    // Ordered by data capacity, square first on a tie, so the first fit is the smallest symbol.
    private static readonly SymbolSize[] Sizes =
    [
        new(10, 10, 8, 8, 3, 5, 1),
        new(12, 12, 10, 10, 5, 7, 1),
        new(18, 8, 16, 6, 5, 7, 1),
        new(14, 14, 12, 12, 8, 10, 1),
        new(32, 8, 14, 6, 10, 11, 1),
        new(16, 16, 14, 14, 12, 12, 1),
        new(26, 12, 24, 10, 16, 14, 1),
        new(18, 18, 16, 16, 18, 14, 1),
        new(20, 20, 18, 18, 22, 18, 1),
        new(36, 12, 16, 10, 22, 18, 1),
        new(22, 22, 20, 20, 30, 20, 1),
        new(36, 16, 16, 14, 32, 24, 1),
        new(24, 24, 22, 22, 36, 24, 1),
        new(26, 26, 24, 24, 44, 28, 1),
        new(48, 16, 22, 14, 49, 28, 1),
        new(32, 32, 14, 14, 62, 36, 1),
        new(36, 36, 16, 16, 86, 42, 1),
        new(40, 40, 18, 18, 114, 48, 1),
        new(44, 44, 20, 20, 144, 56, 1),
        new(48, 48, 22, 22, 174, 68, 1),
        new(52, 52, 24, 24, 204, 84, 2),
        new(64, 64, 14, 14, 280, 112, 2),
        new(72, 72, 16, 16, 368, 144, 4),
        new(80, 80, 18, 18, 456, 192, 4),
        new(88, 88, 20, 20, 576, 224, 4),
        new(96, 96, 22, 22, 696, 272, 4),
        new(104, 104, 24, 24, 816, 336, 6),
        new(120, 120, 18, 18, 1050, 408, 6),
        new(132, 132, 20, 20, 1304, 496, 8),
        // 1558 = 8 blocks of 156 + 2 of 155; see WriteErrorCorrection.
        new(144, 144, 22, 22, 1558, 620, 10),
    ];

    private static readonly byte[] Exp = BuildExp();
    private static readonly byte[] Log = BuildLog();
    private static readonly byte[]?[] GeneratorLogs = BuildGenerators();

    // Module -> source map per size, built on first use; a racing build only wastes work.
    private static readonly short[]?[] Maps = new short[]?[Sizes.Length];

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly DataMatrixShape _shape;
    private readonly bool _gs1;

    /// <summary>Creates a Data Matrix ECC 200 encoder for the given symbol shape.</summary>
    /// <param name="shape">Symbol sizes to choose from.</param>
    /// <param name="gs1">
    /// GS1 Data Matrix: starts with FNC1 and encodes every ASCII GS (U+001D) in the content as the FNC1 separator
    /// between element strings. Content is then limited to ASCII.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="shape"/> is not a defined <see cref="DataMatrixShape"/>.</exception>
    public DataMatrixEncoder(DataMatrixShape shape = DataMatrixShape.Square, bool gs1 = false)
    {
        if (shape is < DataMatrixShape.Square or > DataMatrixShape.Auto)
            throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unknown Data Matrix shape.");
        _shape = shape;
        _gs1 = gs1;
    }

    /// <summary>Encodes text as a Data Matrix symbol.</summary>
    /// <param name="content">The text to encode.</param>
    /// <returns>The encoded symbol.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is empty, contains an unpaired UTF-16 surrogate, contains a non-ASCII character in GS1 mode, or does not fit the largest allowed symbol.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length == 0) throw new InvalidBarcodeException("Data Matrix content cannot be empty.");

        var capacity = Capacity;
        // Two digits per codeword is the best case, so longer content can never fit.
        if (content.Length > 2 * capacity) throw TooLong((content.Length + 1) / 2, capacity);

        var latin1 = true;
        for (var i = 0; i < content.Length; i++)
        {
            var c = content[i];
            if (c <= 0x7F) continue;
            if (_gs1) throw new InvalidBarcodeException($"GS1 Data Matrix accepts ASCII only; found U+{(int)c:X4} at position {i}.");
            if (c > 0xFF)
            {
                latin1 = false;
                break;
            }
        }

        int length;
        if (latin1) length = content.Length;
        else
        {
            try
            {
                length = StrictUtf8.GetByteCount(content);
            }
            catch (EncoderFallbackException)
            {
                throw new InvalidBarcodeException("Data Matrix content contains an unpaired UTF-16 surrogate.");
            }

            if (length > 2 * capacity) throw TooLong((length + 1) / 2, capacity);
        }

        var rented = ArrayPool<byte>.Shared.Rent(3 * length + 1);
        try
        {
            var data = rented.AsSpan(0, length);
            var high = false;
            if (latin1)
            {
                for (var i = 0; i < length; i++)
                {
                    var c = content[i];
                    data[i] = (byte)c;
                    high |= c > 0x7F;
                }
            }
            else
            {
                StrictUtf8.GetBytes(content, 0, content.Length, rented, 0);
                high = true;
            }

            return Build(data, high, eci: !latin1, rented.AsSpan(length, 2 * length + 1));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Encodes raw bytes as-is as a Data Matrix symbol, with no character set conversion and no ECI.</summary>
    /// <param name="data">The bytes to encode.</param>
    /// <returns>The encoded symbol.</returns>
    /// <exception cref="InvalidBarcodeException"><paramref name="data"/> is empty, the encoder is in GS1 mode (which takes text only), or <paramref name="data"/> does not fit the largest allowed symbol.</exception>
    public BarcodeSymbol Encode(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) throw new InvalidBarcodeException("Data Matrix data cannot be empty.");
        if (_gs1) throw new InvalidBarcodeException("GS1 Data Matrix encodes text element strings; it does not take binary data.");
        if (data.Length > 2 * Capacity) throw TooLong((data.Length + 1) / 2, Capacity);

        var high = false;
        foreach (var b in data) high |= b > 0x7F;
        if (!high) return Build(data, high: false, eci: false, Span<byte>.Empty);

        var scratch = ArrayPool<byte>.Shared.Rent(2 * data.Length + 1);
        try
        {
            return Build(data, high: true, eci: false, scratch.AsSpan(0, 2 * data.Length + 1));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    private int Capacity => _shape == DataMatrixShape.Rectangle ? 49 : MaxDataCodewords;

    // Shared by both entry points. `high`: data has bytes above 127; `scratch` holds 2 * data.Length + 1 bytes when it does.
    private BarcodeSymbol Build(ReadOnlySpan<byte> data, bool high, bool eci, Span<byte> scratch)
    {
        var capacity = Capacity;
        var length = data.Length;

        // Base256 only pays off for bytes above 127; without them greedy ASCII is optimal.
        var base256 = high ? scratch.Slice(0, length) : Span<byte>.Empty;
        var needed = (_gs1 ? 1 : 0) + (eci ? 2 : 0)
                     + (high ? PlanBase256(data, base256, scratch.Slice(length, length + 1)) : AsciiCost(data));
        if (needed > capacity) throw TooLong(needed, capacity);

        var index = 0;
        while (!Fits(Sizes[index], needed)) index++;
        var size = Sizes[index];

        Span<byte> codewords = stackalloc byte[MaxTotalCodewords];
        codewords = codewords.Slice(0, size.DataCodewords + size.ErrorCodewords);
        var count = 0;
        if (_gs1) codewords[count++] = Fnc1;
        if (eci)
        {
            codewords[count++] = EciLatch;
            codewords[count++] = Utf8Eci;
        }

        count = WriteData(data, base256, codewords, count);
        WritePadding(codewords, count, size.DataCodewords);
        WriteErrorCorrection(codewords, size);

        var map = Maps[index] ??= BuildMap(size);
        var modules = new bool[map.Length];
        for (var i = 0; i < modules.Length; i++)
        {
            var m = map[i];
            modules[i] = m >= 0 ? (codewords[m >> 3] & 0x80 >> (m & 7)) != 0 : m == Dark;
        }

        return new BarcodeSymbol(BarcodeMatrix.Wrap(size.Width, size.Height, modules), text: null, QuietZone);
    }

    private bool Fits(in SymbolSize size, int needed) =>
        size.DataCodewords >= needed && _shape switch
        {
            DataMatrixShape.Square => size.Width == size.Height,
            DataMatrixShape.Rectangle => size.Width != size.Height,
            _ => true,
        };

    private InvalidBarcodeException TooLong(int needed, int capacity) =>
        new($"Data Matrix content needs {needed} data codewords; the largest {_shape.ToString().ToLowerInvariant()} symbol holds {capacity}.");

    private static bool IsDigit(byte b) => (uint)(b - '0') <= 9;

    private static int AsciiCost(ReadOnlySpan<byte> data)
    {
        var cost = 0;
        for (var i = 0; i < data.Length; i++, cost++)
        {
            if (IsDigit(data[i]) && i + 1 < data.Length && IsDigit(data[i + 1])) i++;
        }

        return cost;
    }

    /// <summary>
    /// Shortest ASCII/Base256 split: marks the bytes to put in Base256 runs and returns the codeword count.
    /// shortcut: each position keeps only its cheapest run start, so a run crossing 250 bytes (2-byte length)
    /// can cost one codeword more than optimal; upgrade by tracking both header sizes if that ever matters.
    /// </summary>
    private static int PlanBase256(ReadOnlySpan<byte> data, Span<byte> base256, Span<byte> fromAscii)
    {
        const int Infinity = int.MaxValue / 2;
        var n = data.Length;
        var ints = ArrayPool<int>.Shared.Rent(3 * (n + 1));
        try
        {
            // ascii[i]/run[i]: cheapest encoding of data[..i] ending in ASCII / inside a Base256 run starting at runStart[i].
            var ascii = ints.AsSpan(0, n + 1);
            var run = ints.AsSpan(n + 1, n + 1);
            var runStart = ints.AsSpan(2 * (n + 1), n + 1);
            ascii.Fill(Infinity);
            run.Fill(Infinity);
            ascii[0] = 0;

            for (var i = 0; i <= n; i++)
            {
                // fromAscii: 1 = single byte, 2 = digit pair, 0 = a Base256 run ends here.
                if (run[i] < ascii[i])
                {
                    ascii[i] = run[i];
                    fromAscii[i] = 0;
                }

                if (i == n) break;

                var a = ascii[i];
                var single = a + (data[i] > 0x7F ? 2 : 1);
                if (single < ascii[i + 1])
                {
                    ascii[i + 1] = single;
                    fromAscii[i + 1] = 1;
                }

                if (i + 1 < n && IsDigit(data[i]) && IsDigit(data[i + 1]) && a + 1 < ascii[i + 2])
                {
                    ascii[i + 2] = a + 1;
                    fromAscii[i + 2] = 2;
                }

                // Latch + 1-byte length + the byte; a run reaching 250 bytes needs a second length byte.
                var start = i;
                var cost = a + 3;
                if (run[i] < Infinity)
                {
                    var extended = run[i] + (i + 1 - runStart[i] == 250 ? 2 : 1);
                    if (extended <= cost)
                    {
                        cost = extended;
                        start = runStart[i];
                    }
                }

                run[i + 1] = cost;
                runStart[i + 1] = start;
            }

            base256.Clear();
            for (var i = n; i > 0;)
            {
                if (fromAscii[i] != 0) i -= fromAscii[i];
                else
                {
                    var start = runStart[i];
                    base256.Slice(start, i - start).Fill(1);
                    i = start;
                }
            }

            return ascii[n];
        }
        finally
        {
            ArrayPool<int>.Shared.Return(ints);
        }
    }

    private int WriteData(ReadOnlySpan<byte> data, ReadOnlySpan<byte> base256, Span<byte> codewords, int count)
    {
        var i = 0;
        while (i < data.Length)
        {
            if (base256.Length != 0 && base256[i] != 0)
            {
                var end = i + 1;
                while (end < data.Length && base256[end] != 0) end++;
                var length = end - i;
                codewords[count++] = Base256Latch;
                if (length > 249) count = Put255(codewords, count, length / 250 + 249);
                count = Put255(codewords, count, length % 250);
                for (; i < end; i++) count = Put255(codewords, count, data[i]);
                continue;
            }

            var c = data[i++];
            if (IsDigit(c) && i < data.Length && IsDigit(data[i]) && (base256.Length == 0 || base256[i] == 0))
                codewords[count++] = (byte)(130 + (c - '0') * 10 + (data[i++] - '0'));
            else if (c == GroupSeparator && _gs1) codewords[count++] = Fnc1;
            else if (c > 0x7F)
            {
                codewords[count++] = UpperShift;
                codewords[count++] = (byte)(c - 127);
            }
            else codewords[count++] = (byte)(c + 1);
        }

        return count;
    }

    // 255-state randomization of Base256 codewords; the position is 1-based in the codeword stream.
    private static int Put255(Span<byte> codewords, int count, int value)
    {
        var randomized = value + 149 * (count + 1) % 255 + 1;
        codewords[count] = (byte)(randomized <= 255 ? randomized : randomized - 256);
        return count + 1;
    }

    // First pad is 129, the rest are 253-state randomized so pads never form a regular pattern.
    private static void WritePadding(Span<byte> codewords, int count, int dataCodewords)
    {
        if (count == dataCodewords) return;
        codewords[count++] = Pad;
        for (; count < dataCodewords; count++)
        {
            var pad = Pad + 149 * (count + 1) % 253 + 1;
            codewords[count] = (byte)(pad <= 254 ? pad : pad - 254);
        }
    }

    // Data codeword i belongs to block i % blocks. Error codewords continue the same round-robin over whole blocks,
    // so when blocks differ in length (only 144x144: 8 x 156 + 2 x 155) the short blocks' error codewords come first.
    private static void WriteErrorCorrection(Span<byte> codewords, in SymbolSize size)
    {
        var blocks = size.Blocks;
        var shortBlocks = (blocks - size.DataCodewords % blocks) % blocks;
        var eccLength = size.ErrorCodewords / blocks;
        var generator = GeneratorLogs[eccLength]!;
        Span<byte> ecc = stackalloc byte[MaxBlockErrorCodewords];
        ecc = ecc.Slice(0, eccLength);
        var last = eccLength - 1;

        for (var b = 0; b < blocks; b++)
        {
            ecc.Clear();
            for (var d = b; d < size.DataCodewords; d += blocks)
            {
                var feedback = codewords[d] ^ ecc[0];
                if (feedback == 0)
                {
                    ecc.Slice(1).CopyTo(ecc);
                    ecc[last] = 0;
                    continue;
                }

                var logFeedback = Log[feedback];
                for (var k = 0; k < last; k++) ecc[k] = (byte)(ecc[k + 1] ^ Exp[logFeedback + generator[k]]);
                ecc[last] = Exp[logFeedback + generator[last]];
            }

            var slot = size.DataCodewords + (b + shortBlocks) % blocks;
            for (var k = 0; k < eccLength; k++) codewords[slot + k * blocks] = ecc[k];
        }
    }

    // GF(256) with the Data Matrix polynomial x^8 + x^5 + x^3 + x^2 + 1; doubled so Exp[log a + log b] needs no mod.
    private static byte[] BuildExp()
    {
        var exp = new byte[512];
        var x = 1;
        for (var i = 0; i < 255; i++)
        {
            exp[i] = (byte)x;
            exp[i + 255] = (byte)x;
            x <<= 1;
            if (x > 0xFF) x ^= 0x12D;
        }

        return exp;
    }

    private static byte[] BuildLog()
    {
        var log = new byte[256];
        for (var i = 0; i < 255; i++) log[Exp[i]] = (byte)i;
        return log;
    }

    // Logs of the coefficients (x^n term dropped) of (x - 2)(x - 2^2)...(x - 2^n), per block error length n.
    private static byte[]?[] BuildGenerators()
    {
        var generators = new byte[]?[MaxBlockErrorCodewords + 1];
        foreach (var size in Sizes)
        {
            var n = size.ErrorCodewords / size.Blocks;
            if (generators[n] is not null) continue;

            var poly = new byte[n + 1];
            poly[0] = 1;
            for (var degree = 0; degree < n; degree++)
            {
                int root = Exp[degree + 1];
                poly[degree + 1] = Multiply(poly[degree], root);
                for (var k = degree; k > 0; k--) poly[k] ^= Multiply(poly[k - 1], root);
            }

            // Every coefficient is non-zero for these generators, so the log form loses nothing.
            var logs = new byte[n];
            for (var k = 0; k < n; k++) logs[k] = Log[poly[k + 1]];
            generators[n] = logs;
        }

        return generators;
    }

    private static byte Multiply(int a, int b) => a == 0 || b == 0 ? (byte)0 : Exp[Log[a] + Log[b]];

    /// <summary>
    /// For every module of the symbol: the codeword bit it shows (codeword * 8 + bit, MSB first),
    /// or <see cref="Dark"/>/<see cref="Light"/> for finder, clock track and fixed corner modules.
    /// </summary>
    private static short[] BuildMap(in SymbolSize size)
    {
        var regionWidth = size.RegionWidth + 2;
        var regionHeight = size.RegionHeight + 2;
        var rows = size.Height / regionHeight * size.RegionHeight;
        var cols = size.Width / regionWidth * size.RegionWidth;

        var grid = new short[rows * cols];
        grid.AsSpan().Fill(Unset);
        new Placement(grid, rows, cols).Run();

        var map = new short[size.Width * size.Height];
        for (var y = 0; y < size.Height; y++)
        {
            var ry = y % regionHeight;
            var dataRow = y / regionHeight * size.RegionHeight + ry - 1;
            for (var x = 0; x < size.Width; x++)
            {
                var rx = x % regionWidth;
                short value;
                if (ry == regionHeight - 1 || rx == 0) value = Dark; // L-shaped finder: left column and bottom row
                else if (ry == 0) value = (x & 1) == 0 ? Dark : Light; // clock track along the top
                else if (rx == regionWidth - 1) value = (ry & 1) == 1 ? Dark : Light; // clock track along the right
                else value = grid[dataRow * cols + x / regionWidth * size.RegionWidth + rx - 1];
                map[y * size.Width + x] = value;
            }
        }

        return map;
    }

    /// <summary>ISO/IEC 16022 Annex F: codewords as 8-module "utah" shapes along diagonals, plus 4 corner shapes.</summary>
    private readonly struct Placement
    {
        private readonly short[] _grid;
        private readonly int _rows;
        private readonly int _cols;

        public Placement(short[] grid, int rows, int cols)
        {
            _grid = grid;
            _rows = rows;
            _cols = cols;
        }

        public void Run()
        {
            int pos = 0, row = 4, col = 0;
            do
            {
                if (row == _rows && col == 0) Corner1(pos++);
                if (row == _rows - 2 && col == 0 && _cols % 4 != 0) Corner2(pos++);
                if (row == _rows - 2 && col == 0 && _cols % 8 == 4) Corner3(pos++);
                if (row == _rows + 4 && col == 2 && _cols % 8 == 0) Corner4(pos++);

                do
                {
                    if (row < _rows && col >= 0 && IsUnset(row, col)) Utah(row, col, pos++);
                    row -= 2;
                    col += 2;
                } while (row >= 0 && col < _cols);

                row++;
                col += 3;

                do
                {
                    if (row >= 0 && col < _cols && IsUnset(row, col)) Utah(row, col, pos++);
                    row += 2;
                    col -= 2;
                } while (row < _rows && col >= 0);

                row += 3;
                col++;
            } while (row < _rows || col < _cols);

            // Sizes whose area is not a multiple of 8 leave the bottom-right 2x2 empty; it gets a fixed checker.
            if (IsUnset(_rows - 1, _cols - 1))
            {
                _grid[(_rows - 1) * _cols + _cols - 1] = Dark;
                _grid[(_rows - 2) * _cols + _cols - 2] = Dark;
                _grid[(_rows - 1) * _cols + _cols - 2] = Light;
                _grid[(_rows - 2) * _cols + _cols - 1] = Light;
            }
        }

        private bool IsUnset(int row, int col) => _grid[row * _cols + col] == Unset;

        // bit 1 is the codeword's MSB.
        private void Module(int row, int col, int pos, int bit)
        {
            if (row < 0)
            {
                row += _rows;
                col += 4 - (_rows + 4) % 8;
            }

            if (col < 0)
            {
                col += _cols;
                row += 4 - (_cols + 4) % 8;
            }

            _grid[row * _cols + col] = (short)(pos * 8 + bit - 1);
        }

        private void Utah(int row, int col, int pos)
        {
            Module(row - 2, col - 2, pos, 1);
            Module(row - 2, col - 1, pos, 2);
            Module(row - 1, col - 2, pos, 3);
            Module(row - 1, col - 1, pos, 4);
            Module(row - 1, col, pos, 5);
            Module(row, col - 2, pos, 6);
            Module(row, col - 1, pos, 7);
            Module(row, col, pos, 8);
        }

        private void Corner1(int pos)
        {
            Module(_rows - 1, 0, pos, 1);
            Module(_rows - 1, 1, pos, 2);
            Module(_rows - 1, 2, pos, 3);
            Module(0, _cols - 2, pos, 4);
            Module(0, _cols - 1, pos, 5);
            Module(1, _cols - 1, pos, 6);
            Module(2, _cols - 1, pos, 7);
            Module(3, _cols - 1, pos, 8);
        }

        private void Corner2(int pos)
        {
            Module(_rows - 3, 0, pos, 1);
            Module(_rows - 2, 0, pos, 2);
            Module(_rows - 1, 0, pos, 3);
            Module(0, _cols - 4, pos, 4);
            Module(0, _cols - 3, pos, 5);
            Module(0, _cols - 2, pos, 6);
            Module(0, _cols - 1, pos, 7);
            Module(1, _cols - 1, pos, 8);
        }

        private void Corner3(int pos)
        {
            Module(_rows - 3, 0, pos, 1);
            Module(_rows - 2, 0, pos, 2);
            Module(_rows - 1, 0, pos, 3);
            Module(0, _cols - 2, pos, 4);
            Module(0, _cols - 1, pos, 5);
            Module(1, _cols - 1, pos, 6);
            Module(2, _cols - 1, pos, 7);
            Module(3, _cols - 1, pos, 8);
        }

        private void Corner4(int pos)
        {
            Module(_rows - 1, 0, pos, 1);
            Module(_rows - 1, _cols - 1, pos, 2);
            Module(0, _cols - 3, pos, 3);
            Module(0, _cols - 2, pos, 4);
            Module(0, _cols - 1, pos, 5);
            Module(1, _cols - 3, pos, 6);
            Module(1, _cols - 2, pos, 7);
            Module(1, _cols - 1, pos, 8);
        }
    }

    private readonly struct SymbolSize
    {
        public SymbolSize(int width, int height, int regionWidth, int regionHeight, int dataCodewords, int errorCodewords, int blocks)
        {
            Width = width;
            Height = height;
            RegionWidth = regionWidth;
            RegionHeight = regionHeight;
            DataCodewords = dataCodewords;
            ErrorCodewords = errorCodewords;
            Blocks = blocks;
        }

        public int Width { get; }

        public int Height { get; }

        /// <summary>Data modules per region, without the finder and clock track.</summary>
        public int RegionWidth { get; }

        public int RegionHeight { get; }

        public int DataCodewords { get; }

        public int ErrorCodewords { get; }

        /// <summary>Interleaved Reed-Solomon blocks.</summary>
        public int Blocks { get; }
    }
}
