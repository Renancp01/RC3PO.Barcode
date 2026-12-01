using RC3PO.Barcode.Core;
using ZXing;
using System.Text;
using ZXing.Common;

namespace RC3PO.Barcode.Tests.Support;

/// <summary>
/// Rasterizes a matrix in memory and decodes it with ZXing.Net, standing in for a real scanner.
/// Every successful decode is repeated with zxing-cpp, an independent code base, which must read the same text:
/// a bug shared by our encoder and one decoder (e.g. the PDF417 table both took from ZXing) no longer passes.
/// </summary>
public static class ZXingDecoder
{
    public static string? Decode(BarcodeMatrix matrix, BarcodeFormat format, int scale = 2, int quietZone = 11) =>
        DecodeResult(matrix, format, scale, quietZone)?.Text;

    /// <summary>Full ZXing result (format, raw bytes, metadata). <paramref name="extraHints"/> override the defaults.</summary>
    public static Result? DecodeResult(BarcodeMatrix matrix, BarcodeFormat format, int scale = 2, int quietZone = 11,
        IDictionary<DecodeHintType, object>? extraHints = null)
    {
        const int rows = 40;

        var width = (matrix.Width + 2 * quietZone) * scale;
        var height = matrix.Height == 1 ? rows : (matrix.Height + 2 * quietZone) * scale;
        var pixels = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var mx = x / scale - quietZone;
                var my = matrix.Height == 1 ? 0 : y / scale - quietZone;
                var dark = mx >= 0 && mx < matrix.Width && my >= 0 && my < matrix.Height && matrix[mx, my];
                pixels[y * width + x] = dark ? (byte)0 : (byte)255;
            }
        }

        var hints = new Dictionary<DecodeHintType, object>
        {
            [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { format },
            [DecodeHintType.PURE_BARCODE] = true,
        };
        if (extraHints is not null)
        {
            foreach (var pair in extraHints) hints[pair.Key] = pair.Value;
        }

        var result = Read(pixels, width, height, hints);
        CrossCheck(pixels, width, height, format, result, hints);
        return result;
    }

    /// <summary>Decodes a rendered image, given as a dark-pixel predicate. <paramref name="tryHarder"/> also scans rotated.</summary>
    public static string? DecodeImage(int width, int height, Func<int, int, bool> isDark, BarcodeFormat format, bool tryHarder = false)
    {
        var gray = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++) gray[y * width + x] = isDark(x, y) ? (byte)0 : (byte)255;
        }

        var hints = new Dictionary<DecodeHintType, object>
        {
            [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { format },
        };
        if (tryHarder) hints[DecodeHintType.TRY_HARDER] = true;

        var result = Read(gray, width, height, hints);
        CrossCheck(gray, width, height, format, result, hints);
        return result?.Text;
    }

    /// <summary>Throws when ZXing.Net read the symbol but zxing-cpp reads nothing or different content.</summary>
    private static void CrossCheck(byte[] gray, int width, int height, BarcodeFormat format, Result? result,
        Dictionary<DecodeHintType, object> hints)
    {
#if NET
        // only a success is cross-checked: tests that expect a failure (e.g. an oversized logo) keep ZXing.Net's verdict
        if (result is null) return;

        var code39Check = hints.ContainsKey(DecodeHintType.ASSUME_CODE_39_CHECK_DIGIT);
        var tryHarder = hints.ContainsKey(DecodeHintType.TRY_HARDER);
        using var reader = new ZXingCpp.BarcodeReader
        {
            Formats = ZXingCpp.BarcodeFormats.Parse(format.ToString()),
            TryHarder = tryHarder,
            TryRotate = tryHarder,
            ValidateOptionalChecksum = code39Check,
        };
        var found = reader.From(new ZXingCpp.ImageView(gray, width, height, ZXingCpp.ImageFormat.Lum));
        if (found.Length == 0)
            throw new Xunit.Sdk.XunitException($"ZXing.Net read {format} \"{result.Text}\" but zxing-cpp found no symbol.");

        // compare content bytes: zxing-cpp guesses a charset for binary data and its Text stops at the first NUL
        var cpp = Latin1.GetString(found[0].Bytes);
        var net = result.Text;
        var netBytes = Latin1.GetString(Encoding.UTF8.GetBytes(net)); // ZXing.Net may have decoded the bytes as UTF-8

        // the two decoders follow different conventions for the same symbol
        switch (format)
        {
            case BarcodeFormat.UPC_A: net = "0" + net; break; // zxing-cpp returns the EAN-13 form
            case BarcodeFormat.UPC_E: net = "0" + ZXing.OneD.UPCEReader.convertUPCEtoUPCA(net); break;
            case BarcodeFormat.CODABAR when net.Length < cpp.Length: cpp = cpp.Substring(1, cpp.Length - 2); break; // start/stop
            case BarcodeFormat.CODE_39 when code39Check: cpp = cpp.Substring(0, cpp.Length - 1); break; // validated check digit
        }
        if (found[0].ContentType == ZXingCpp.ContentType.GS1)
        {
            // ZXing.Net prefixes "]C1" and drops or adds FNC1 separators; zxing-cpp keeps the separators only
            if (net.StartsWith("]C1", StringComparison.Ordinal)) net = net.Substring(3);
            net = net.Replace("\x1d", "");
            cpp = cpp.Replace("\x1d", "");
        }

        if (cpp == net || cpp == netBytes || cpp == RawBytes(result)) return;

        // zxing-cpp reads Code 39 "+C", "/Q"... as full ASCII whenever it can, ZXing.Net only when told to:
        // such plain Code 39 text has two valid readings, so only the symbol's presence is cross-checked
        if (format == BarcodeFormat.CODE_39 && !hints.ContainsKey(DecodeHintType.USE_CODE_39_EXTENDED_MODE) &&
            System.Text.RegularExpressions.Regex.IsMatch(result.Text, "[$%/+][A-Z]")) return;

        throw new Xunit.Sdk.XunitException($"{format}: ZXing.Net read \"{result.Text}\", zxing-cpp read \"{cpp}\".");
#endif
    }

    private static Result? Read(byte[] gray, int width, int height, Dictionary<DecodeHintType, object> hints) =>
        new MultiFormatReader().decode(
            new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(gray, width, height, RGBLuminanceSource.BitmapFormat.Gray8))), hints);

#if NET
    private static readonly Encoding Latin1 = Encoding.Latin1;

    /// <summary>ZXing.Net's byte-mode segments, for binary content its charset guess turned into replacement characters.</summary>
    private static string? RawBytes(Result result) =>
        result.ResultMetadata?.TryGetValue(ResultMetadataType.BYTE_SEGMENTS, out var segments) == true
            ? Latin1.GetString(((IList<byte[]>)segments).SelectMany(b => b).ToArray())
            : null;
#endif
}
