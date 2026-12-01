using System.Text;
using RC3PO.Barcode.McpServer.Tools;

namespace RC3PO.Barcode.McpServer.Tests;

/// <summary>
/// The tool arguments come from a model: any combination must end in a result (an error result at worst), never an
/// exception, and never an output past the size caps. Seeded, so a failure replays.
/// </summary>
public class BarcodeMcpToolsFuzzTests
{
    private static readonly string[] Types =
        ["ean13", "EAN-8", "upca", "upc_e", "code128", "gs1-128", "code39", "code93", "codabar", "interleaved2of5", "itf14",
         "qr code", "datamatrix", "pdf417", "aztec", "boleto", "", " ", "unknown", "ean13\0", "QR_CODE_"];

    private static readonly string[] Formats = ["svg", "png", "bmp", "pdf", "eps", "zpl", "ascii", "PNG", "", "gif", "svg ", "pdf\n"];

    private static readonly double?[] Sizes =
        [null, 0, -1, 1e-9, 0.5, 1, 2, 7.3, 50, 50.0001, 1000, 1001, 1e308, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.Epsilon];

    private static readonly int?[] QuietZones = [null, -1, 0, 4, 100, 101, int.MaxValue, int.MinValue];
    private static readonly int?[] Rotations = [null, 0, 90, 180, 270, 45, -90, 360, int.MaxValue];

    private static readonly decimal?[] Amounts =
        [null, 0m, -1m, 0.001m, 0.01m, 10.5m, 99999999.99m, 1e10m, decimal.MaxValue, decimal.MinValue];

    [Fact]
    public void GenerateBarcode_AnyArguments_ReturnsAResult()
    {
        var random = new Random(6000);
        for (var i = 0; i < 3000; i++)
        {
            var type = Types[random.Next(Types.Length)];
            var content = Content(random);
            var format = Formats[random.Next(Formats.Length)];
            var scale = Sizes[random.Next(Sizes.Length)];
            var barHeight = Sizes[random.Next(Sizes.Length)];
            var quietZone = QuietZones[random.Next(QuietZones.Length)];
            var rotation = Rotations[random.Next(Rotations.Length)];
            bool? showText = random.Next(3) switch { 0 => null, 1 => true, _ => false };

            var label = $"#{i}: {type}/{format} scale={scale} barHeight={barHeight} quietZone={quietZone} rotation={rotation} content={Show(content)}";
            var result = Run(label, () => BarcodeMcpTools.GenerateBarcode(type, content, format, scale, barHeight, quietZone, showText, rotation));

            Assert.True(result.Content.Count > 0, label);
        }
    }

    [Fact]
    public void ValidateBarcode_AnyArguments_ReturnsAResult()
    {
        var random = new Random(6100);
        for (var i = 0; i < 3000; i++)
        {
            var type = Types[random.Next(Types.Length)];
            var content = Content(random);

            var result = Run($"#{i}: {type} {Show(content)}", () => BarcodeMcpTools.ValidateBarcode(type, content));

            Assert.True(result.Valid || !string.IsNullOrEmpty(result.Error), $"#{i}: invalid without a reason");
        }
    }

    [Fact]
    public void GeneratePix_AnyArguments_ReturnsAResult()
    {
        var random = new Random(6200);
        string[] keys = ["123e4567-e12b-12d1-a456-426655440000", "12345678909", "fulano@example.com", "+5561912345678", "", "not a key"];
        for (var i = 0; i < 2000; i++)
        {
            var key = random.Next(2) == 0 ? keys[random.Next(keys.Length)] : Content(random);
            var name = Content(random);
            var city = Content(random);
            var amount = Amounts[random.Next(Amounts.Length)];
            var txid = random.Next(3) == 0 ? null : Content(random);
            var description = random.Next(3) == 0 ? null : Content(random);
            var format = Formats[random.Next(Formats.Length)];

            var label = $"#{i}: key={Show(key)} name={Show(name)} city={Show(city)} amount={amount} txid={Show(txid)} format={format}";
            var result = Run(label, () => BarcodeMcpTools.GeneratePix(key, name, city, amount, txid, description, format));

            Assert.True(result.Content.Count > 0, label);
        }
    }

    private static T Run<T>(string label, Func<T> call)
    {
        try
        {
            return call();
        }
        catch (Exception ex)
        {
            Assert.Fail($"{label} threw {ex.GetType().Name}: {ex.Message}");
            throw;
        }
    }

    /// <summary>Mostly plausible content (digits, short text), sometimes control characters, surrogates or 5,000 chars.</summary>
    private static string Content(Random random)
    {
        var length = random.Next(20) == 0 ? 5000 : random.Next(0, 50);
        var digitsOnly = random.Next(2) == 0;
        var sb = new StringBuilder(length);
        for (var i = 0; i < length; i++)
        {
            sb.Append(digitsOnly ? (char)('0' + random.Next(10)) : random.Next(8) switch
            {
                0 => (char)random.Next(0, 32),
                1 => (char)random.Next(0x80, 0x800),
                2 => (char)random.Next(0xD800, 0xE000),
                _ => (char)random.Next(32, 127),
            });
        }

        return sb.ToString();
    }

    private static string Show(string? s) => s is null ? "null" :
        "\"" + string.Concat(s.Take(60).Select(c => c is >= ' ' and <= '~' ? c.ToString() : $"\\u{(int)c:X4}")) +
        (s.Length > 60 ? $"\"… ({s.Length} chars)" : "\"");
}
