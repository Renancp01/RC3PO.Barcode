using System.Reflection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace RC3PO.Barcode.McpServer.Tests;

public class StdioServerTests
{
    private static readonly string ServerDll = typeof(StdioServerTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "ServerDll").Value!;

    [Fact]
    public async Task Server_ListsAndCallsToolsOverStdio()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "rc3po-barcode",
            Command = "dotnet",
            Arguments = [ServerDll],
        });

        await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);

        var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
        Assert.Equal(["generate_barcode", "generate_pix", "validate_barcode"], tools.Select(t => t.Name).Order());

        var result = await client.CallToolAsync("generate_barcode",
            new Dictionary<string, object?> { ["type"] = "qrcode", ["content"] = "hello", ["format"] = "png", ["scale"] = 4 },
            cancellationToken: timeout.Token);

        Assert.NotEqual(true, result.IsError);
        var image = Assert.IsType<ImageContentBlock>(Assert.Single(result.Content));
        Assert.Equal("image/png", image.MimeType);
        Assert.True(image.DecodedData.Length > 100);
    }
}
