using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>Symbol characters and helpers shared by the EAN-13, EAN-8, UPC-A and UPC-E encoders.</summary>
internal static class UpcEanCodes
{
    // 7 bits MSB first. L = odd parity, R = ~L, G = reverse(R); all precomputed to keep the encode loop branch-light.
    internal static readonly byte[] L = [0x0D, 0x19, 0x13, 0x3D, 0x23, 0x31, 0x2F, 0x3B, 0x37, 0x0B];
    internal static readonly byte[] R = [0x72, 0x66, 0x6C, 0x42, 0x5C, 0x4E, 0x50, 0x44, 0x48, 0x74];
    internal static readonly byte[] G = [0x27, 0x33, 0x1B, 0x21, 0x1D, 0x39, 0x05, 0x11, 0x09, 0x17];

    /// <summary>Parses ASCII digits only (char.IsDigit would accept full-width and other Unicode digits).</summary>
    internal static void ReadDigits(string content, Span<int> digits, string symbology)
    {
        for (var i = 0; i < content.Length; i++)
        {
            var d = content[i] - '0';
            if ((uint)d > 9) throw new InvalidBarcodeException($"{symbology} accepts digits only; found '{content[i]}' at position {i}.");
            digits[i] = d;
        }
    }

    internal static void Put(bool[] modules, ref int pos, int bits, int count)
    {
        for (var i = count - 1; i >= 0; i--)
        {
            modules[pos++] = (bits >> i & 1) == 1;
        }
    }
}
