namespace RC3PO.Barcode.Core;

/// <summary>RGBA color, independent of System.Drawing so every renderer and target framework can use it.</summary>
public readonly struct BarcodeColor
{
    /// <summary>Creates a color from its channels.</summary>
    /// <param name="r">Red, 0 to 255.</param>
    /// <param name="g">Green, 0 to 255.</param>
    /// <param name="b">Blue, 0 to 255.</param>
    /// <param name="a">Alpha, 0 (transparent) to 255 (opaque).</param>
    public BarcodeColor(byte r, byte g, byte b, byte a = 255)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }

    /// <summary>Opaque black.</summary>
    public static BarcodeColor Black => new(0, 0, 0);

    /// <summary>Opaque white.</summary>
    public static BarcodeColor White => new(255, 255, 255);

    /// <summary>Fully transparent (alpha 0).</summary>
    public static BarcodeColor Transparent => new(0, 0, 0, 0);

    /// <summary>Red channel, 0 to 255.</summary>
    public byte R { get; }

    /// <summary>Green channel, 0 to 255.</summary>
    public byte G { get; }

    /// <summary>Blue channel, 0 to 255.</summary>
    public byte B { get; }

    /// <summary>Alpha channel, 0 (transparent) to 255 (opaque).</summary>
    public byte A { get; }
}
