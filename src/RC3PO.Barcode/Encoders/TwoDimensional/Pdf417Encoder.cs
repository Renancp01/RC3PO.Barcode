using System.Buffers;
using System.Text;
using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Encoders.TwoDimensional;

/// <summary>
/// PDF417 (ISO/IEC 15438), optionally compact (truncated). Content is split greedily into text, numeric and byte
/// compaction (ISO/IEC 15438 Annex P). Characters up to U+00FF are encoded as ISO-8859-1 bytes, so binary data can
/// be passed as a Latin-1 string; content with any other character is encoded as UTF-8 behind ECI 000026.
/// </summary>
/// <remarks>
/// shortcut: a single non-text byte inside text uses a byte compaction latch instead of the cheaper Byte Shift
/// (913), and Macro PDF417 is not supported; upgrade when symbol size or multi-symbol structures matter.
/// </remarks>
public sealed partial class Pdf417Encoder : IBinaryBarcodeEncoder
{
    /// <summary>ISO/IEC 15438 minimum quiet zone on every side.</summary>
    public const int QuietZone = 2;

    /// <summary>Default row height in modules: the usual Y/X ratio of 3.</summary>
    public const int DefaultRowHeight = 3;

    /// <summary>Highest error correction level, 8 (512 error correction codewords).</summary>
    public const int MaxErrorCorrectionLevel = 8;

    /// <summary>Maximum number of data columns.</summary>
    public const int MaxColumns = 30;

    /// <summary>Maximum row height in modules.</summary>
    public const int MaxRowHeight = 10;

    private const int MinRows = 3;
    private const int MaxRows = 90;

    // Reed-Solomon over GF(929) limits a symbol to 928 codewords.
    private const int MaxCodewords = 928;
    private const int Modulus = 929;

    private const int TextLatch = 900;
    private const int Pad = 900;
    private const int ByteLatch = 901;
    private const int NumericLatch = 902;
    private const int ByteLatchMultipleOf6 = 924;
    private const int EciLatch = 927;
    private const int Utf8Eci = 26;

    // Annex P thresholds: shorter runs cost more in latches than the denser mode saves.
    private const int MinNumericRun = 13;
    private const int MinTextRun = 5;

    // 44 digits plus a leading 1 fit in 15 base-900 codewords.
    private const int NumericGroup = 44;

    private const int Alpha = 0;
    private const int Lower = 1;
    private const int Mixed = 2;
    private const int Punctuation = 3;

    private const int AlphaShiftOrLowerLatch = 27; // AS in Lower, LL in Alpha and Mixed
    private const int MixedLatchOrAlphaLatch = 28; // ML in Alpha and Lower, AL in Mixed
    private const int PunctuationShift = 29; // PS in Alpha, Lower, Mixed; AL in Punctuation
    private const int PunctuationLatch = 25; // PL in Mixed
    private const int Space = 26;

    // Start 81111113 and stop 711311121 (bar, space, ...), as module bits MSB first.
    private const int StartPattern = 0x1FEA8;
    private const int StopPattern = 0x3FA29;

    private static readonly sbyte[] MixedValue = BuildValues("0123456789&\r\t,:#-.$/+%*=^", withSpace: true);
    private static readonly sbyte[] PunctuationValue = BuildValues(";<>@[\\]_`~!\r\t,:\n-.$/\"|*()?{}'", withSpace: false);

    // Negated generator coefficients per level, highest degree first, built on first use; a racing build only wastes work.
    private static readonly int[]?[] Generators = new int[]?[MaxErrorCorrectionLevel + 1];

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly int? _level;
    private readonly int? _columns;
    private readonly int _rowHeight;
    private readonly bool _compact;

