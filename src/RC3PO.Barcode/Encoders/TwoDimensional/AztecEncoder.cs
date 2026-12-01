using System.Buffers;
using System.Text;
using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Encoders.TwoDimensional;

/// <summary>
/// Aztec Code (ISO/IEC 24778): compact (1-4 layers, 15x15 to 27x27) and full-range (1-32 layers, up to 151x151)
/// symbols, always the smallest that fits the configured <see cref="AztecFormat"/> and error correction.
/// Text is split into the Upper, Lower, Mixed, Punct and Digit modes and Binary Shift runs by a shortest-path
/// search over the encoder states, so mixed content (a Pix payload, a URL) gets close to the minimum bit count.
/// </summary>
/// <remarks>
/// <see cref="Encode(string)"/> encodes characters up to U+00FF as ISO-8859-1, the Aztec default character set,
/// so binary data can be passed as a Latin-1 string. Content with any other character is encoded as UTF-8
/// behind ECI 000026 (FLG(2) "26"). <see cref="Encode(ReadOnlySpan{byte})"/> keeps the bytes as they are, with
/// no ECI; bytes that match a text-mode character still use that mode, which decodes to the same byte.
/// Empty content is rejected: a symbol carries at least one data codeword.
/// </remarks>
public sealed class AztecEncoder : IBinaryBarcodeEncoder
{
    /// <summary>Aztec Code needs no quiet zone (the finder is in the center); one module is a safe margin.</summary>
    public const int QuietZone = 1;

    /// <summary>ISO/IEC 24778 recommendation: 23% of the symbol's codewords, plus 3, for error correction.</summary>
    public const int DefaultErrorCorrectionPercent = 23;

    private const int MinErrorCorrectionPercent = 5;
    private const int MaxErrorCorrectionPercent = 95;
    private const int MaxCompactLayers = 4;
    private const int MaxFullLayers = 32;
    private const int MaxCompactDataWords = 64; // the compact mode message has 6 bits for the count

    // Text modes, in the order of the latch table below.
    private const int Upper = 0;
    private const int Lower = 1;
    private const int Mixed = 2;
    private const int Punct = 3;
    private const int Digit = 4;
    private const int TextModes = 5;

    // Binary Shift states, per mode the shift returns to (Upper, Lower or Mixed): 5-bit length (up to 31 bytes)
    // or 11-bit length (32 to 2078 bytes). Digit and Punct have no B/S and latch to Upper first.
    private const int ShortRun = 5;
    private const int LongRun = 8;
    private const int States = 11;
    private const int MaxShortRun = 31;
    private const int MaxLongRun = 2047 + 31;

    // Steps of the search, stored with the previous state as (step << 4 | previous).
    private const int StepNone = 0;
    private const int StepChar = 1;
    private const int StepShift = 2;
    private const int StepPair = 3;
    private const int StepShiftPair = 4;
    private const int StepLatch = 5;
    private const int StepRunEnd = 6;
    private const int StepRunStart = 7;
    private const int StepRunByte = 8;

    private const int Infinity = int.MaxValue / 4;
    private const int Utf8EciBits = 5 + 5 + 3 + 4 + 4; // P/S, FLG(n), n = 2, digits "2" "6"

    // Code of each byte per text mode, [mode << 8 | byte]; 0 = not in that mode (code 0 is P/S or FLG(n)).
    private static readonly byte[] Codes = BuildCodes();

    // Shortest latch sequence between modes, [from * 5 + to]: the codes, MSB first, and their bit length.
    private static readonly ushort[] LatchCode =
    [
        0, 28, 29, 29 << 5 | 30, 30, // from Upper: L/L, M/L, M/L P/L, D/L
        30 << 4 | 14, 0, 29, 29 << 5 | 30, 30, // from Lower: D/L U/L, M/L, M/L P/L, D/L
        29, 28, 0, 30, 29 << 5 | 30, // from Mixed: U/L, L/L, P/L, U/L D/L
        31, 31 << 5 | 28, 31 << 5 | 29, 0, 31 << 5 | 30, // from Punct: U/L, then L/L, M/L or D/L
        14, 14 << 5 | 28, 14 << 5 | 29, (14 << 5 | 29) << 5 | 30, 0, // from Digit: U/L, then L/L, M/L or M/L P/L
    ];

