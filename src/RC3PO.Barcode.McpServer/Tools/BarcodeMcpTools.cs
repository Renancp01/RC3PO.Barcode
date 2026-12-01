using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using RC3PO.Barcode.Abstractions;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Payloads;
using RC3PO.Barcode.Renderers;

namespace RC3PO.Barcode.McpServer.Tools;

/// <summary>Outcome of <see cref="BarcodeMcpTools.ValidateBarcode"/>; sizes are in modules.</summary>
/// <param name="Valid">Whether the content can be encoded as the requested symbology.</param>
/// <param name="Error">The reason the content is invalid; <see langword="null"/> when valid.</param>
/// <param name="NormalizedText">The human-readable text of the symbol (e.g. an EAN with its check digit).</param>
/// <param name="QuietZone">The symbology's minimum quiet zone, in modules.</param>
/// <param name="Width">Width of the symbol's module matrix, in modules.</param>
/// <param name="Height">Height of the symbol's module matrix, in modules.</param>
/// <param name="Boleto">Parsed boleto details; set only when the requested type was "boleto".</param>
public sealed record BarcodeValidation(
    bool Valid,
    string? Error = null,
    string? NormalizedText = null,
    int? QuietZone = null,
    int? Width = null,
    int? Height = null,
    BoletoInfo? Boleto = null);

/// <summary>Fields parsed from a Brazilian boleto by <see cref="BarcodeMcpTools.ValidateBarcode"/>.</summary>
/// <param name="Barcode">The 44 digits encoded in the bars.</param>
/// <param name="DigitableLine">The digitable line as printed (formatted).</param>
/// <param name="IsCollection">Whether this is a collection boleto (barcode starting with 8, e.g. utility bills or taxes).</param>
/// <param name="BankCode">Issuing bank code; <see langword="null"/> for collection boletos.</param>
/// <param name="Amount">Amount in BRL; <see langword="null"/> when the boleto does not carry a monetary amount.</param>
/// <param name="DueDate">Due date as <c>yyyy-MM-dd</c>; <see langword="null"/> when the boleto carries none.</param>
public sealed record BoletoInfo(string Barcode, string DigitableLine, bool IsCollection, string? BankCode, decimal? Amount, string? DueDate);

/// <summary>MCP tools that generate and validate barcodes for AI agents.</summary>
[McpServerToolType]
public static class BarcodeMcpTools
{
    /// <summary>Largest accepted output scale, in units per module.</summary>
    public const double MaxScale = 50;

    /// <summary>Largest accepted bar height, in modules.</summary>
    public const double MaxBarHeight = 1000;

    /// <summary>Largest accepted quiet zone, in modules.</summary>
    public const int MaxQuietZone = 100;

    // Caps the raster canvas (about 64 MB of RGBA) so a model-chosen size cannot exhaust memory.
    /// <summary>Largest accepted output area, in square output units (scaled width times scaled height).</summary>
    public const double MaxPixels = 4096 * 4096;

    private const string TypeValues = "Ean13, Ean8, UpcA, UpcE, Code128, Gs1128, Code39, Code93, Codabar, Interleaved2Of5, Itf14, QrCode, DataMatrix, Pdf417, Aztec";
    private const string FormatValues = "svg, png, bmp, pdf, eps, zpl, ascii";

    // QR modules at the library default of 2 px are too small for a phone camera on screen.
    private const double PixScale = 8;

    /// <summary>Encodes <paramref name="content"/> as a barcode and renders it in the requested format.</summary>
    /// <param name="type">Symbology name, case-insensitive; dashes, underscores and spaces are ignored.</param>
    /// <param name="content">Data to encode.</param>
    /// <param name="format">Output format: svg, png, bmp, pdf, eps, zpl or ascii.</param>
    /// <param name="scale">Output units per module, at most <see cref="MaxScale"/>; <see langword="null"/> keeps the library default.</param>
    /// <param name="barHeight">Bar height in modules for 1D symbologies, at most <see cref="MaxBarHeight"/>; <see langword="null"/> keeps the library default.</param>
    /// <param name="quietZone">Blank margin in modules, at most <see cref="MaxQuietZone"/>; <see langword="null"/> uses the symbology's minimum.</param>
    /// <param name="showText">Whether to print the human-readable text below 1D bars; <see langword="null"/> keeps the library default.</param>
    /// <param name="rotation">Clockwise rotation in degrees (0, 90, 180 or 270); <see langword="null"/> means 0.</param>
    /// <returns>The rendered barcode, or an error result when the type, content or options are invalid.</returns>
    [McpServerTool(Name = "generate_barcode", Title = "Generate barcode", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Encodes content as a 1D or 2D barcode and renders it. PNG and BMP come back as images, PDF as an embedded " +
                 "application/pdf resource (base64 blob), and svg/eps/zpl/ascii as text. Check digits are computed when omitted " +
                 "(e.g. a 12-digit EAN-13). Invalid content returns an error result explaining why.")]
    public static CallToolResult GenerateBarcode(
        [Description("Symbology, case-insensitive; dashes, underscores and spaces are ignored (\"ean-13\", \"qr_code\"). Allowed: " + TypeValues + ".")]
        string type,
        [Description("Data to encode, e.g. \"590123412345\" for Ean13 or any text/URL for QrCode. Gs1128 takes AIs in parentheses: \"(01)09501101530003\".")]
        string content,
        [Description("Output format. Allowed: " + FormatValues + ". Default svg.")]
        string format = "svg",
        [Description("Output units (pixels, points or printer dots) per module, > 0 and <= 50. Default 2.")]
        double? scale = null,
        [Description("Bar height in modules for 1D symbologies, > 0 and <= 1000. Default 50. Ignored by 2D symbologies (QrCode, DataMatrix, Pdf417, Aztec).")]
        double? barHeight = null,
        [Description("Blank margin in modules, 0 to 100. Default is the symbology's minimum (e.g. 11 for Ean13, 4 for QrCode).")]
        int? quietZone = null,
        [Description("Print the human-readable text below 1D bars. Default true.")]
        bool? showText = null,
        [Description("Clockwise rotation in degrees, text included: 0, 90, 180 or 270. Default 0.")]
        int? rotation = null)
    {
        if (!TryParseType(type, out var barcodeType)) return Error(UnknownType(type));
        try
        {
            return Render(BarcodeBuilder.Create(content, barcodeType).Symbol, format, scale, barHeight, quietZone, showText, rotation);
        }
        catch (ArgumentException ex)
        {
            return Error(ex.Message);
        }
    }

