using RC3PO.Barcode.Core;
using RC3PO.Barcode.Encoders.OneDimensional;
using RC3PO.Barcode.Renderers;

namespace RC3PO.Barcode.Tests.Renderers;

public class AsciiRendererTests
{
    private readonly AsciiRenderer _renderer = new();

    [Fact]
    public void Render_OneDimensionalUsesFullBlocksOverBarHeightLinesAndTextBelow()
    {
        var matrix = new BarcodeMatrix(4, 1, [true, true, false, true]);
        var options = new BarcodeOptions { QuietZone = 1, BarHeight = 20, Scale = 7 };

        var art = _renderer.Render(new BarcodeSymbol(matrix, "AB", 0), options);

        Assert.Equal(" ██ █ \n ██ █ \n  AB  ", art);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(50, 5)]
    [InlineData(1000, 10)]
    public void Render_DerivesLineCountFromBarHeightWithinLimits(double barHeight, int lines)
    {
        var matrix = new BarcodeMatrix(1, 1, [true]);

        var art = _renderer.Render(new BarcodeSymbol(matrix, null, 0), new BarcodeOptions { QuietZone = 0, BarHeight = barHeight });

        Assert.Equal(string.Join("\n", Enumerable.Repeat("█", lines)), art);
    }

    [Fact]
    public void Render_TwoDimensionalPacksTwoRowsPerLine()
    {
        var matrix = new BarcodeMatrix(3, 3, [true, true, false, false, true, true, true, false, true]);

        var art = _renderer.Render(new BarcodeSymbol(matrix, null, 0), new BarcodeOptions { QuietZone = 1 });

        // rows: blank | .##. | ..## | .#.# | blank (5 rows, the last line holds one)
        Assert.Equal(" ▄▄  \n ▄▀█ \n     ", art);
    }

    // " ██ █ " over 2 lines and "  AB  " below, turned: each module becomes a line, the text a column.
    [Theory]
    [InlineData(BarcodeRotation.Clockwise90, "   \n ██\nA██\nB  \n ██\n   ")]
    [InlineData(BarcodeRotation.UpsideDown, "  BA  \n █ ██ \n █ ██ ")]
    [InlineData(BarcodeRotation.Clockwise270, "   \n██ \n  B\n██A\n██ \n   ")]
    public void Render_RotationTurnsCellsAndWritesTextVertically(BarcodeRotation rotation, string expected)
    {
        var matrix = new BarcodeMatrix(4, 1, [true, true, false, true]);
        var options = new BarcodeOptions { QuietZone = 1, BarHeight = 20, Rotation = rotation };

        Assert.Equal(expected, _renderer.Render(new BarcodeSymbol(matrix, "AB", 0), options));
    }

    [Fact]
    public void Render_TwoDimensionalRotationTurnsModulesBeforePacking()
    {
        // ##. / ..# turned clockwise: .# / .# / #. (3 rows x 2 columns), packed two rows per line
        var matrix = new BarcodeMatrix(3, 2, [true, true, false, false, false, true]);
        var options = new BarcodeOptions { QuietZone = 0, Rotation = BarcodeRotation.Clockwise90 };

        Assert.Equal(" █\n▀ ", _renderer.Render(new BarcodeSymbol(matrix, null, 0), options));
    }

    [Fact]
    public void Render_TwoDimensionalFillsEveryRowOfMergedBars()
    {
        // Identical runs on consecutive rows arrive as one taller bar.
        var matrix = new BarcodeMatrix(2, 2, [true, false, true, false]);

        Assert.Equal("█ ", _renderer.Render(new BarcodeSymbol(matrix, null, 0), new BarcodeOptions { QuietZone = 0 }));
    }

    [Fact]
    public void Render_MarginAddsBlankCellsAroundTheArt()
    {
        var matrix = new BarcodeMatrix(2, 2, [true, false, false, false]);

        var art = _renderer.Render(new BarcodeSymbol(matrix, null, 0), new BarcodeOptions { QuietZone = 0, Margin = 2 });

        Assert.Equal("      \n  ▀   \n      ", art); // 2D: 2 blank module rows (one line) on each side
    }

    [Fact]
    public void Render_PlacesGs1SegmentsUnderTheirModules()
    {
        var ean = new Ean13Encoder().Encode("590123412345");

        var lines = _renderer.Render(ean, new BarcodeOptions { QuietZone = 11, BarHeight = 10 }).Split('\n');

        Assert.Equal(2, lines.Length);
        Assert.Equal(117, lines[0].Length);
        Assert.Equal(new string(' ', 6) + "5" + new string(' ', 25) + "901234" + new string(' ', 41) + "123457" + new string(' ', 32), lines[1]);
    }
}
