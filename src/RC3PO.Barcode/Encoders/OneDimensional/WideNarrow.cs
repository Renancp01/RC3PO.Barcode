namespace RC3PO.Barcode.Encoders.OneDimensional;

/// <summary>
/// Width-coded elements alternating bar, space, bar... A pattern holds one bit per element, MSB first;
/// a set bit marks a wide element.
/// </summary>
internal static class WideNarrow
{
    public static int Width(int pattern, int elements, int wide)
    {
        var width = elements;
        for (var i = 0; i < elements; i++)
        {
            if ((pattern >> i & 1) == 1) width += wide - 1;
        }

        return width;
    }

    /// <returns>The position right after the last element.</returns>
    public static int Write(bool[] modules, int pos, int pattern, int elements, int wide)
    {
        for (var i = elements - 1; i >= 0; i--)
        {
            var width = (pattern >> i & 1) == 1 ? wide : 1;
            if ((elements - 1 - i & 1) == 0)
            {
                for (var k = 0; k < width; k++) modules[pos + k] = true;
            }

            pos += width;
        }

        return pos;
    }
}