    private static readonly byte[] LatchLength =
    [
        0, 5, 5, 10, 5,
        9, 0, 5, 10, 5,
        5, 5, 0, 5, 10,
        5, 10, 10, 0, 10,
        4, 9, 9, 14, 0,
    ];

    // GF(2^n) tables indexed by word size n (4 for the mode message, 6/8/10/12 for data); Exp doubled so
    // Exp[log a + log b] needs no modulo.
    private static readonly ushort[]?[] Exp = new ushort[13][];
    private static readonly ushort[]?[] Log = new ushort[13][];

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly int _percent;
    private readonly AztecFormat _format;
    private readonly int _layers;
    private readonly int _capacityBits; // most data bits any allowed symbol holds
    private readonly int _capacityWordSize;

    static AztecEncoder()
    {
        BuildField(4, 0x13);
        BuildField(6, 0x43);
        BuildField(8, 0x12D);
        BuildField(10, 0x409);
        BuildField(12, 0x1069);
    }

    /// <summary>Creates an Aztec Code encoder with the given error correction share, symbol format and layer count.</summary>
    /// <param name="errorCorrectionPercent">
    /// Minimum share of the symbol's codewords used for error correction (5-95), plus the 3 extra codewords the
    /// standard recommends. Space left in the chosen symbol also goes to error correction.
    /// </param>
    /// <param name="format">Symbol formats to choose from.</param>
    /// <param name="layers">
    /// 0 picks the smallest symbol; otherwise a fixed layer count (1-4 compact, 1-32 full-range), which requires
    /// <see cref="AztecFormat.Compact"/> or <see cref="AztecFormat.Full"/>.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="errorCorrectionPercent"/> is outside 5-95, <paramref name="format"/> is not a defined
    /// <see cref="AztecFormat"/>, or <paramref name="layers"/> is outside the range of the chosen format.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="layers"/> is not 0 while <paramref name="format"/> is <see cref="AztecFormat.Auto"/>.</exception>
    public AztecEncoder(int errorCorrectionPercent = DefaultErrorCorrectionPercent, AztecFormat format = AztecFormat.Auto,
        int layers = 0)
    {
        if (errorCorrectionPercent is < MinErrorCorrectionPercent or > MaxErrorCorrectionPercent)
            throw new ArgumentOutOfRangeException(nameof(errorCorrectionPercent), errorCorrectionPercent,
                $"Error correction must be between {MinErrorCorrectionPercent}% and {MaxErrorCorrectionPercent}%.");
        if (format is < AztecFormat.Auto or > AztecFormat.Full)
            throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown Aztec format.");
        if (layers != 0)
        {
            if (format == AztecFormat.Auto)
                throw new ArgumentException("A fixed layer count needs the Compact or Full format.", nameof(layers));
            var max = format == AztecFormat.Compact ? MaxCompactLayers : MaxFullLayers;
            if (layers < 1 || layers > max)
                throw new ArgumentOutOfRangeException(nameof(layers), layers, $"{format} Aztec symbols have 1 to {max} layers.");
        }

        _percent = errorCorrectionPercent;
        _format = format;
        _layers = layers;

        int first = layers == 0 ? 1 : layers, last = layers == 0 ? MaxFullLayers : layers;
        for (var l = first; l <= last; l++)
        {
            var compact = format == AztecFormat.Compact || (format == AztecFormat.Auto && l <= MaxCompactLayers);
            if (compact && l > MaxCompactLayers) break;
            var bits = Math.Max(MaxDataWords(compact, l), 0) * WordSize(l);
            if (bits < _capacityBits) continue;
            _capacityBits = bits;
            _capacityWordSize = WordSize(l);
        }
    }

    /// <summary>Encodes text as a Aztec Code symbol.</summary>
    /// <param name="content">The text to encode.</param>
    /// <returns>The encoded symbol.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> is empty, contains an unpaired UTF-16 surrogate, or does not fit the largest allowed symbol.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length == 0) throw new InvalidBarcodeException("Aztec Code content cannot be empty.");

