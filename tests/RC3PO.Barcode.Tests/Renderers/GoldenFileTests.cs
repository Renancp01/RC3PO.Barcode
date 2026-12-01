using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;

namespace RC3PO.Barcode.Tests.Renderers;

/// <summary>
/// Snapshot of every built-in output for a fixed set of symbols, so a renderer change cannot silently move bars or text.
/// A wanted change: run with UPDATE_GOLDEN=1, review the diff of tests/RC3PO.Barcode.Tests/Golden, commit it.
/// </summary>
public class GoldenFileTests
{
    private static readonly bool Update = Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1";

    public static TheoryData<string> Cases => new() { "ean13", "code128-rotated", "gs1-128", "qr-colors", "datamatrix", "pdf417", "aztec" };

    private static BarcodeBuilder Build(string name) => name switch
    {
        "ean13" => BarcodeBuilder.Create("590123412345", BarcodeType.Ean13),
        "code128-rotated" => BarcodeBuilder.Create("ABC-123", BarcodeType.Code128)
            .WithRotation(BarcodeRotation.Clockwise90).WithMargin(2).WithFontFamily("Helvetica"),
        "gs1-128" => BarcodeBuilder.Create("(01)09501101530003(10)LOT42", BarcodeType.Gs1128).WithBarHeight(30),
        "qr-colors" => BarcodeBuilder.Create("https://example.com", new QrCodeEncoder(QrErrorCorrectionLevel.Q))
            .WithScale(3).WithColors(new BarcodeColor(0x1A, 0x2B, 0x3C), new BarcodeColor(0xF0, 0xF0, 0xE0)),
        "datamatrix" => BarcodeBuilder.Create("SN 4711", new DataMatrixEncoder(DataMatrixShape.Rectangle)),
        "pdf417" => BarcodeBuilder.Create("M1DOE/JOHN EABC123", new Pdf417Encoder(errorCorrectionLevel: 2, columns: 4)),
        "aztec" => BarcodeBuilder.Create("TICKET 42", BarcodeType.Aztec).WithRotation(BarcodeRotation.UpsideDown),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory, MemberData(nameof(Cases))]
    public void Svg(string name) => MatchText(name + ".svg", Build(name).ToSvg());

    [Theory, MemberData(nameof(Cases))]
    public void Eps(string name) => MatchText(name + ".eps", Build(name).ToEps());

    [Theory, MemberData(nameof(Cases))]
    public void Zpl(string name) => MatchText(name + ".zpl", Build(name).ToZpl());

    [Theory, MemberData(nameof(Cases))]
    public void Ascii(string name) => MatchText(name + ".txt", Build(name).ToAscii());

    [Theory, MemberData(nameof(Cases))]
    public void Pdf(string name) => MatchBytes(name + ".pdf", Build(name).ToPdf(), b => b);

    [Theory, MemberData(nameof(Cases))]
    public void Bmp(string name) => MatchBytes(name + ".bmp", Build(name).ToBmp(), b => b);

    // the zlib stream differs between runtimes (.NET 9 moved to zlib-ng), so PNGs are compared by header and pixels
    [Theory, MemberData(nameof(Cases))]
    public void Png(string name) => MatchBytes(name + ".png", Build(name).ToPng(), PngImage);

    private static void MatchText(string file, string actual) => MatchBytes(file, Encoding.UTF8.GetBytes(actual), b => b);

    private static void MatchBytes(string file, byte[] actual, Func<byte[], byte[]> canonical)
    {
        var path = Path.Combine(GoldenDirectory(), file);
        if (Update || !File.Exists(path))
        {
            File.WriteAllBytes(path, actual);
            if (!Update) Assert.Fail($"Created {path}; review it and run again.");
            return;
        }

        var expected = canonical(File.ReadAllBytes(path));
        var got = canonical(actual);
        if (!expected.AsSpan().SequenceEqual(got))
        {
            var at = 0;
            while (at < Math.Min(expected.Length, got.Length) && expected[at] == got[at]) at++;
            Assert.Fail($"{file} differs from the golden file at byte {at} ({got.Length} vs {expected.Length} bytes). " +
                        "If the change is intended, run with UPDATE_GOLDEN=1 and review the diff.");
        }
    }

    /// <summary>Every chunk except IDAT as is, plus the inflated IDAT data (filter bytes and scanlines).</summary>
    private static byte[] PngImage(byte[] png)
    {
        var header = new MemoryStream();
        var zlib = new MemoryStream();
        for (var pos = 8; pos < png.Length;)
        {
            var length = png[pos] << 24 | png[pos + 1] << 16 | png[pos + 2] << 8 | png[pos + 3];
            var type = Encoding.ASCII.GetString(png, pos + 4, 4);
            if (type == "IDAT") zlib.Write(png, pos + 8, length);
            else header.Write(png, pos, length + 12);
            pos += length + 12;
        }

        zlib.Position = 2; // RFC 1950 header; DeflateStream reads the raw body and ignores the Adler-32 after it
        using var inflate = new DeflateStream(zlib, CompressionMode.Decompress);
        inflate.CopyTo(header);
        return header.ToArray();
    }

    private static string GoldenDirectory([CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(here)!)!, "Golden");
}
