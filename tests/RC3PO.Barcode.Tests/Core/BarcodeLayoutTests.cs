using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.TwoDimensional;

namespace RC3PO.Barcode.Tests.Core;

public class BarcodeLayoutTests
{
    public static TheoryData<string> Symbols() => new()
    {
        "QR:1",
        "QR:https://example.com/produto/12345",
        "QR:" + new string('A', 900),
        "DM:RC3PO",
        "DM:" + new string('7', 300),
    };

    // Every dark module is covered by exactly one bar and no light module by any: merging must not change the picture.
    [Theory]
    [MemberData(nameof(Symbols))]
    public void Bars_CoverExactlyTheDarkModulesOnce(string spec)
    {
        var matrix = Encode(spec).Matrix;
        var layout = BarcodeLayout.Compute(Encode(spec), new BarcodeOptions { QuietZone = 0, ShowText = false });

        var covered = new int[matrix.Width * matrix.Height];
        foreach (var bar in layout.Bars)
        {
            for (var y = (int)bar.Y; y < bar.Y + bar.Height; y++)
            {
                for (var x = (int)bar.X; x < bar.X + bar.Width; x++)
                {
                    covered[y * matrix.Width + x]++;
                }
            }
        }

        for (var y = 0; y < matrix.Height; y++)
        {
            for (var x = 0; x < matrix.Width; x++)
            {
                Assert.True(covered[y * matrix.Width + x] == (matrix[x, y] ? 1 : 0), $"module ({x},{y}) covered {covered[y * matrix.Width + x]} times");
            }
        }
    }

    [Fact]
    public void Bars_MergeIdenticalRunsOfConsecutiveRows()
    {
        // 3x3 all dark: one 3x3 rectangle instead of three 3x1 bars.
        var symbol = new BarcodeSymbol(new BarcodeMatrix(3, 3, [true, true, true, true, true, true, true, true, true]), null, 0);

        var bar = Assert.Single(BarcodeLayout.Compute(symbol, new BarcodeOptions { QuietZone = 0 }).Bars);

        Assert.Equal((0d, 0d, 3d, 3d), (bar.X, bar.Y, bar.Width, bar.Height));
    }

    [Fact]
    public void Bars_DoNotMergeRunsThatOnlyOverlap()
    {
        // Row 0: modules 0-1 dark; row 1: modules 0-2 dark -> different runs, two bars.
        var symbol = new BarcodeSymbol(new BarcodeMatrix(3, 2, [true, true, false, true, true, true]), null, 0);

        Assert.Equal(2, BarcodeLayout.Compute(symbol, new BarcodeOptions { QuietZone = 0 }).Bars.Count);
    }

    [Theory]
    [InlineData(BarcodeRotation.None, 117, 60)]
    [InlineData(BarcodeRotation.Clockwise90, 60, 117)]
    [InlineData(BarcodeRotation.UpsideDown, 117, 60)]
    [InlineData(BarcodeRotation.Clockwise270, 60, 117)]
    public void Rotation_SwapsCanvasForQuarterTurns(BarcodeRotation rotation, double width, double height)
    {
        var layout = BarcodeLayout.Compute(Ean13(), new BarcodeOptions { QuietZone = 11, Rotation = rotation });

        Assert.Equal((width, height), (layout.Width, layout.Height));
        Assert.Equal(rotation, layout.Rotation);
    }

    // Row 0: "##.", row 1: "..#" (3 x 2 modules, no quiet zone): every turn of this shape is distinct.
    [Theory]
    [InlineData(BarcodeRotation.None, "0,0,2,1|2,1,1,1")]
    [InlineData(BarcodeRotation.Clockwise90, "0,2,1,1|1,0,1,2")]
    [InlineData(BarcodeRotation.UpsideDown, "0,0,1,1|1,1,2,1")]
    [InlineData(BarcodeRotation.Clockwise270, "0,1,1,2|1,0,1,1")]
    public void Rotation_TurnsBarsOfAnAsymmetricMatrix(BarcodeRotation rotation, string expected)
    {
        var symbol = new BarcodeSymbol(new BarcodeMatrix(3, 2, [true, true, false, false, false, true]), null, 0);

        var bars = BarcodeLayout.Compute(symbol, new BarcodeOptions { QuietZone = 0, Rotation = rotation }).Bars;

        Assert.Equal(expected, string.Join("|", bars.Select(b => $"{b.X},{b.Y},{b.Width},{b.Height}").OrderBy(b => b, StringComparer.Ordinal)));
    }