    /// <summary>Checks whether <paramref name="content"/> can be encoded as the given symbology, without rendering it.</summary>
    /// <param name="type">Symbology name, case-insensitive, or "boleto".</param>
    /// <param name="content">Content to check.</param>
    /// <returns>A <see cref="BarcodeValidation"/> with the symbol's geometry, or <c>Valid = false</c> and the reason.</returns>
    [McpServerTool(Name = "validate_barcode", Title = "Validate barcode", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false, UseStructuredContent = true)]
    [Description("Checks whether content can be encoded as the given symbology without rendering it. Returns valid, the " +
                 "normalized human-readable text (e.g. EAN with its check digit), minimum quiet zone and matrix size in modules, " +
                 "or valid=false with the reason. Type \"boleto\" parses a Brazilian boleto digitable line (47/48 digits) or " +
                 "44-digit barcode and also returns barcode, digitable line, bank, amount and due date.")]
    public static BarcodeValidation ValidateBarcode(
        [Description("Symbology, case-insensitive. Allowed: " + TypeValues + ", or Boleto.")]
        string type,
        [Description("Content to check.")]
        string content)
    {
        try
        {
            if (string.Equals(Normalize(type), "boleto", StringComparison.OrdinalIgnoreCase)) return ValidateBoleto(content);
            if (!TryParseType(type, out var barcodeType)) return new BarcodeValidation(false, UnknownType(type));
            return Describe(BarcodeBuilder.Create(content, barcodeType).Symbol);
        }
        catch (ArgumentException ex)
        {
            return new BarcodeValidation(false, ex.Message);
        }
    }

    /// <summary>Builds a static Pix BR Code payload and renders it as a QR code.</summary>
    /// <param name="key">Pix key: CPF or CNPJ, e-mail, phone, or random EVP key.</param>
    /// <param name="merchantName">Receiver name, up to 25 characters.</param>
    /// <param name="merchantCity">Receiver city, up to 15 characters.</param>
    /// <param name="amount">Amount in BRL; <see langword="null"/> lets the payer type it.</param>
    /// <param name="txid">Transaction id, 1 to 25 letters or digits; <see langword="null"/> for none.</param>
    /// <param name="description">Free text shown to the payer.</param>
    /// <param name="format">QR code output format: svg, png, bmp, pdf, eps, zpl or ascii.</param>
    /// <returns>The Pix "copia e cola" text followed by the rendered QR code, or an error result when an input is invalid.</returns>
    [McpServerTool(Name = "generate_pix", Title = "Generate Pix QR code", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Builds a static Pix BR Code (Brazilian instant payment, Banco Central EMV standard) and renders it as a QR code. " +
                 "Returns the Pix \"copia e cola\" payload as text plus the QR code (PNG image by default).")]
    public static CallToolResult GeneratePix(
        [Description("Pix key: CPF or CNPJ (digits), e-mail, phone as +55DDDNUMBER, or random EVP key (UUID).")]
        string key,
        [Description("Receiver name, up to 25 characters; accents are stripped.")]
        string merchantName,
        [Description("Receiver city, up to 15 characters; accents are stripped.")]
        string merchantCity,
        [Description("Amount in BRL with up to 2 decimals, e.g. 10.50. Omit to let the payer type it.")]
        decimal? amount = null,
        [Description("Transaction id, 1 to 25 letters/digits. Omit for none.")]
        string? txid = null,
        [Description("Free text shown to the payer.")]
        string? description = null,
        [Description("QR code output format. Allowed: " + FormatValues + ". Default png.")]
        string format = "png")
    {
        try
        {
            var payload = PixPayload.Static(key, merchantName, merchantCity, amount, txid, description).ToString();
            var rendered = Render(BarcodeBuilder.Create(payload, BarcodeType.QrCode).Symbol, format, PixScale, null, null, null, null);
            if (rendered.IsError == true) return rendered;
            rendered.Content.Insert(0, new TextContentBlock { Text = payload });
            return rendered;
        }
        catch (ArgumentException ex)
        {
            return Error(ex.Message);
        }
    }

