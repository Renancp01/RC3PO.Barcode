# API reference

Start with [BarcodeBuilder](RC3PO.Barcode.Core.BarcodeBuilder.yml): `Create` encodes and validates, the `With*` methods
set options, and the `To*` methods render. Symbology-specific options live on the encoders in
`RC3PO.Barcode.Encoders.OneDimensional` and `RC3PO.Barcode.Encoders.TwoDimensional`; payloads (Pix, boleto, Wi-Fi,
vCard) are in `RC3PO.Barcode.Payloads`.
