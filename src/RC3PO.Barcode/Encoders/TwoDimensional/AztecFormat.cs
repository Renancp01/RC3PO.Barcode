namespace RC3PO.Barcode.Encoders.TwoDimensional;

/// <summary>Which Aztec Code symbol formats the encoder may pick from.</summary>
public enum AztecFormat
{
    /// <summary>The smallest symbol that fits: compact (1-4 layers) first, then full-range from 4 layers.</summary>
    Auto,

    /// <summary>Compact symbols only: 1-4 layers, 15x15 to 27x27, at most 64 data codewords.</summary>
    Compact,

    /// <summary>Full-range symbols only: 1-32 layers, 19x19 to 151x151.</summary>
    Full,
}
