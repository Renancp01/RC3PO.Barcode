using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Abstractions;

/// <summary>
/// Turns a <see cref="BarcodeSymbol"/> into an output format (SVG, PNG, PDF, ZPL...).
/// Implementations should draw <see cref="BarcodeLayout.Compute(BarcodeSymbol, BarcodeOptions)"/> so every output shares one geometry.
/// </summary>
/// <typeparam name="TOutput">Type of the rendered output, e.g. <see cref="string"/> or <c>byte[]</c>.</typeparam>
public interface IBarcodeRenderer<out TOutput>
{
    /// <summary>Renders <paramref name="symbol"/> using <paramref name="options"/>.</summary>
    /// <param name="symbol">Symbol to draw.</param>
    /// <param name="options">Rendering options.</param>
    /// <returns>The rendered output.</returns>
    TOutput Render(BarcodeSymbol symbol, BarcodeOptions options);
}
