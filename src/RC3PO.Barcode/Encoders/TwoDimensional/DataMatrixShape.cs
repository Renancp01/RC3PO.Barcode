namespace RC3PO.Barcode.Encoders.TwoDimensional;

/// <summary>Which Data Matrix symbol sizes the encoder may pick from.</summary>
public enum DataMatrixShape
{
    /// <summary>The 24 square sizes, 10x10 to 144x144.</summary>
    Square,

    /// <summary>The 6 rectangular sizes, 8x18 to 16x48 (up to 49 data codewords).</summary>
    Rectangle,

    /// <summary>The smallest square or rectangular size that fits; square wins a tie.</summary>
    Auto,
}
