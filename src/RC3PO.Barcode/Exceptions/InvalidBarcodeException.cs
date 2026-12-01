namespace RC3PO.Barcode.Exceptions;

/// <summary>Content cannot be encoded: wrong length, invalid character or bad check digit.</summary>
public class InvalidBarcodeException : ArgumentException
{
    /// <summary>Creates the exception with a message that says why the content cannot be encoded.</summary>
    /// <param name="message">Description of the problem.</param>
    public InvalidBarcodeException(string message) : base(message) { }
}