    // The streamed (merged) bars of a real symbol, turned, cover exactly the turned dark modules.
    [Theory]
    [InlineData(BarcodeRotation.Clockwise90)]
    [InlineData(BarcodeRotation.UpsideDown)]
    [InlineData(BarcodeRotation.Clockwise270)]
    public void Rotation_BarsCoverTheTurnedModules(BarcodeRotation rotation)
    {
        var symbol = new DataMatrixEncoder().Encode("RC3PO rotation");
        var matrix = symbol.Matrix;
        var layout = BarcodeLayout.Compute(symbol, new BarcodeOptions { QuietZone = 0, Rotation = rotation });
        var width = (int)layout.Width;

        var covered = new int[(int)layout.Width * (int)layout.Height];
        foreach (var bar in layout.Bars)
        {
            for (var y = (int)bar.Y; y < bar.Y + bar.Height; y++)
            {
                for (var x = (int)bar.X; x < bar.X + bar.Width; x++) covered[y * width + x]++;
            }
        }

        for (var y = 0; y < matrix.Height; y++)
        {
            for (var x = 0; x < matrix.Width; x++)
            {
                var (tx, ty) = rotation switch
                {
                    BarcodeRotation.Clockwise90 => (matrix.Height - 1 - y, x),
                    BarcodeRotation.UpsideDown => (matrix.Width - 1 - x, matrix.Height - 1 - y),
                    _ => (y, matrix.Width - 1 - x),
                };
                Assert.True(covered[ty * width + tx] == (matrix[x, y] ? 1 : 0), $"module ({x},{y})");
            }
        }
    }

    [Theory]
    [InlineData(BarcodeRotation.None, "6.5,60|35,60|82,60")]
    [InlineData(BarcodeRotation.Clockwise90, "0,6.5|0,35|0,82")]
    [InlineData(BarcodeRotation.UpsideDown, "110.5,0|82,0|35,0")]
    [InlineData(BarcodeRotation.Clockwise270, "60,110.5|60,82|60,35")]
    public void Rotation_TurnsTextAnchorsAndAngles(BarcodeRotation rotation, string anchors)
    {
        var texts = BarcodeLayout.Compute(Ean13(), new BarcodeOptions { QuietZone = 11, Rotation = rotation }).Texts;

        Assert.Equal(anchors, string.Join("|", texts.Select(t => FormattableString.Invariant($"{t.X},{t.Y}"))));
        Assert.All(texts, t => Assert.Equal(rotation, t.Rotation));
    }

    // A 21x21 symbol with text: 21 x 31 canvas, logo hole of 5 modules at (8, 8), off the canvas center vertically.
    [Theory]
    [InlineData(BarcodeRotation.None, 8, 8)]
    [InlineData(BarcodeRotation.Clockwise90, 18, 8)]
    [InlineData(BarcodeRotation.UpsideDown, 8, 18)]
    [InlineData(BarcodeRotation.Clockwise270, 8, 8)]
    public void Rotation_TurnsLogoAreaAndKeepsItFreeOfBars(BarcodeRotation rotation, double x, double y)
    {
        var modules = Enumerable.Range(0, 21 * 21).Select(i => i % 3 != 0).ToArray();
        var symbol = new BarcodeSymbol(new BarcodeMatrix(21, 21, modules), "TXT", 0, maxLogoSize: 0.3);

        var layout = BarcodeLayout.Compute(symbol, new BarcodeOptions { QuietZone = 0, Logo = new BarcodeLogo(PngHeader, 0.3), Rotation = rotation });

        var area = layout.LogoArea!.Value;
        Assert.Equal((x, y, 5d, 5d), (area.X, area.Y, area.Width, area.Height));
        Assert.DoesNotContain(layout.Bars, b => b.X < area.X + area.Width && b.X + b.Width > area.X
                                                && b.Y < area.Y + area.Height && b.Y + b.Height > area.Y);
    }

    [Fact]
    public void Margin_SurroundsQuietZoneAndText()
    {
        var plain = BarcodeLayout.Compute(Ean13(), new BarcodeOptions { QuietZone = 11 });
        var framed = BarcodeLayout.Compute(Ean13(), new BarcodeOptions { QuietZone = 11, Margin = 3 });

        Assert.Equal((plain.Width + 6, plain.Height + 6), (framed.Width, framed.Height));
        Assert.Equal(plain.Bars.Select(b => (b.X + 3, b.Y + 3, b.Width, b.Height)), framed.Bars.Select(b => (b.X, b.Y, b.Width, b.Height)));
        Assert.Equal(plain.Texts.Select(t => (t.X + 3, t.Y + 3)), framed.Texts.Select(t => (t.X, t.Y)));
    }

    [Fact]
    public void Margin_IsAppliedBeforeRotation()
    {
        var layout = BarcodeLayout.Compute(new BarcodeSymbol(new BarcodeMatrix(2, 1, [true, false]), null, 0),
            new BarcodeOptions { QuietZone = 0, BarHeight = 5, Margin = 1, Rotation = BarcodeRotation.Clockwise90 });

        // Unrotated 4 x 7 with the bar at (1, 1, 1, 5); a quarter turn puts it at (7 - 1 - 5, 1).
        Assert.Equal((7d, 4d), (layout.Width, layout.Height));
        var bar = Assert.Single(layout.Bars);
        Assert.Equal((1d, 1d, 5d, 1d), (bar.X, bar.Y, bar.Width, bar.Height));
    }

    private static readonly byte[] PngHeader = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private static BarcodeSymbol Ean13() => new RC3PO.Barcode.Encoders.OneDimensional.Ean13Encoder().Encode("590123412345");

    private static BarcodeSymbol Encode(string spec) => spec.StartsWith("QR:", StringComparison.Ordinal)
        ? new QrCodeEncoder().Encode(spec.Substring(3))
        : new DataMatrixEncoder().Encode(spec.Substring(3));
}
