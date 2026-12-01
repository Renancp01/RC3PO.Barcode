using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Renderers;

/// <summary>
/// 1-bit rasterization shared by the PNG and BMP renderers: bars and the built-in 5x7 font, painted into MSB-first
/// packed rows of a caller-owned buffer. Pixel size = layout size * scale, rounded; every edge is snapped
/// independently, so bar widths stay exact multiples of an integer scale.
/// </summary>
internal static class MonochromeRaster
{
    // Font cell in units: 5 columns + 1 spacing = 0.6 em (Courier advance), 7 rows above the baseline + 1 descender.
    private const int GlyphColumns = 5;
    private const int GlyphAdvance = 6;
    private const double UnitsPerEm = 10;

    public static int Pixels(double modules, double scale) => Math.Max(1, RenderFormat.Round(modules * scale));

    /// <summary>Paints every bar and text of <paramref name="layout"/> on <paramref name="canvas"/>.</summary>
    /// <param name="layout">The geometry to paint.</param>
    /// <param name="canvas">The destination pixels.</param>
    /// <param name="scale">Pixels per module.</param>
    public static void Draw(BarcodeLayout layout, Canvas canvas, double scale)
    {
        var sink = new FillSink(canvas, scale);
        layout.VisitBars(ref sink);

        foreach (var text in layout.Texts)
        {
            DrawText(canvas, text, layout.FontSize * scale / UnitsPerEm, scale);
        }
    }

    private readonly struct FillSink(Canvas canvas, double scale) : IBarSink
    {
        public void Add(LayoutBar bar) => canvas.Fill(
            RenderFormat.Round(bar.X * scale), RenderFormat.Round(bar.Y * scale),
            RenderFormat.Round((bar.X + bar.Width) * scale), RenderFormat.Round((bar.Y + bar.Height) * scale));
    }

    // shortcut: fixed 5x7 bitmap font scaled by nearest neighbour; blocky and unreadable below ~1 px per font unit
    // (FontSize * Scale < 10), descenders fall below the baseline and are clipped at the canvas edge like the SVG text.
    private static void DrawText(Canvas canvas, LayoutText text, double unit, double scale)
    {
        var count = RenderFormat.CountPrintable(text.Text);
        if (count == 0) return;

        // Glyphs are laid out unrotated around the anchor, then each run is turned around it.
        double anchorX = text.X * scale, anchorY = text.Y * scale;
        var left = anchorX - (count * GlyphAdvance - 1) * unit / 2; // centered on the ink, not the trailing gap
        var cell = 0;
        foreach (var c in text.Text)
        {
            var ch = RenderFormat.ToPrintableAscii(c);
            if (ch == '\0') continue;

            var glyph = (ch - ' ') * GlyphColumns;
            for (var column = 0; column < GlyphColumns; column++)
            {
                var bits = Font[glyph + column];
                var x0 = left + (cell * GlyphAdvance + column) * unit;
                var x1 = left + (cell * GlyphAdvance + column + 1) * unit;
                for (var row = 0; bits >> row != 0; row++)
                {
                    if ((bits >> row & 1) == 0) continue;
                    var end = row;
                    while ((bits >> (end + 1) & 1) != 0) end++; // one fill per vertical run
                    FillTurned(canvas, text.Rotation, anchorX, anchorY, x0, anchorY + (row - 7) * unit, x1, anchorY + (end - 6) * unit);
                    row = end;
                }
            }

            cell++;
        }
    }

    // Rectangle [x0, x1) x [y0, y1), turned clockwise around the anchor (y grows downwards, so (u, v) -> (-v, u)).
    private static void FillTurned(Canvas canvas, BarcodeRotation rotation, double ax, double ay, double x0, double y0, double x1, double y1)
    {
        double u0 = x0 - ax, u1 = x1 - ax, v0 = y0 - ay, v1 = y1 - ay;
        switch (rotation)
        {
            case BarcodeRotation.Clockwise90: (x0, y0, x1, y1) = (ax - v1, ay + u0, ax - v0, ay + u1); break;
            case BarcodeRotation.UpsideDown: (x0, y0, x1, y1) = (ax - u1, ay - v1, ax - u0, ay - v0); break;
            case BarcodeRotation.Clockwise270: (x0, y0, x1, y1) = (ax + v0, ay - u1, ax + v1, ay - u0); break;
        }

        canvas.Fill(RenderFormat.Round(x0), RenderFormat.Round(y0), RenderFormat.Round(x1), RenderFormat.Round(y1));
    }

