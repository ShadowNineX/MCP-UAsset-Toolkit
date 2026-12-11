using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Models;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

[Collection("Asset sessions")]
public sealed class MediaExportTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ToolkitMediaTests", Guid.NewGuid().ToString("N"));
    private readonly ArchiveSession session = ArchiveService.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media"),
        "GAME_UE5_1", mappingsPath: Path.Combine(AppContext.BaseDirectory, "Fixtures", "Clay.usmap"));

    [Theory]
    [InlineData("WhiteSquareTexture", ".png", "89504E470D0A1A0A")]
    [InlineData("Cube", ".glb", "676C5446")]
    [InlineData("Cube", ".json", "7B")]
    public async Task ExportsRealPackageToNewDirectory(string name, string extension, string signature)
    {
        var path = session.Provider.Files.Keys.Single(key => key.EndsWith(name + ".uasset", StringComparison.OrdinalIgnoreCase));
        var mode = extension == ".json" ? "json" : "auto";
        using var result = JsonDocument.Parse(await MediaExportTools.ExportArchiveObjectAsync(session.Id, path, name, directory, mode,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(result.RootElement.GetProperty("success").GetBoolean(), result.RootElement.ToString());
        var file = Assert.Single(Directory.GetFiles(directory, "*" + extension, SearchOption.AllDirectories));
        var bytes = await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken);
        Assert.StartsWith(signature, Convert.ToHexString(bytes));
        Assert.Throws<IOException>(() => MediaExportService.Export(session.Id, path, name, directory, mode, null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void RefusesEscapesAndOversizedExportsBeforePublication()
    {
        using var output = new GuardedExportSession(directory, new());
        Assert.Throws<ArgumentException>(() => output.ResolveOutputPath("../escape", "png"));
        Assert.Throws<ArgumentException>(() => output.ResolveOutputPath("safe", "png", "/../../escape"));
        var path = session.Provider.Files.Keys.Single(key => key.EndsWith("Cube.uasset", StringComparison.OrdinalIgnoreCase));
        Assert.Throws<IOException>(() => MediaExportService.Export(session.Id, path, "Cube", directory, "json", new() { MaxBytes = 1 }, TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(directory));
    }

    public void Dispose()
    {
        ArchiveService.Close(session.Id);
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
}
