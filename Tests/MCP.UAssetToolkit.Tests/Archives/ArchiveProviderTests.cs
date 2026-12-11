using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Services;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

[Collection("Asset sessions")]
public sealed class ArchiveProviderTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "UAssetToolkitArchiveProviderTests", Guid.NewGuid().ToString("N"));
    private readonly List<string> sessions = [];

    public ArchiveProviderTests()
    {
        Directory.CreateDirectory(directory);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "TestSoundClass.uasset"), Path.Combine(directory, "TestSoundClass.uasset"));
        File.WriteAllBytes(Path.Combine(directory, "sample.bin"), [0, 1, 2, 3, 4]);
    }

    [Fact]
    public void Games_AreFilteredAndPaged()
    {
        using var result = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ListGames("GAME_UE4_27", limit: 1)));
        Assert.Contains(result.RootElement.GetProperty("games").EnumerateArray(), item => item.GetString() == "GAME_UE4_27");
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveProviderService.ListGames(limit: 1001));
    }

    [Fact]
    public void ResolveAndReadFile_UseMountedPathAndBoundedPages()
    {
        var session = Open();
        var path = session.Provider.Files.Keys.Single(p => p.EndsWith("sample.bin", StringComparison.OrdinalIgnoreCase));
        using var resolved = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ResolvePath(session.Id, path)));
        Assert.True(resolved.RootElement.GetProperty("found").GetBoolean());
        using var result = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ReadFileBytes(session.Id, path, 1, 2)));
        Assert.Equal(new byte[] { 1, 2 }, Convert.FromBase64String(result.RootElement.GetProperty("base64").GetString()!));
        Assert.True(result.RootElement.GetProperty("hasMore").GetBoolean());
        using var beyond = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ReadFileBytes(session.Id, path, int.MaxValue)));
        Assert.Equal(0, beyond.RootElement.GetProperty("count").GetInt32());
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveProviderService.ReadFileBytes(session.Id, path, length: 262145));
        Assert.Throws<FileNotFoundException>(() => ArchiveProviderService.ReadFileBytes(session.Id, "missing.bin"));
    }

    [Fact]
    public void PackageDetailsAndImports_ExposeBoundedMetadata()
    {
        var session = Open();
        var path = session.Provider.Files.Keys.Single(p => p.EndsWith("TestSoundClass.uasset", StringComparison.OrdinalIgnoreCase));
        using var details = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.GetPackageDetails(session.Id, path)));
        Assert.Equal("legacy", details.RootElement.GetProperty("format").GetString());
        using var imports = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ListImports(session.Id, path, limit: 1)));
        Assert.True(imports.RootElement.GetProperty("count").GetInt32() <= 1);
        Assert.Equal(details.RootElement.GetProperty("ImportMapLength").GetInt32(), imports.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveProviderService.ListImports(session.Id, path, offset: -1));
        using var names = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ListNames(session.Id, path, limit: 1)));
        Assert.Equal(1, names.RootElement.GetProperty("count").GetInt32());
        Assert.Equal(0, names.RootElement.GetProperty("names")[0].GetProperty("index").GetInt32());
        Assert.Equal(details.RootElement.GetProperty("nameCount").GetInt32(), names.RootElement.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public void Localization_ReturnsFallbackAndChecksSession()
    {
        var session = Open();
        using var result = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.GetLocalization(session.Id, "missing", "key", "fallback")));
        Assert.False(result.RootElement.GetProperty("found").GetBoolean());
        Assert.Equal("fallback", result.RootElement.GetProperty("value").GetString());
        Assert.Throws<ArgumentException>(() => ArchiveProviderService.LoadLocalization(session.Id, "../English"));
        Assert.Throws<ArgumentException>(() => ArchiveProviderService.LoadLocalization(session.Id, "0"));
        Assert.Throws<KeyNotFoundException>(() => ArchiveProviderService.GetLocalization("missing", "namespace", "key"));
    }

    private MCP_UAsset_Toolkit.Source.Models.ArchiveSession Open()
    {
        var session = ArchiveService.Open(directory, "GAME_UE4_27");
        sessions.Add(session.Id);
        return session;
    }

    public void Dispose()
    {
        foreach (var session in sessions) ArchiveService.Close(session);
        Directory.Delete(directory, recursive: true);
    }
}