    /// <summary>Creates a PDF417 encoder with the given error correction, size and layout options.</summary>
    /// <param name="errorCorrectionLevel">
    /// 0-8 (2^(level+1) error correction codewords), or <c>null</c> for the ISO/IEC 15438 recommended minimum for
    /// the data size, lowered only when needed to fit the largest symbol.
    /// </param>
    /// <param name="columns">Data columns (1-30), or <c>null</c> to aim at a symbol about three times wider than tall.</param>
    /// <param name="rowHeight">Row height in modules (1-10); each row is repeated that many times in the matrix.</param>
    /// <param name="compact">
    /// Compact (truncated) PDF417: no right row indicator, a one-module stop bar. Narrower, but less robust.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="errorCorrectionLevel"/> is outside 0-8, <paramref name="columns"/> is outside 1-30, or
    /// <paramref name="rowHeight"/> is outside 1-10.
    /// </exception>
    public Pdf417Encoder(int? errorCorrectionLevel = null, int? columns = null, int rowHeight = DefaultRowHeight, bool compact = false)
    {
        if (errorCorrectionLevel is < 0 or > MaxErrorCorrectionLevel)
            throw new ArgumentOutOfRangeException(nameof(errorCorrectionLevel), errorCorrectionLevel, "Error correction level must be 0-8.");
        if (columns is < 1 or > MaxColumns)
            throw new ArgumentOutOfRangeException(nameof(columns), columns, "Columns must be 1-30.");
        if (rowHeight is < 1 or > MaxRowHeight)
            throw new ArgumentOutOfRangeException(nameof(rowHeight), rowHeight, "Row height must be 1-10 modules.");
        _level = errorCorrectionLevel;
        _columns = columns;
        _rowHeight = rowHeight;
        _compact = compact;
    }

    /// <summary>Encodes text as a PDF417 symbol.</summary>
    /// <param name="content">The text to encode.</param>
    /// <returns>The encoded symbol.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is empty, contains an unpaired UTF-16 surrogate, or does not fit the largest symbol for the configured columns and error correction level.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length == 0) throw new InvalidBarcodeException("PDF417 content cannot be empty.");
        CheckLength(content.Length);

        var latin1 = true;
        foreach (var c in content)
        {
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
                throw new InvalidBarcodeException("PDF417 content contains an unpaired UTF-16 surrogate.");
            }