    /// <summary>
    /// MSB-first 1-bit rows inside a caller-owned buffer. Row y starts at <c>Origin + y * RowStep</c>: PNG skips its
    /// filter byte (origin 1), BMP stores rows bottom-up (negative step).
    /// </summary>
    public readonly struct Canvas
    {
        private readonly bool _clearBars;

        /// <summary>Wraps <paramref name="pixels"/> as a canvas of <paramref name="width"/> x <paramref name="height"/> pixels.</summary>
        /// <param name="pixels">The buffer holding the packed rows.</param>
        /// <param name="origin">Index in <paramref name="pixels"/> of the first byte of row 0.</param>
        /// <param name="rowStep">Bytes from the start of one row to the start of the next (negative for bottom-up rows).</param>
        /// <param name="width">Width in pixels.</param>
        /// <param name="height">Height in pixels.</param>
        /// <param name="clearBars">Bars clear bits on a canvas pre-filled with ones instead of setting them on zeros.</param>
        public Canvas(byte[] pixels, int origin, int rowStep, int width, int height, bool clearBars)
        {
            _clearBars = clearBars;
            Pixels = pixels;
            Origin = origin;
            RowStep = rowStep;
            Width = width;
            Height = height;
        }

        /// <summary>The buffer holding the packed rows.</summary>
        public byte[] Pixels { get; }

        /// <summary>Index in <see cref="Pixels"/> of the first byte of row 0.</summary>
        public int Origin { get; }

        /// <summary>Bytes from the start of one row to the start of the next (negative for bottom-up rows).</summary>
        public int RowStep { get; }

        /// <summary>Width in pixels.</summary>
        public int Width { get; }

        /// <summary>Height in pixels.</summary>
        public int Height { get; }

        /// <summary>Paints pixels [x0, x1) x [y0, y1) with the foreground, clipped to the canvas.</summary>
        /// <param name="x0">First column, inclusive.</param>
        /// <param name="y0">First row, inclusive.</param>
        /// <param name="x1">End column, exclusive.</param>
        /// <param name="y1">End row, exclusive.</param>
        public void Fill(int x0, int y0, int x1, int y1)
        {
            x0 = Math.Max(x0, 0);
            y0 = Math.Max(y0, 0);
            x1 = Math.Min(x1, Width);
            y1 = Math.Min(y1, Height);
            if (x0 >= x1 || y0 >= y1) return;

            var first = x0 >> 3;
            var last = (x1 - 1) >> 3;
            var firstMask = (byte)(0xFF >> (x0 & 7));
            var lastMask = (byte)(0xFF << (7 - ((x1 - 1) & 7)));
            if (first == last) firstMask &= lastMask;

            for (int y = y0, row = Origin + y0 * RowStep; y < y1; y++, row += RowStep)
            {
                if (_clearBars)
                {
                    Pixels[row + first] &= (byte)~firstMask;
                    if (first == last) continue;
                    for (var i = first + 1; i < last; i++) Pixels[row + i] = 0;
                    Pixels[row + last] &= (byte)~lastMask;
                }
                else
                {
                    Pixels[row + first] |= firstMask;
                    if (first == last) continue;
                    for (var i = first + 1; i < last; i++) Pixels[row + i] = 0xFF;
                    Pixels[row + last] |= lastMask;
                }
            }
        }
    }

