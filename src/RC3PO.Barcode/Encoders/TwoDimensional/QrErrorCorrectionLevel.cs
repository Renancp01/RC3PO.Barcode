namespace RC3PO.Barcode.Encoders.TwoDimensional;

/// <summary>QR Code error correction level: share of codewords that can be restored when damaged.</summary>
public enum QrErrorCorrectionLevel
{
    /// <summary>About 7%.</summary>
    L,

    /// <summary>About 15%.</summary>
    M,

    /// <summary>About 25%.</summary>
    Q,

    /// <summary>About 30%.</summary>
    H,
}
