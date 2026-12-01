using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>
/// Codabar (NW-7) with a 3:1 wide-to-narrow ratio. Content is the data only (digits and - $ : / . +), at least
/// 2 characters; the start and stop characters (A-D) come from the constructor and are not part of
/// <see cref="BarcodeSymbol.Text"/>.
/// </summary>
public sealed class CodabarEncoder : IBarcodeEncoder
{
    /// <summary>Minimum quiet zone (10 narrow modules).</summary>
    public const int QuietZone = 10;

    private const string Alphabet = "0123456789-$:/.+ABCD";
    private const int DataCharacters = 16;
    private const int Wide = 3;

    // 7 elements per character, MSB first, 1 = wide; indexed like Alphabet.
    private static readonly byte[] Patterns =
    [
        0x03, 0x06, 0x09, 0x60, 0x12, 0x42, 0x21, 0x24, 0x30, 0x48, // 0-9
        0x0C, 0x18, 0x45, 0x51, 0x54, 0x15, 0x1A, 0x29, 0x0B, 0x0E, // - $ : / . + A B C D
    ];

    private static readonly byte[] Widths = BuildWidths();

    private readonly int _start;
    private readonly int _stop;

    /// <summary>Creates a Codabar encoder with the given start and stop characters.</summary>
    /// <param name="start">Start character, A-D.</param>
    /// <param name="stop">Stop character, A-D.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> or <paramref name="stop"/> is not A, B, C or D.</exception>
    public CodabarEncoder(char start = 'A', char stop = 'B')
    {
        _start = StartStopIndex(start, nameof(start));
        _stop = StartStopIndex(stop, nameof(stop));
    }

    /// <summary>Encodes data characters as a Codabar symbol framed by the configured start and stop characters.</summary>
    /// <param name="content">At least 2 data characters from digits and <c>- $ : / . +</c>; the start and stop characters are not included.</param>
    /// <returns>The symbol; <see cref="BarcodeSymbol.Text"/> holds <paramref name="content"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="content"/> has fewer than 2 characters or contains a character outside the Codabar data set.</exception>
    public BarcodeSymbol Encode(string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (content.Length == 0) throw new InvalidBarcodeException("Codabar content cannot be empty.");
        // ZXing and zxing-cpp both refuse a single data character, and scanners usually enforce a minimum length
        if (content.Length == 1)
            throw new InvalidBarcodeException("Codabar needs at least 2 data characters; scanners do not read a single one.");

        Span<byte> indexes = content.Length <= 256 ? stackalloc byte[content.Length] : new byte[content.Length];
        // Characters are separated by a narrow gap.
        var width = Widths[_start] + Widths[_stop] + content.Length + 1;
        for (var i = 0; i < content.Length; i++)
        {
            var index = Alphabet.IndexOf(content[i]);
            if ((uint)index >= DataCharacters)
                throw new InvalidBarcodeException(
                    $"Codabar data accepts digits and - $ : / . + only; found '{content[i]}' at position {i}.");
            indexes[i] = (byte)index;
            width += Widths[index];
        }

        var modules = new bool[width];
        var pos = Put(modules, 0, _start);
        foreach (var index in indexes) pos = Put(modules, pos, index);
        Put(modules, pos, _stop);

        return new BarcodeSymbol(BarcodeMatrix.Wrap(width, 1, modules), content, QuietZone);
    }

    private static int Put(bool[] modules, int pos, int index) => WideNarrow.Write(modules, pos, Patterns[index], 7, Wide) + 1;

    private static int StartStopIndex(char c, string paramName) =>
        c is >= 'A' and <= 'D'
            ? DataCharacters + c - 'A'
            : throw new ArgumentOutOfRangeException(paramName, c, "Codabar start/stop must be A, B, C or D.");

    private static byte[] BuildWidths()
    {
        var widths = new byte[Patterns.Length];
        for (var i = 0; i < widths.Length; i++) widths[i] = (byte)WideNarrow.Width(Patterns[i], 7, Wide);
        return widths;
    }
}
