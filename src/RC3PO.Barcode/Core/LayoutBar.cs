namespace RC3PO.Barcode.Core;

/// <summary>A dark rectangle of a <see cref="BarcodeLayout"/>, in modules from the top-left corner of the canvas.</summary>
public readonly struct LayoutBar
{
    /// <summary>Creates a bar from its top-left corner and size.</summary>
    /// <param name="x">Left edge, in modules.</param>
    /// <param name="y">Top edge, in modules.</param>
    /// <param name="width">Width, in modules.</param>
    /// <param name="height">Height, in modules.</param>
    public LayoutBar(double x, double y, double width, double height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    /// <summary>Left edge, in modules.</summary>
    public double X { get; }

    /// <summary>Top edge, in modules.</summary>
    public double Y { get; }

    /// <summary>Width, in modules.</summary>
    public double Width { get; }

    /// <summary>Height, in modules.</summary>
    public double Height { get; }
}
