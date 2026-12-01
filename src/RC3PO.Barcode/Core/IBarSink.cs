namespace RC3PO.Barcode.Core;

/// <summary>Receives the bars of a <see cref="BarcodeLayout"/> one by one (see <c>VisitBars</c>), so renderers need no list.</summary>
internal interface IBarSink
{
    void Add(LayoutBar bar);
}