            CheckLength(length);
        }

        var rented = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            if (latin1)
            {
                for (var i = 0; i < length; i++) rented[i] = (byte)content[i];
            }
            else StrictUtf8.GetBytes(content, 0, content.Length, rented, 0);

            return Encode(rented.AsSpan(0, length), binary: false, utf8: !latin1);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Encodes raw bytes as-is as a PDF417 symbol, with no character set conversion and no ECI.</summary>
    /// <param name="data">The bytes to encode.</param>
    /// <returns>The encoded symbol.</returns>
    /// <exception cref="InvalidBarcodeException"><paramref name="data"/> is empty or does not fit the largest symbol for the configured columns and error correction level.</exception>
    public BarcodeSymbol Encode(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) throw new InvalidBarcodeException("PDF417 data cannot be empty.");
        CheckLength(data.Length);
        return Encode(data, binary: true, utf8: false);
    }

    private BarcodeSymbol Encode(ReadOnlySpan<byte> data, bool binary, bool utf8)
    {
        // Text can take 1.5 codewords per character (latch, shift, value) plus one latch per segment.
        var rented = ArrayPool<int>.Shared.Rent(Math.Max(3 * data.Length + 8, MaxCodewords));
        try
        {
            var writer = new CodewordWriter(rented, start: 1); // slot 0: symbol length descriptor
            if (utf8)
            {
                writer.Add(EciLatch);
                writer.Add(Utf8Eci);
            }

            if (binary) WriteBytes(data, ref writer);
            else WriteSegments(data, ref writer);

            var dataCount = writer.Count;
            var maxSlots = MaxSlots(_columns);
            var level = _level ?? RecommendedLevel(dataCount - 1);
            if (_level is null)
            {
                while (level > 0 && dataCount + ErrorCodewords(level) > maxSlots) level--;
            }

            var errorCount = ErrorCodewords(level);
            if (dataCount + errorCount > maxSlots) throw TooLong(dataCount - 1, maxSlots - errorCount - 1, level);

            var total = dataCount + errorCount;
            var columns = _columns ?? BestColumns(total);
            var rows = Math.Max(MinRows, (total + columns - 1) / columns);
            var dataSlots = rows * columns - errorCount;

            var codewords = rented.AsSpan(0, rows * columns);
            codewords[0] = dataSlots;
            codewords.Slice(dataCount, dataSlots - dataCount).Fill(Pad);
            WriteErrorCorrection(codewords, dataSlots, level);

            return new BarcodeSymbol(Draw(codewords, rows, columns, level), text: null, QuietZone);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rented);
        }
    }

    // Numeric compaction is the densest mode (44 digits in 15 codewords), so anything longer can never fit.
    private void CheckLength(int length)
    {
        const int MaxLength = 3 * MaxCodewords;
        if (length > MaxLength)
        {
            var level = _level ?? 0;
            throw TooLong((length * 15 + NumericGroup - 1) / NumericGroup, MaxSlots(_columns) - ErrorCodewords(level) - 1, level);
        }
    }

    private InvalidBarcodeException TooLong(int needed, int capacity, int level) =>
        new($"PDF417 content needs {needed} data codewords; at error correction level {level} "
            + (_columns is { } c ? $"{c} columns hold" : "the largest symbol holds") + $" {Math.Max(capacity, 0)}.");

    // Rows are whole, so a symbol holds the largest multiple of its columns within 90 rows and 928 codewords.
    private static int MaxSlots(int? columns) =>
        columns is { } c ? Math.Min(MaxRows, MaxCodewords / c) * c : MaxCodewords;

    private static int ErrorCodewords(int level) => 2 << level;

    // ISO/IEC 15438 recommended minimum error correction level by number of data codewords.
    private static int RecommendedLevel(int dataCodewords) => dataCodewords switch
    {
        <= 40 => 2,
        <= 160 => 3,
        <= 320 => 4,
        _ => 5,
    };

    private int BestColumns(int total)
    {
        var best = 0;
        var bestScore = double.MaxValue;
        for (var columns = 1; columns <= MaxColumns; columns++)
        {
            var rows = Math.Max(MinRows, (total + columns - 1) / columns);
            if (rows * columns > MaxSlots(columns)) continue;

            var score = Math.Abs((double)Width(columns) / (rows * _rowHeight) - 3);
            if (score < bestScore)
            {
                bestScore = score;
                best = columns;
            }
        }

        return best;
    }

    private int Width(int columns) => 17 * (columns + (_compact ? 2 : 4)) + 1;

    // ---- High-level encodation (Annex P greedy) ----

    private static bool IsText(byte b) => b is >= 32 and <= 126 or 9 or 10 or 13;

    private static bool IsDigit(byte b) => (uint)(b - '0') <= 9;

    private static int DigitRun(ReadOnlySpan<byte> data, int start)
    {
        var i = start;
        while (i < data.Length && IsDigit(data[i])) i++;
        return i - start;
    }

    // Text characters from start, stopping where a digit run long enough for numeric compaction begins.
    private static int TextRun(ReadOnlySpan<byte> data, int start)
    {
        var i = start;
        while (i < data.Length && IsText(data[i]))
        {
            if (!IsDigit(data[i]))
            {
                i++;
                continue;
            }

            var digits = DigitRun(data, i);
            if (digits >= MinNumericRun) break;
            i += digits;
        }

        return i - start;
    }

    // Bytes from start until a numeric or text run worth its latch begins; short text runs stay inside.
    private static int ByteRun(ReadOnlySpan<byte> data, int start)
    {
        var i = start;
        while (i < data.Length)
        {
            if (DigitRun(data, i) >= MinNumericRun) break;
            var text = TextRun(data, i);
            if (text >= MinTextRun) break;
            i += text == 0 ? 1 : text;
        }

        return Math.Max(i - start, 1);
    }

    private static void WriteSegments(ReadOnlySpan<byte> data, ref CodewordWriter writer)
    {
        // Text is the mode in force at the start of a symbol.
        var inText = true;
        var inBytes = false;
        var p = 0;
        while (p < data.Length)
        {
            var digits = DigitRun(data, p);
            if (digits >= MinNumericRun)
            {
                writer.Add(NumericLatch);
                WriteNumeric(data.Slice(p, digits), ref writer);
                inText = inBytes = false;
                p += digits;
                continue;
            }

            // From numeric any latch costs the same, so text wins; from byte only a run long enough pays off.
            var text = TextRun(data, p);
            if (text >= MinTextRun || (text > 0 && !inBytes))
            {
                if (!inText) writer.Add(TextLatch);
                WriteText(data.Slice(p, text), ref writer);
                inText = true;
                inBytes = false;
                p += text;
                continue;
            }

            var bytes = ByteRun(data, p);
            WriteBytes(data.Slice(p, bytes), ref writer);
            inText = false;
            inBytes = true;
            p += bytes;
        }
    }

    // Every text segment starts in Alpha; values 0-29 are paired into codewords, an odd one padded with PS.
    private static void WriteText(ReadOnlySpan<byte> text, ref CodewordWriter writer)
    {
        var submode = Alpha;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            int value;
            switch (submode)
            {
                case Alpha:
                    if (c == ' ') value = Space;
                    else if (c is >= (byte)'A' and <= (byte)'Z') value = c - 'A';
                    else if (c is >= (byte)'a' and <= (byte)'z')
                    {
                        writer.AddText(AlphaShiftOrLowerLatch);
                        submode = Lower;
                        continue;
                    }
                    else if (MixedValue[c] >= 0)
                    {
                        writer.AddText(MixedLatchOrAlphaLatch);
                        submode = Mixed;
                        continue;
                    }
                    else
                    {
                        writer.AddText(PunctuationShift);
                        value = PunctuationValue[c];
                    }

                    break;
                case Lower:
                    if (c == ' ') value = Space;
                    else if (c is >= (byte)'a' and <= (byte)'z') value = c - 'a';
                    else if (c is >= (byte)'A' and <= (byte)'Z')
                    {
                        writer.AddText(AlphaShiftOrLowerLatch);
                        value = c - 'A';
                    }
                    else if (MixedValue[c] >= 0)
                    {
                        writer.AddText(MixedLatchOrAlphaLatch);
                        submode = Mixed;
                        continue;
                    }
                    else
                    {
                        writer.AddText(PunctuationShift);
                        value = PunctuationValue[c];
                    }

                    break;
                case Mixed:
                    if (MixedValue[c] >= 0) value = MixedValue[c];
                    else if (c is >= (byte)'A' and <= (byte)'Z')
                    {
                        writer.AddText(MixedLatchOrAlphaLatch);
                        submode = Alpha;
                        continue;
                    }
                    else if (c is >= (byte)'a' and <= (byte)'z')
                    {
                        writer.AddText(AlphaShiftOrLowerLatch);
                        submode = Lower;
                        continue;
                    }
                    else if (i + 1 < text.Length && PunctuationValue[text[i + 1]] >= 0)
                    {
                        writer.AddText(PunctuationLatch);
                        submode = Punctuation;
                        continue;
                    }
                    else
                    {
                        writer.AddText(PunctuationShift);
                        value = PunctuationValue[c];
                    }

                    break;
                default:
                    if (PunctuationValue[c] >= 0) value = PunctuationValue[c];
                    else
                    {
                        writer.AddText(PunctuationShift); // AL
                        submode = Alpha;
                        continue;
                    }

                    break;
            }

            writer.AddText(value);
            i++;
        }

        writer.FlushText();
    }

    // Groups of up to 44 digits, prefixed with 1 and written in base 900, most significant first.
    private static void WriteNumeric(ReadOnlySpan<byte> digits, ref CodewordWriter writer)
    {
        Span<byte> decimals = stackalloc byte[NumericGroup + 1];
        Span<int> base900 = stackalloc int[15];
        for (var offset = 0; offset < digits.Length; offset += NumericGroup)
        {
            var group = digits.Slice(offset, Math.Min(NumericGroup, digits.Length - offset));
            var length = group.Length + 1;
            decimals[0] = 1;
            for (var i = 0; i < group.Length; i++) decimals[i + 1] = (byte)(group[i] - '0');

            var count = 0;
            var head = 0;
            while (head < length)
            {
                var remainder = 0;
                for (var i = head; i < length; i++)
                {
                    var current = remainder * 10 + decimals[i];
                    decimals[i] = (byte)(current / 900);
                    remainder = current % 900;
                }

                base900[count++] = remainder;
                while (head < length && decimals[head] == 0) head++;
            }

            while (count > 0) writer.Add(base900[--count]);
        }
    }

    // 924 when the byte count is a multiple of 6, so decoders know the last 5 codewords are a 6-byte group.
    private static void WriteBytes(ReadOnlySpan<byte> bytes, ref CodewordWriter writer)
    {
        writer.Add(bytes.Length % 6 == 0 ? ByteLatchMultipleOf6 : ByteLatch);
        var i = 0;
        for (; i + 6 <= bytes.Length; i += 6)
        {
            var value = 0UL;
            for (var k = 0; k < 6; k++) value = value << 8 | bytes[i + k];
            writer.Add5Base900(value);
        }

        for (; i < bytes.Length; i++) writer.Add(bytes[i]);
    }

    // ---- Reed-Solomon over GF(929) ----

    // Remainder of data(x) * x^k by g(x) = (x - 3)(x - 3^2)...(x - 3^k); the codewords are its negation.
    private static void WriteErrorCorrection(Span<int> codewords, int dataSlots, int level)
    {
        var generator = Generators[level] ??= BuildGenerator(ErrorCodewords(level));
        var ecc = codewords.Slice(dataSlots);
        ecc.Clear();
        var last = ecc.Length - 1;
        for (var d = 0; d < dataSlots; d++)
        {
            var feedback = (codewords[d] + ecc[0]) % Modulus;
            for (var k = 0; k < last; k++) ecc[k] = (ecc[k + 1] + feedback * generator[k]) % Modulus;
            ecc[last] = feedback * generator[last] % Modulus;
        }

        for (var k = 0; k <= last; k++) ecc[k] = (Modulus - ecc[k]) % Modulus;
    }

    private static int[] BuildGenerator(int count)
    {
        // poly[j] = coefficient of x^j.
        var poly = new int[count + 1];
        poly[0] = 1;
        var root = 1;
        for (var degree = 0; degree < count; degree++)
        {
            root = root * 3 % Modulus;
            poly[degree + 1] = poly[degree];
            for (var j = degree; j > 0; j--) poly[j] = (poly[j - 1] + (Modulus - root) * poly[j]) % Modulus;
            poly[0] = (Modulus - root) * poly[0] % Modulus;
        }

        var negated = new int[count];
        for (var k = 0; k < count; k++) negated[k] = (Modulus - poly[count - 1 - k]) % Modulus;
        return negated;
    }

    // ---- Symbol ----

    private BarcodeMatrix Draw(ReadOnlySpan<int> codewords, int rows, int columns, int level)
    {
        var width = Width(columns);
        var modules = new bool[width * rows * _rowHeight];
        for (var row = 0; row < rows; row++)
        {
            var rowStart = row * _rowHeight * width;
            var cluster = row % 3;
            var table = cluster * Modulus;

            // Row indicators carry rows, columns and level, spread across the three clusters.
            var group = 30 * (row / 3);
            var rowInfo = group + (rows - 1) / 3;
            var levelInfo = group + 3 * level + (rows - 1) % 3;
            var columnInfo = group + columns - 1;
            var (left, right) = cluster switch
            {
                0 => (rowInfo, columnInfo),
                1 => (levelInfo, rowInfo),
                _ => (columnInfo, levelInfo),
            };

            var x = Put(modules, rowStart, StartPattern, 17);
            x = PutCodeword(modules, x, table + left);
            for (var c = 0; c < columns; c++) x = PutCodeword(modules, x, table + codewords[row * columns + c]);
            if (_compact) modules[x] = true;
            else
            {
                x = PutCodeword(modules, x, table + right);
                Put(modules, x, StopPattern, 18);
            }

            for (var copy = 1; copy < _rowHeight; copy++) Array.Copy(modules, rowStart, modules, rowStart + copy * width, width);
        }

        return BarcodeMatrix.Wrap(width, rows * _rowHeight, modules);
    }

    private static int PutCodeword(bool[] modules, int x, int pattern) => Put(modules, x, 0x10000 | Patterns[pattern] << 1, 17);

    private static int Put(bool[] modules, int x, int pattern, int length)
    {
        for (var bit = length - 1; bit >= 0; bit--) modules[x++] = (pattern >> bit & 1) != 0;
        return x;
    }

    private static sbyte[] BuildValues(string chars, bool withSpace)
    {
        var values = new sbyte[128];
        values.AsSpan().Fill(-1);
        for (var i = 0; i < chars.Length; i++) values[chars[i]] = (sbyte)i;
        if (withSpace) values[' '] = Space;
        return values;
    }

    private ref struct CodewordWriter
    {
        private readonly Span<int> _buffer;
        private int _pendingText;

        public CodewordWriter(Span<int> buffer, int start)
        {
            _buffer = buffer;
            Count = start;
            _pendingText = -1;
        }

        public int Count { get; private set; }

        public void Add(int codeword) => _buffer[Count++] = codeword;

        public void AddText(int value)
        {
            if (_pendingText < 0) _pendingText = value;
            else
            {
                Add(30 * _pendingText + value);
                _pendingText = -1;
            }
        }

        public void FlushText()
        {
            if (_pendingText >= 0) AddText(PunctuationShift);
        }

        public void Add5Base900(ulong value)
        {
            for (var k = 4; k >= 0; k--)
            {
                _buffer[Count + k] = (int)(value % 900);
                value /= 900;
            }

            Count += 5;
        }
    }
}
