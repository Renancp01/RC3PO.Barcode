using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Abstractions;

/// <summary>Turns content into a <see cref="BarcodeSymbol"/>. Encoders know nothing about rendering.</summary>
public interface IBarcodeEncoder
{
    /// <summary>Encodes <paramref name="content"/> into a symbol.</summary>
    /// <param name="content">Text to encode.</param>
    /// <returns>The encoded symbol.</returns>
    /// <exception cref="InvalidBarcodeException">Content is not valid for the symbology.</exception>
    BarcodeSymbol Encode(string content);
}
