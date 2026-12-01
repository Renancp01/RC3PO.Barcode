namespace RC3PO.Barcode.Core;

/// <summary>
/// Supported symbologies with their default options. For other options (QR error correction, Code 39 Full ASCII,
/// ITF wide ratio...), pass a configured encoder to <see cref="BarcodeBuilder.Create(string, Abstractions.IBarcodeEncoder)"/>.
/// </summary>
public enum BarcodeType
{
    /// <summary>EAN-13.</summary>
    Ean13,
    /// <summary>EAN-8.</summary>
    Ean8,
    /// <summary>UPC-A.</summary>
    UpcA,
    /// <summary>UPC-E.</summary>
    UpcE,
    /// <summary>Code 128.</summary>
    Code128,
    /// <summary>GS1-128.</summary>
    Gs1128,
    /// <summary>Code 39.</summary>
    Code39,
    /// <summary>Code 93.</summary>
    Code93,
    /// <summary>Codabar.</summary>
    Codabar,
    /// <summary>Interleaved 2 of 5.</summary>
    Interleaved2Of5,
    /// <summary>ITF-14.</summary>
    Itf14,
    /// <summary>QR Code.</summary>
    QrCode,
    /// <summary>Data Matrix.</summary>
    DataMatrix,
    /// <summary>PDF417.</summary>
    Pdf417,
    /// <summary>Aztec Code.</summary>
    Aztec,
}