    // Classic 5x7 LCD font for ' '..'~': 5 column bytes per glyph, bit 0 = top row, bit 7 = descender row.
    private static readonly byte[] Font =
    [
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x5F, 0x00, 0x00, 0x00, 0x07, 0x00, 0x07, 0x00, 0x14, 0x7F, 0x14, 0x7F, 0x14,
        0x24, 0x2A, 0x7F, 0x2A, 0x12, 0x23, 0x13, 0x08, 0x64, 0x62, 0x36, 0x49, 0x56, 0x20, 0x50, 0x00, 0x08, 0x07, 0x03, 0x00,
        0x00, 0x1C, 0x22, 0x41, 0x00, 0x00, 0x41, 0x22, 0x1C, 0x00, 0x2A, 0x1C, 0x7F, 0x1C, 0x2A, 0x08, 0x08, 0x3E, 0x08, 0x08,
        0x00, 0x80, 0x70, 0x30, 0x00, 0x08, 0x08, 0x08, 0x08, 0x08, 0x00, 0x00, 0x60, 0x60, 0x00, 0x20, 0x10, 0x08, 0x04, 0x02,
        0x3E, 0x51, 0x49, 0x45, 0x3E, 0x00, 0x42, 0x7F, 0x40, 0x00, 0x72, 0x49, 0x49, 0x49, 0x46, 0x21, 0x41, 0x49, 0x4D, 0x33,
        0x18, 0x14, 0x12, 0x7F, 0x10, 0x27, 0x45, 0x45, 0x45, 0x39, 0x3C, 0x4A, 0x49, 0x49, 0x31, 0x41, 0x21, 0x11, 0x09, 0x07,
        0x36, 0x49, 0x49, 0x49, 0x36, 0x46, 0x49, 0x49, 0x29, 0x1E, 0x00, 0x00, 0x14, 0x00, 0x00, 0x00, 0x40, 0x34, 0x00, 0x00,
        0x00, 0x08, 0x14, 0x22, 0x41, 0x14, 0x14, 0x14, 0x14, 0x14, 0x00, 0x41, 0x22, 0x14, 0x08, 0x02, 0x01, 0x59, 0x09, 0x06,
        0x3E, 0x41, 0x5D, 0x59, 0x4E, 0x7C, 0x12, 0x11, 0x12, 0x7C, 0x7F, 0x49, 0x49, 0x49, 0x36, 0x3E, 0x41, 0x41, 0x41, 0x22,
        0x7F, 0x41, 0x41, 0x41, 0x3E, 0x7F, 0x49, 0x49, 0x49, 0x41, 0x7F, 0x09, 0x09, 0x09, 0x01, 0x3E, 0x41, 0x41, 0x51, 0x73,
        0x7F, 0x08, 0x08, 0x08, 0x7F, 0x00, 0x41, 0x7F, 0x41, 0x00, 0x20, 0x40, 0x41, 0x3F, 0x01, 0x7F, 0x08, 0x14, 0x22, 0x41,
        0x7F, 0x40, 0x40, 0x40, 0x40, 0x7F, 0x02, 0x1C, 0x02, 0x7F, 0x7F, 0x04, 0x08, 0x10, 0x7F, 0x3E, 0x41, 0x41, 0x41, 0x3E,
        0x7F, 0x09, 0x09, 0x09, 0x06, 0x3E, 0x41, 0x51, 0x21, 0x5E, 0x7F, 0x09, 0x19, 0x29, 0x46, 0x26, 0x49, 0x49, 0x49, 0x32,
        0x03, 0x01, 0x7F, 0x01, 0x03, 0x3F, 0x40, 0x40, 0x40, 0x3F, 0x1F, 0x20, 0x40, 0x20, 0x1F, 0x3F, 0x40, 0x38, 0x40, 0x3F,
        0x63, 0x14, 0x08, 0x14, 0x63, 0x03, 0x04, 0x78, 0x04, 0x03, 0x61, 0x59, 0x49, 0x4D, 0x43, 0x00, 0x7F, 0x41, 0x41, 0x41,
        0x02, 0x04, 0x08, 0x10, 0x20, 0x00, 0x41, 0x41, 0x41, 0x7F, 0x04, 0x02, 0x01, 0x02, 0x04, 0x40, 0x40, 0x40, 0x40, 0x40,
        0x00, 0x03, 0x07, 0x08, 0x00, 0x20, 0x54, 0x54, 0x78, 0x40, 0x7F, 0x28, 0x44, 0x44, 0x38, 0x38, 0x44, 0x44, 0x44, 0x28,
        0x38, 0x44, 0x44, 0x28, 0x7F, 0x38, 0x54, 0x54, 0x54, 0x18, 0x00, 0x08, 0x7E, 0x09, 0x02, 0x18, 0xA4, 0xA4, 0x9C, 0x78,
        0x7F, 0x08, 0x04, 0x04, 0x78, 0x00, 0x44, 0x7D, 0x40, 0x00, 0x20, 0x40, 0x40, 0x3D, 0x00, 0x7F, 0x10, 0x28, 0x44, 0x00,
        0x00, 0x41, 0x7F, 0x40, 0x00, 0x7C, 0x04, 0x78, 0x04, 0x78, 0x7C, 0x08, 0x04, 0x04, 0x78, 0x38, 0x44, 0x44, 0x44, 0x38,
        0xFC, 0x18, 0x24, 0x24, 0x18, 0x18, 0x24, 0x24, 0x18, 0xFC, 0x7C, 0x08, 0x04, 0x04, 0x08, 0x48, 0x54, 0x54, 0x54, 0x24,
        0x04, 0x04, 0x3F, 0x44, 0x24, 0x3C, 0x40, 0x40, 0x20, 0x7C, 0x1C, 0x20, 0x40, 0x20, 0x1C, 0x3C, 0x40, 0x30, 0x40, 0x3C,
        0x44, 0x28, 0x10, 0x28, 0x44, 0x4C, 0x90, 0x90, 0x90, 0x7C, 0x44, 0x64, 0x54, 0x4C, 0x44, 0x00, 0x08, 0x36, 0x41, 0x00,
        0x00, 0x00, 0x77, 0x00, 0x00, 0x00, 0x41, 0x36, 0x08, 0x00, 0x02, 0x01, 0x02, 0x04, 0x02,
    ];
}
