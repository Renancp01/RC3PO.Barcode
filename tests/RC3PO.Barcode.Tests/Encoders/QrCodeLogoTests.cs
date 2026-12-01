using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;
using RC3PO.Barcode.Tests.Support;
using ZXing;

namespace RC3PO.Barcode.Tests.Encoders;

/// <summary>
/// A logo printed over the center destroys those modules; error correction has to recover them. These tests fix the
/// safe logo area per level (measured worst case across sizes and logo styles, minus a margin) so the guidance in
/// docs/USE-CASES.md stays true.
/// </summary>
public class QrCodeLogoTests
{
    private const string Url = "https://example.com/produto/12345";
    private const string Pix =
        "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***63041D3D";
    private static readonly string Long = string.Concat(Enumerable.Repeat("RC3PO.Barcode logo test ", 16)); // ~v15

    public static TheoryData<QrErrorCorrectionLevel, double, string, LogoStyle> SafeLogos()
    {
        var data = new TheoryData<QrErrorCorrectionLevel, double, string, LogoStyle>();
        (QrErrorCorrectionLevel Level, double Area)[] limits =
        [
            (QrErrorCorrectionLevel.L, 0.02),
            (QrErrorCorrectionLevel.M, 0.05),
            (QrErrorCorrectionLevel.Q, 0.08),
            (QrErrorCorrectionLevel.H, 0.12),
        ];
        foreach (var (level, area) in limits)
        foreach (var content in new[] { Url, Pix, Long })
        foreach (LogoStyle style in Enum.GetValues(typeof(LogoStyle)))
        {
            data.Add(level, area, content, style);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(SafeLogos))]
    public void LogoWithinSafeAreaStillDecodes(QrErrorCorrectionLevel level, double area, string content, LogoStyle style)
    {
        var matrix = new QrCodeEncoder(level).Encode(content).Matrix;

        var withLogo = CoverCenter(matrix, area, style);

        Assert.Equal(content, ZXingDecoder.Decode(withLogo, BarcodeFormat.QR_CODE, quietZone: 4));
    }

    [Fact]
    public void LargeLogoBreaksLowErrorCorrection()
    {
        // 15% of the area is fine at H (see above) but far beyond what L can recover: use H when printing a logo.
        var matrix = new QrCodeEncoder(QrErrorCorrectionLevel.L).Encode(Pix).Matrix;

        Assert.Null(ZXingDecoder.Decode(CoverCenter(matrix, 0.15, LogoStyle.Noise), BarcodeFormat.QR_CODE, quietZone: 4));
    }

    [Fact]
    public void SameLogoDecodesAtHighErrorCorrection()
    {
        var matrix = new QrCodeEncoder(QrErrorCorrectionLevel.H).Encode(Pix).Matrix;

        Assert.Equal(Pix, ZXingDecoder.Decode(CoverCenter(matrix, 0.15, LogoStyle.Noise), BarcodeFormat.QR_CODE, quietZone: 4));
    }

    public enum LogoStyle
    {
        /// <summary>Light logo, or a white pad behind it.</summary>
        White,

        /// <summary>Dark logo.</summary>
        Black,

        /// <summary>Multi-colored logo: each module comes out dark or light at random (fixed seed).</summary>
        Noise,
    }

    /// <summary>Overwrites a centered square covering <paramref name="area"/> of the symbol, as a printed logo would.</summary>
    private static BarcodeMatrix CoverCenter(BarcodeMatrix matrix, double area, LogoStyle style)
    {
        var n = matrix.Width;
        var side = (int)(n * Math.Sqrt(area));
        var start = (n - side) / 2;
        var random = new Random(42);
        var modules = new bool[n * n];
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                var underLogo = x >= start && x < start + side && y >= start && y < start + side;
                modules[y * n + x] = !underLogo
                    ? matrix[x, y]
                    : style switch
                    {
                        LogoStyle.White => false,
                        LogoStyle.Black => true,
                        _ => random.Next(2) == 1,
                    };
            }
        }

        return new BarcodeMatrix(n, n, modules);
    }
}
