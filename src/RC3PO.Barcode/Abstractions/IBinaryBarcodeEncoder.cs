using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Abstractions;

/// <summary>
/// An encoder that also takes raw bytes (signed or encrypted payloads, compressed data): they are encoded as-is,
/// with no character set conversion and no ECI. Implemented by the 2D symbologies.
/// </summary>
public interface IBinaryBarcodeEncoder : IBarcodeEncoder
{
    /// <summary>Encodes <paramref name="data"/> into a symbol as-is.</summary>
    /// <param name="data">Raw bytes to encode.</param>
    /// <returns>The encoded symbol.</returns>
    /// <exception cref="InvalidBarcodeException">Data is empty or exceeds the symbology's capacity.</exception>
    BarcodeSymbol Encode(ReadOnlySpan<byte> data);
}
