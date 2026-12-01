namespace RC3PO.Barcode.Core;

/// <summary>Clockwise rotation of the whole output (bars, text and logo). The value is the angle in degrees.</summary>
public enum BarcodeRotation
{
    /// <summary>No rotation.</summary>
    None = 0,
    /// <summary>Turned 90 degrees clockwise.</summary>
    Clockwise90 = 90,
    /// <summary>Turned 180 degrees.</summary>
    UpsideDown = 180,
    /// <summary>Turned 270 degrees clockwise (90 degrees counterclockwise).</summary>
    Clockwise270 = 270,
}