        var latin1 = true;
        foreach (var c in content)
        {
            if (c <= 0xFF) continue;
            latin1 = false;
            break;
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
                throw new InvalidBarcodeException("Aztec Code content contains an unpaired UTF-16 surrogate.");
            }
        }

        var rented = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            if (latin1)
            {
                for (var i = 0; i < length; i++) rented[i] = (byte)content[i];
            }
            else StrictUtf8.GetBytes(content, 0, content.Length, rented, 0);

            return Encode(rented.AsSpan(0, length), utf8: !latin1);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Encodes raw bytes as-is as a Aztec Code symbol, with no character set conversion and no ECI.</summary>
    /// <param name="data">The bytes to encode.</param>
    /// <returns>The encoded symbol.</returns>
    /// <exception cref="InvalidBarcodeException"><paramref name="data"/> is empty or does not fit the largest allowed symbol.</exception>
    public BarcodeSymbol Encode(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) throw new InvalidBarcodeException("Aztec Code data cannot be empty.");
        return Encode(data, utf8: false);
    }

    private BarcodeSymbol Encode(ReadOnlySpan<byte> data, bool utf8)
    {
        var prefix = utf8 ? Utf8EciBits : 0;
        // Two punctuation characters in 5 bits is the densest case, so longer content can never fit.
        var lowerBound = prefix + (int)Math.Min(((long)data.Length * 5 + 1) / 2, int.MaxValue / 2);
        if (lowerBound > _capacityBits) throw TooLong(lowerBound, atLeast: true);

        var back = ArrayPool<byte>.Shared.Rent((data.Length + 1) * States);
        var ops = ArrayPool<int>.Shared.Rent(3 * data.Length + 3);
        byte[]? bits = null;
        int[]? words = null;
        try
        {
            var bitCount = prefix + Plan(data, back, ops, out var opCount);
            bits = ArrayPool<byte>.Shared.Rent(bitCount);
            var pos = 0;
            if (utf8)
            {
                pos = Put(bits, pos, 0, 5); // P/S
                pos = Put(bits, pos, 0, 5); // FLG(n)
                pos = Put(bits, pos, 2, 3);
                pos = Put(bits, pos, 2 + 2, 4);
                pos = Put(bits, pos, 6 + 2, 4);
            }

            Emit(data, ops.AsSpan(0, opCount), bits, pos);
            var message = bits.AsSpan(0, bitCount);

            Span<int> stuffed = stackalloc int[4];
            stuffed.Clear();
            if (!Select(message, stuffed, out var compact, out var layers, out var dataWords))
                throw TooLong(Stuff(message, _capacityWordSize, default) * _capacityWordSize, atLeast: false);

            var wordSize = WordSize(layers);
            var totalBits = TotalBits(compact, layers);
            var totalWords = totalBits / wordSize;
            words = ArrayPool<int>.Shared.Rent(totalWords);
            var codewords = words.AsSpan(0, totalWords);
            Stuff(message, wordSize, codewords);
            AddErrorCorrection(codewords, dataWords, wordSize);

            // The message bits are no longer needed: reuse the buffer for the placed bits when it is big enough.
            if (bits.Length < totalBits)
            {
                ArrayPool<byte>.Shared.Return(bits);
                bits = null; // not returned twice if the next Rent throws
                bits = ArrayPool<byte>.Shared.Rent(totalBits);
            }

            // Leftover bits that do not make a whole codeword go first, as zeros.
            var placed = bits.AsSpan(0, totalBits);
            pos = totalBits % wordSize;
            placed.Slice(0, pos).Clear();
            foreach (var word in codewords) pos = Put(bits, pos, word, wordSize);

            return Draw(compact, layers, dataWords, placed);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(back);
            ArrayPool<int>.Shared.Return(ops);
            if (bits is not null) ArrayPool<byte>.Shared.Return(bits);
            if (words is not null) ArrayPool<int>.Shared.Return(words);
        }
    }

    private InvalidBarcodeException TooLong(int needed, bool atLeast)
    {
        var symbol = _layers != 0 ? $"the {_layers}-layer {(_format == AztecFormat.Compact ? "compact" : "full-range")} symbol"
            : _format == AztecFormat.Compact ? "the largest compact symbol"
            : "the largest symbol";
        return new InvalidBarcodeException(
            $"Aztec Code content needs {(atLeast ? "at least " : "")}{needed} data bits; {symbol} holds {_capacityBits} at {_percent}% error correction.");
    }

    private static int WordSize(int layers) => layers <= 2 ? 6 : layers <= 8 ? 8 : layers <= 22 ? 10 : 12;

    private static int TotalBits(bool compact, int layers) => ((compact ? 88 : 112) + 16 * layers) * layers;

    private int MaxDataWords(bool compact, int layers)
    {
        var total = TotalBits(compact, layers) / WordSize(layers);
        var data = total - ((total * _percent + 99) / 100 + 3);
        return compact ? Math.Min(data, MaxCompactDataWords) : data;
    }

    private bool Select(ReadOnlySpan<byte> message, Span<int> stuffed, out bool compact, out int layers, out int dataWords)
    {
        dataWords = 0;
        if (_layers != 0)
        {
            compact = _format == AztecFormat.Compact;
            layers = _layers;
            return Fits(compact, layers, message, stuffed, out dataWords);
        }

        if (_format != AztecFormat.Full)
        {
            compact = true;
            for (layers = 1; layers <= MaxCompactLayers; layers++)
            {
                if (Fits(compact, layers, message, stuffed, out dataWords)) return true;
            }
        }

        compact = false;
        if (_format != AztecFormat.Compact)
        {
            // Full-range 1-3 layers are the size of compact 2-4 with less room, so Auto starts at 4.
            for (layers = _format == AztecFormat.Full ? 1 : MaxCompactLayers; layers <= MaxFullLayers; layers++)
            {
                if (Fits(compact, layers, message, stuffed, out dataWords)) return true;
            }
        }

        layers = 0;
        return false;
    }

    private bool Fits(bool compact, int layers, ReadOnlySpan<byte> message, Span<int> stuffed, out int dataWords)
    {
        var wordSize = WordSize(layers);
        var max = MaxDataWords(compact, layers);
        dataWords = 0;
        if (message.Length > max * wordSize) return false; // stuffing only adds bits

        ref var count = ref stuffed[(wordSize - 6) / 2];
        if (count == 0) count = Stuff(message, wordSize, default);
        dataWords = count;
        return count <= max;
    }

    /// <summary>
    /// Cuts the message into codewords, returning their count. A word whose first n-1 bits are all equal gets the
    /// opposite bit appended and only n-1 message bits, so no codeword is all zeros or all ones (those mark
    /// erasures); the last word is padded with ones. <paramref name="words"/> may be empty to only count.
    /// </summary>
    private static int Stuff(ReadOnlySpan<byte> message, int wordSize, Span<int> words)
    {
        var mask = (1 << wordSize) - 2;
        var count = 0;
        for (var i = 0; i < message.Length;)
        {
            var word = 0;
            for (var j = 0; j < wordSize; j++) word = word << 1 | (i + j >= message.Length ? 1 : message[i + j]);

            if ((word & mask) == mask) word &= mask;
            else if ((word & mask) == 0) word |= 1;
            else i++;
            i += wordSize - 1;

            if (!words.IsEmpty) words[count] = word;
            count++;
        }

        return count;
    }

    /// <summary>
    /// Shortest encoding of <paramref name="data"/> starting in Upper mode, by dynamic programming over (position,
    /// state). Writes the chosen steps to <paramref name="ops"/> in reverse order and returns the bit count.
    /// shortcut: each Binary Shift state keeps only its cheapest run, ignoring how close it is to the 31-byte limit
    /// of the short form, so a rare split around that limit can cost a few bits more than optimal; upgrade by
    /// keeping one state per remaining run length if symbol size ever matters at that granularity.
    /// </summary>
    private static int Plan(ReadOnlySpan<byte> data, Span<byte> back, Span<int> ops, out int opCount)
    {
        var n = data.Length;
        // Costs of positions i, i + 1 and i + 2 (punctuation pairs jump two bytes), as a ring of three rows.
        Span<int> cost = stackalloc int[3 * States];
        Span<int> run = stackalloc int[3 * States]; // bytes in the current Binary Shift run
        Span<int> snapshot = stackalloc int[TextModes];
        cost.Fill(Infinity);
        run.Clear();
        cost[Upper] = 0;
        back[Upper] = StepNone;

        for (var i = 0; ; i++)
        {
            var row = i % 3 * States;
            var current = cost.Slice(row, States);
            var currentBack = back.Slice(i * States, States);

            // A run ends: back in the mode it shifted from. The 11-bit length form only covers 32 bytes and up.
            for (var mode = Upper; mode <= Mixed; mode++)
            {
                if (current[ShortRun + mode] < current[mode])
                {
                    current[mode] = current[ShortRun + mode];
                    currentBack[mode] = Step(StepRunEnd, ShortRun + mode);
                }

                if (current[LongRun + mode] < current[mode] && run[row + LongRun + mode] > MaxShortRun)
                {
                    current[mode] = current[LongRun + mode];
                    currentBack[mode] = Step(StepRunEnd, LongRun + mode);
                }
            }

            // Latch tables are already shortest paths, so one relaxation pass from a snapshot is enough.
            current.Slice(0, TextModes).CopyTo(snapshot);
            for (var from = 0; from < TextModes; from++)
            {
                if (snapshot[from] >= Infinity) continue;
                for (var to = 0; to < TextModes; to++)
                {
                    var latched = snapshot[from] + LatchLength[from * TextModes + to];
                    if (to == from || latched >= current[to]) continue;
                    current[to] = latched;
                    currentBack[to] = Step(StepLatch, from);
                }
            }

            if (i == n) break;

            var next = (i + 1) % 3 * States;
            var value = data[i];
            var pair = i + 1 < n ? PairCode(value, data[i + 1]) : 0;
            var inPunct = Codes[Punct << 8 | value] != 0;
            var inUpper = Codes[Upper << 8 | value] != 0;
            for (var mode = 0; mode < TextModes; mode++)
            {
                var at = current[mode];
                if (at >= Infinity) continue;

                var width = mode == Digit ? 4 : 5;
                if (Codes[mode << 8 | value] != 0) Relax(cost, back, next, i + 1, mode, at + width, Step(StepChar, mode));
                else if (mode != Punct && (inPunct || (inUpper && mode is Lower or Digit)))
                    Relax(cost, back, next, i + 1, mode, at + width + 5, Step(StepShift, mode));

                if (pair != 0)
                {
                    var step = mode == Punct ? Step(StepPair, mode) : Step(StepShiftPair, mode);
                    Relax(cost, back, (i + 2) % 3 * States, i + 2, mode, at + (mode == Punct ? 5 : width + 5), step);
                }

                // B/S + 5-bit length + the byte.
                if (mode <= Mixed) RelaxRun(cost, run, back, next, i + 1, ShortRun + mode, at + 18, Step(StepRunStart, mode), 1);
            }

            for (var mode = Upper; mode <= Mixed; mode++)
            {
                var runState = ShortRun + mode;
                var at = current[runState];
                if (at < Infinity)
                {
                    var length = run[row + runState];
                    if (length < MaxShortRun) RelaxRun(cost, run, back, next, i + 1, runState, at + 8, Step(StepRunByte, runState), length + 1);
                    // The long form's header is 11 bits more than the short one's.
                    RelaxRun(cost, run, back, next, i + 1, LongRun + mode, at + 11 + 8, Step(StepRunByte, runState), length + 1);
                }

                runState = LongRun + mode;
                at = current[runState];
                if (at < Infinity && run[row + runState] < MaxLongRun)
                    RelaxRun(cost, run, back, next, i + 1, runState, at + 8, Step(StepRunByte, runState), run[row + runState] + 1);
            }

            current.Fill(Infinity); // becomes row i + 3
        }

        var last = n % 3 * States;
        var best = Upper;
        for (var mode = 1; mode < TextModes; mode++)
        {
            if (cost[last + mode] < cost[last + best]) best = mode;
        }

        // Walk the back pointers from the end; each op is (step << 24 | state << 20 | previous << 16 | run length).
        int position = n, state = best, count = 0, runEnd = 0, runLong = 0;
        while (true)
        {
            var step = back[position * States + state];
            int kind = step >> 4, previous = step & 15;
            if (kind == StepNone) break;

            switch (kind)
            {
                case StepChar or StepShift:
                    position--;
                    break;
                case StepPair or StepShiftPair:
                    position -= 2;
                    break;
                case StepRunEnd:
                    runEnd = position;
                    runLong = previous >= LongRun ? 0x8000 : 0;
                    break;
                case StepRunByte:
                    position--;
                    break;
                case StepRunStart:
                    position--;
                    ops[count++] = StepRunStart << 24 | runLong | (runEnd - position);
                    state = previous;
                    continue;
            }

            if (kind is not (StepRunEnd or StepRunStart)) ops[count++] = kind << 24 | state << 20 | previous << 16;
            state = previous;
        }

        opCount = count;
        return cost[last + best];
    }

    private static byte Step(int kind, int previous) => (byte)(kind << 4 | previous);

    private static void Relax(Span<int> cost, Span<byte> back, int row, int position, int state, int value, byte step)
    {
        if (value >= cost[row + state]) return;
        cost[row + state] = value;
        back[position * States + state] = step;
    }

    private static void RelaxRun(Span<int> cost, Span<int> run, Span<byte> back, int row, int position, int state, int value,
        byte step, int length)
    {
        if (value >= cost[row + state]) return;
        cost[row + state] = value;
        run[row + state] = length;
        back[position * States + state] = step;
    }

    /// <summary>Writes the planned ops (in reverse order) as bits after <paramref name="pos"/>.</summary>
    private static void Emit(ReadOnlySpan<byte> data, ReadOnlySpan<int> ops, Span<byte> bits, int pos)
    {
        var p = 0;
        for (var k = ops.Length - 1; k >= 0; k--)
        {
            var op = ops[k];
            int mode = op >> 20 & 15, width = mode == Digit ? 4 : 5;
            switch (op >> 24)
            {
                case StepChar:
                    pos = Put(bits, pos, Codes[mode << 8 | data[p++]], width);
                    break;
                case StepShift:
                {
                    var value = data[p++];
                    var punct = Codes[Punct << 8 | value];
                    if (punct != 0)
                    {
                        pos = Put(bits, pos, 0, width); // P/S
                        pos = Put(bits, pos, punct, 5);
                    }
                    else
                    {
                        pos = Put(bits, pos, mode == Digit ? 15 : 28, width); // U/S
                        pos = Put(bits, pos, Codes[Upper << 8 | value], 5);
                    }

                    break;
                }
                case StepPair:
                    pos = Put(bits, pos, PairCode(data[p], data[p + 1]), 5);
                    p += 2;
                    break;
                case StepShiftPair:
                    pos = Put(bits, pos, 0, width);
                    pos = Put(bits, pos, PairCode(data[p], data[p + 1]), 5);
                    p += 2;
                    break;
                case StepLatch:
                {
                    var index = (op >> 16 & 15) * TextModes + mode;
                    pos = Put(bits, pos, LatchCode[index], LatchLength[index]);
                    break;
                }
                case StepRunStart:
                {
                    var length = op & 0xFFF;
                    pos = Put(bits, pos, 31, 5); // B/S
                    pos = (op & 0x8000) != 0 ? Put(bits, pos, length - 31, 16) : Put(bits, pos, length, 5);
                    pos = Put(bits, pos, data[p++], 8);
                    break;
                }
                default: // StepRunByte
                    pos = Put(bits, pos, data[p++], 8);
                    break;
            }
        }
    }

    // One bit per byte, MSB first: the stuffing and placement passes read single bits.
    private static int Put(Span<byte> bits, int pos, int value, int count)
    {
        for (var shift = count - 1; shift >= 0; shift--) bits[pos++] = (byte)(value >> shift & 1);
        return pos;
    }

    private static int PairCode(byte first, byte second) => (first, second) switch
    {
        ((byte)'\r', (byte)'\n') => 2,
        ((byte)'.', (byte)' ') => 3,
        ((byte)',', (byte)' ') => 4,
        ((byte)':', (byte)' ') => 5,
        _ => 0,
    };

    private static byte[] BuildCodes()
    {
        var codes = new byte[TextModes << 8];
        codes[Upper << 8 | ' '] = 1;
        codes[Lower << 8 | ' '] = 1;
        codes[Mixed << 8 | ' '] = 1;
        codes[Digit << 8 | ' '] = 1;
        for (var c = 0; c < 26; c++)
        {
            codes[Upper << 8 | 'A' + c] = (byte)(2 + c);
            codes[Lower << 8 | 'a' + c] = (byte)(2 + c);
        }

        for (var d = 0; d < 10; d++) codes[Digit << 8 | '0' + d] = (byte)(2 + d);
        codes[Digit << 8 | ','] = 12;
        codes[Digit << 8 | '.'] = 13;

        // Mixed: control characters 1-13 and 27-31, then @ \ ^ _ ` | ~ DEL.
        for (var c = 1; c <= 13; c++) codes[Mixed << 8 | c] = (byte)(c + 1);
        for (var c = 27; c <= 31; c++) codes[Mixed << 8 | c] = (byte)(c - 12);
        const string mixed = "@\\^_`|~\u007F";
        for (var k = 0; k < mixed.Length; k++) codes[Mixed << 8 | mixed[k]] = (byte)(20 + k);

        // Punct: CR, then codes 2-5 are the pairs (PairCode), then single punctuation from 6.
        codes[Punct << 8 | '\r'] = 1;
        const string punct = "!\"#$%&'()*+,-./:;<=>?[]{}";
        for (var k = 0; k < punct.Length; k++) codes[Punct << 8 | punct[k]] = (byte)(6 + k);
        return codes;
    }

    private static void BuildField(int bits, int polynomial)
    {
        var size = 1 << bits;
        var exp = new ushort[2 * size];
        var log = new ushort[size];
        for (int i = 0, x = 1; i < size - 1; i++)
        {
            exp[i] = exp[i + size - 1] = (ushort)x;
            log[x] = (ushort)i;
            x <<= 1;
            if (x >= size) x ^= polynomial;
        }

        Exp[bits] = exp;
        Log[bits] = log;
    }

    /// <summary>
    /// Reed-Solomon over GF(2^<paramref name="wordSize"/>) with generator roots a^1..a^n: fills the words after
    /// <paramref name="dataWords"/> with check words. The generator depends on the check word count, which varies
    /// with content length, so it is built per call (n^2/2 products, small next to the encoding itself).
    /// </summary>
    private static void AddErrorCorrection(Span<int> words, int dataWords, int wordSize)
    {
        var exp = Exp[wordSize]!;
        var log = Log[wordSize]!;
        var checkWords = words.Length - dataWords;
        var rented = ArrayPool<int>.Shared.Rent(checkWords + 1);
        try
        {
            var generator = rented.AsSpan(0, checkWords + 1);
            generator.Clear();
            generator[0] = 1;
            for (var degree = 0; degree < checkWords; degree++)
            {
                var logRoot = degree + 1;
                generator[degree + 1] = Multiply(exp, log, generator[degree], logRoot);
                for (var k = degree; k > 0; k--) generator[k] ^= Multiply(exp, log, generator[k - 1], logRoot);
            }

            // Logs of the coefficients after the leading 1; -1 marks a zero coefficient.
            for (var k = 1; k <= checkWords; k++) generator[k] = generator[k] == 0 ? -1 : log[generator[k]];

            var check = words.Slice(dataWords);
            check.Clear();
            var last = checkWords - 1;
            for (var i = 0; i < dataWords; i++)
            {
                var feedback = words[i] ^ check[0];
                check.Slice(1).CopyTo(check);
                check[last] = 0;
                if (feedback == 0) continue;

                var logFeedback = log[feedback];
                for (var k = 0; k <= last; k++)
                {
                    var g = generator[k + 1];
                    if (g >= 0) check[k] ^= exp[logFeedback + g];
                }
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rented);
        }
    }

    private static int Multiply(ushort[] exp, ushort[] log, int a, int logB) => a == 0 ? 0 : exp[log[a] + logB];

    /// <summary>Places the data layers, mode message, finder, orientation marks and reference grid.</summary>
    private static BarcodeSymbol Draw(bool compact, int layers, int dataWords, ReadOnlySpan<byte> bits)
    {
        // Full-range symbols insert a reference grid line every 16 modules from the center, outside the core.
        var baseSize = (compact ? 11 : 14) + 4 * layers;
        var size = compact ? baseSize : baseSize + 1 + 2 * ((baseSize / 2 - 1) / 15);
        var center = size / 2;
        var modules = new bool[size * size];

        // Layer coordinate -> matrix coordinate, skipping the grid lines.
        Span<int> map = stackalloc int[baseSize];
        if (compact)
        {
            for (var i = 0; i < baseSize; i++) map[i] = i;
        }
        else
        {
            var half = baseSize / 2;
            for (var i = 0; i < half; i++)
            {
                var offset = i + i / 15;
                map[half - i - 1] = center - offset - 1;
                map[half + i] = center + offset + 1;
            }
        }

        // Layers spiral inward, each side 2 modules thick, counterclockwise from the top-left: left side down,
        // bottom side right, right side up, top side left.
        for (int layer = 0, offset = 0; layer < layers; layer++)
        {
            var side = (layers - layer) * 4 + (compact ? 9 : 12);
            int low = layer * 2, high = baseSize - 1 - low;
            for (var j = 0; j < side; j++)
            {
                for (var k = 0; k < 2; k++)
                {
                    var bit = offset + j * 2 + k;
                    if (bits[bit] != 0) modules[map[low + j] * size + map[low + k]] = true;
                    if (bits[bit + side * 2] != 0) modules[map[high - k] * size + map[low + j]] = true;
                    if (bits[bit + side * 4] != 0) modules[map[high - j] * size + map[high - k]] = true;
                    if (bits[bit + side * 6] != 0) modules[map[low + k] * size + map[high - j]] = true;
                }
            }

            offset += side * 8;
        }

        DrawModeMessage(modules, size, center, compact, layers, dataWords);

        // Bullseye: dark squares at even distances from the center, out to 4 (compact) or 6 (full-range).
        var radius = compact ? 5 : 7;
        for (var d = 0; d < radius; d += 2)
        {
            for (var j = center - d; j <= center + d; j++)
            {
                modules[(center - d) * size + j] = true;
                modules[(center + d) * size + j] = true;
                modules[j * size + center - d] = true;
                modules[j * size + center + d] = true;
            }
        }

        // Orientation marks at the mode message ring corners: 3 top-left, 2 top-right, 1 bottom-right, 0 bottom-left.
        int near = center - radius, far = center + radius;
        modules[near * size + near] = true;
        modules[near * size + near + 1] = true;
        modules[(near + 1) * size + near] = true;
        modules[near * size + far] = true;
        modules[(near + 1) * size + far] = true;
        modules[(far - 1) * size + far] = true;

        if (!compact)
        {
            // Reference grid: lines every 16 modules from the center out to the edges (the rows and columns the
            // layer map skips), dark on the modules an even distance from the center.
            for (var line = 0; line <= center; line += 16)
            {
                for (var k = center & 1; k < size; k += 2)
                {
                    modules[(center - line) * size + k] = true;
                    modules[(center + line) * size + k] = true;
                    modules[k * size + center - line] = true;
                    modules[k * size + center + line] = true;
                }
            }
        }

        return new BarcodeSymbol(BarcodeMatrix.Wrap(size, size, modules), text: null, QuietZone);
    }

    /// <summary>
    /// Layer count and data codeword count (both minus 1) as 4-bit words with Reed-Solomon over GF(16), around the
    /// bullseye: 28 bits in 2 + 5 words (compact) or 40 bits in 4 + 6 words (full-range, skipping the grid line).
    /// </summary>
    private static void DrawModeMessage(bool[] modules, int size, int center, bool compact, int layers, int dataWords)
    {
        Span<int> words = stackalloc int[10];
        int dataCount, total;
        if (compact)
        {
            var value = (layers - 1) << 6 | (dataWords - 1);
            words[0] = value >> 4;
            words[1] = value & 15;
            (dataCount, total) = (2, 7);
        }
        else
        {
            var value = (layers - 1) << 11 | (dataWords - 1);
            for (var k = 0; k < 4; k++) words[k] = value >> (12 - 4 * k) & 15;
            (dataCount, total) = (4, 10);
        }

        words = words.Slice(0, total);
        AddErrorCorrection(words, dataCount, 4);
        Span<byte> bits = stackalloc byte[40];
        var pos = 0;
        foreach (var word in words) pos = Put(bits, pos, word, 4);

        // Clockwise from the top-left: top side left to right, right side down, bottom right to left, left side up.
        var side = compact ? 7 : 10;
        var radius = compact ? 5 : 7;
        for (var i = 0; i < side; i++)
        {
            var offset = compact ? center - 3 + i : center - 5 + i + i / 5;
            if (bits[i] != 0) modules[(center - radius) * size + offset] = true;
            if (bits[i + side] != 0) modules[offset * size + center + radius] = true;
            if (bits[3 * side - 1 - i] != 0) modules[(center + radius) * size + offset] = true;
            if (bits[4 * side - 1 - i] != 0) modules[offset * size + center - radius] = true;
        }
    }
}
