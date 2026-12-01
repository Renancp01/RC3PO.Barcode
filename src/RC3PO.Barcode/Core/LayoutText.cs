namespace RC3PO.Barcode.Core;

/// <summary>
/// A text item of a <see cref="BarcodeLayout"/>: centered on <see cref="X"/> along its reading direction, baseline
/// through <see cref="Y"/> (modules), turned clockwise by <see cref="Rotation"/> around that anchor.
/// </summary>
public readonly struct LayoutText
{
    /// <summary>Creates a text item anchored at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    /// <param name="text">Text to draw.</param>
    /// <param name="x">Center of the text along its reading direction, in modules.</param>
    /// <param name="y">Baseline position, in modules.</param>
    /// <param name="rotation">Clockwise turn of the text around the anchor.</param>
    public LayoutText(string text, double x, double y, BarcodeRotation rotation = BarcodeRotation.None)
    {
        Text = text;
        X = x;
        Y = y;
        Rotation = rotation;
    }

    /// <summary>Text to draw.</summary>
    public string Text { get; }

    /// <summary>Center of the text along its reading direction, in modules.</summary>
    public double X { get; }

    /// <summary>Baseline position, in modules.</summary>
    public double Y { get; }

    /// <summary>Clockwise turn of the text around (<see cref="X"/>, <see cref="Y"/>); <c>(int)Rotation</c> is the angle in degrees.</summary>
    public BarcodeRotation Rotation { get; }
}
