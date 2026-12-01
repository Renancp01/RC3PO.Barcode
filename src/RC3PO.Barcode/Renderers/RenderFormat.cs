using System.Globalization;
using System.Text;
using RC3PO.Barcode.Core;

namespace RC3PO.Barcode.Renderers;

/// <summary>Allocation-free, culture-invariant writers shared by the text-based renderers.</summary>
internal static class RenderFormat
{
    /// <summary>Renderers that cannot embed images fail loudly instead of silently dropping the logo.</summary>
    public static void RejectLogo(BarcodeOptions options, string format)
    {
        if (options.Logo is not null)
            throw new NotSupportedException($"{format} output cannot draw a logo; use SvgRenderer or the SkiaSharp package.");
    }

    /// <summary>Rounds half away from zero, so 0.5-module edges snap the same way on every axis.</summary>
    public static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    /// <summary>Writes up to 3 decimals with '.' and no trailing zeros, like <c>ToString("0.###", Invariant)</c>.</summary>
    public static StringBuilder AppendNumber(this StringBuilder sb, double value)
    {
        var scaled = Math.Round(value * 1000, MidpointRounding.AwayFromZero);
        if (!(Math.Abs(scaled) < 9e15)) // also catches NaN; out of the exact long range, let the BCL handle it
            return sb.Append(value.ToString("0.###", CultureInfo.InvariantCulture));

        var n = (long)scaled;
        if (n < 0)
        {
            sb.Append('-');
            n = -n;
        }

        AppendInteger(sb, n / 1000);
        var fraction = (int)(n % 1000);
        if (fraction != 0)
        {
            sb.Append('.').Append((char)('0' + fraction / 100));
            if (fraction % 100 != 0)
            {
                sb.Append((char)('0' + fraction / 10 % 10));
                if (fraction % 10 != 0) sb.Append((char)('0' + fraction % 10));
            }
        }

        return sb;
    }

    public static StringBuilder AppendInteger(this StringBuilder sb, long value) => AppendPadded(sb, value, 1);

    /// <summary>Writes <paramref name="value"/> left-padded with zeros to at least <paramref name="digits"/> digits.</summary>
    public static StringBuilder AppendPadded(this StringBuilder sb, long value, int digits)
    {
        if (value < 0)
        {
            sb.Append('-');
            value = -value;
        }

        Span<char> buffer = stackalloc char[20];
        var i = buffer.Length;
        do
        {
            buffer[--i] = (char)('0' + value % 10);
            value /= 10;
        } while (value != 0);

        for (var pad = digits - (buffer.Length - i); pad > 0; pad--) sb.Append('0');
        for (; i < buffer.Length; i++) sb.Append(buffer[i]);
        return sb;
    }

    /// <summary>
    /// Maps text for outputs limited to printable ASCII (PNG font, PDF/EPS Courier, ZPL): control characters
    /// (e.g. GS1 FNC1 as GS) return <c>'\0'</c> to be skipped, anything beyond '~' becomes '?'.
    /// </summary>
    public static char ToPrintableAscii(char c) => c < ' ' ? '\0' : c > '~' ? '?' : c;

    public static int CountPrintable(string text)
    {
        var count = 0;
        foreach (var c in text)
        {
            if (c >= ' ') count++;
        }

        return count;
    }
}