    private static CallToolResult Render(BarcodeSymbol symbol, string format, double? scale, double? barHeight, int? quietZone, bool? showText,
        int? rotation)
    {
        // Callers catch ArgumentException, so invalid sizes and formats become error results.
        if (scale > MaxScale) return Error($"scale must be <= {MaxScale}.");
        if (barHeight > MaxBarHeight) return Error($"barHeight must be <= {MaxBarHeight}.");
        if (quietZone > MaxQuietZone) return Error($"quietZone must be <= {MaxQuietZone}.");

        // Setters reject zero, negative and NaN values.
        var options = new BarcodeOptions { QuietZone = quietZone ?? symbol.QuietZone };
        if (scale is { } s) options.Scale = s;
        if (barHeight is { } h) options.BarHeight = h;
        if (showText is { } t) options.ShowText = t;
        if (rotation is { } r)
        {
            options.Rotation = r switch
            {
                0 => BarcodeRotation.None,
                90 => BarcodeRotation.Clockwise90,
                180 => BarcodeRotation.UpsideDown,
                270 => BarcodeRotation.Clockwise270,
                _ => throw new ArgumentException($"rotation must be 0, 90, 180 or 270, got {r}."),
            };
        }

        var layout = BarcodeLayout.Compute(symbol, options);
        if (layout.Width * options.Scale * layout.Height * options.Scale > MaxPixels)
            return Error($"Output would be {layout.Width * options.Scale:0} x {layout.Height * options.Scale:0} units, over the " +
                         $"{MaxPixels:0}-unit limit. Lower scale, barHeight or quietZone.");

        ContentBlock block = format?.Trim().ToLowerInvariant() switch
        {
            "svg" => Text(new SvgRenderer()),
            "eps" => Text(new EpsRenderer()),
            "zpl" => Text(new ZplRenderer()),
            "ascii" => Text(new AsciiRenderer()),
            "png" => ImageContentBlock.FromBytes(new PngByteRenderer().Render(symbol, options), "image/png"),
            "bmp" => ImageContentBlock.FromBytes(new BmpRenderer().Render(symbol, options), "image/bmp"),
            "pdf" => new EmbeddedResourceBlock
            {
                Resource = BlobResourceContents.FromBytes(new PdfRenderer().Render(symbol, options), "barcode://generated/barcode.pdf", "application/pdf"),
            },
            _ => throw new ArgumentException($"Unknown format '{format}'. Allowed: {FormatValues}."),
        };
        return new CallToolResult { Content = [block] };

        TextContentBlock Text(IBarcodeRenderer<string> renderer) => new() { Text = renderer.Render(symbol, options) };
    }

    private static BarcodeValidation Describe(BarcodeSymbol symbol) =>
        new(true, NormalizedText: symbol.Text, QuietZone: symbol.QuietZone, Width: symbol.Matrix.Width, Height: symbol.Matrix.Height);

    private static BarcodeValidation ValidateBoleto(string content)
    {
        var digits = content?.Count(char.IsDigit) ?? 0;
        var boleto = digits == 44 ? BoletoPayload.FromBarcode(content!) : BoletoPayload.FromDigitableLine(content!);
        var info = new BoletoInfo(boleto.Barcode, boleto.DigitableLine, boleto.IsCollection, boleto.BankCode, boleto.Amount,
            boleto.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        // Boletos are printed as Interleaved 2 of 5, so report that symbol's geometry.
        return Describe(BarcodeBuilder.Create(boleto.Barcode, BarcodeType.Interleaved2Of5).Symbol) with { Boleto = info };
    }

    private static bool TryParseType(string? type, out BarcodeType result)
    {
        var name = Array.Find(Enum.GetNames(typeof(BarcodeType)), n => string.Equals(n, Normalize(type), StringComparison.OrdinalIgnoreCase));
        result = name is null ? default : (BarcodeType)Enum.Parse(typeof(BarcodeType), name);
        return name is not null;
    }

    private static string Normalize(string? type) =>
        (type ?? "").Replace("-", "").Replace("_", "").Replace(" ", "");

    private static string UnknownType(string? type) => $"Unknown barcode type '{type}'. Allowed: {TypeValues}.";

    private static CallToolResult Error(string message) =>
        new() { IsError = true, Content = [new TextContentBlock { Text = message }] };
}
