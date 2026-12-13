using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

[Collection("Asset sessions")]
public sealed class ArchiveProviderTests : IDisposable
{
    private const string FixtureName = "TestSoundClass.uasset";
    private const string FixtureProfile = "GAME_UE4_27";
    private const string TotalCountProperty = "totalCount";
    private const string CountProperty = "count";
    private const string SuccessProperty = "success";
    private const string FirstPackage = "/Game/Assets/First";
    private const string FoundProperty = "found";
    private const string ContentFolder = "Content";
    private const string ProjectFolder = "Example";

    private readonly string directory = Path.Combine(Path.GetTempPath(), "UAssetToolkitArchiveProviderTests", Guid.NewGuid().ToString("N"));
    private readonly List<string> sessions = [];

    public ArchiveProviderTests()
    {
        Directory.CreateDirectory(directory);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", FixtureName), Path.Combine(directory, FixtureName));
        File.WriteAllBytes(Path.Combine(directory, "sample.bin"), [0, 1, 2, 3, 4]);
    }

    [Fact]
    public void Games_AreFilteredAndPaged()
    {
        using var result = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ListGames(FixtureProfile, limit: 1)));
        Assert.Contains(result.RootElement.GetProperty("games").EnumerateArray(), item => item.GetString() == FixtureProfile);
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveProviderService.ListGames(limit: 1001));
    }

    [Theory]
    [InlineData("4.26", "GAME_UE4_26")]
    [InlineData("5.3", "GAME_UE5_3")]
    [InlineData("UE 5.3", "GAME_UE5_3")]
    [InlineData("4.27.2", FixtureProfile)]
    public async Task EngineVersionResolvesToTheListedProviderProfile(string version, string profile)
    {
        using var games = JsonDocument.Parse(await ArchiveProviderTools.ListArchiveGamesAsync(version));
        var data = games.RootElement.GetProperty("data");
        Assert.Contains(data.GetProperty("games").EnumerateArray(), item => item.GetString() == profile);
        var session = ArchiveService.Open(directory, version);
        sessions.Add(session.Id);
        Assert.Equal(Enum.Parse<CUE4Parse.UE4.Versions.EGame>(profile), session.Game);
    }

    [Fact]
    public async Task PackageNameToolListsRootAndGameDirectoriesWithoutLosingNameMapBehavior()
    {
        var session = OpenFixturePak();
        using var root = JsonDocument.Parse(await ArchiveProviderTools.ListArchivePackageNamesAsync(session.Id, "/", limit: 1));
        var page = root.RootElement.GetProperty("data");
        Assert.Equal("directory", page.GetProperty("kind").GetString());
        Assert.Equal(2, page.GetProperty(TotalCountProperty).GetInt32());
        Assert.Equal(1, page.GetProperty(CountProperty).GetInt32());
        Assert.True(page.GetProperty("hasMore").GetBoolean());
        using var filtered = JsonDocument.Parse(await ArchiveProviderTools.ListArchivePackageNamesAsync(session.Id, "/Game", query: "second"));
        var data = filtered.RootElement.GetProperty("data");
        Assert.Equal(1, data.GetProperty(TotalCountProperty).GetInt32());
        Assert.EndsWith("Second.umap", Assert.Single(data.GetProperty("packages").EnumerateArray()).GetString(), StringComparison.OrdinalIgnoreCase);
        using var none = JsonDocument.Parse(await ArchiveProviderTools.ListArchivePackageNamesAsync(session.Id, "/game/assets", query: "missing"));
        Assert.True(none.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.Equal(0, none.RootElement.GetProperty("data").GetProperty(CountProperty).GetInt32());
        using var noPackages = JsonDocument.Parse(await ArchiveProviderTools.ListArchivePackageNamesAsync(session.Id, "/Game/NoPackages"));
        Assert.True(noPackages.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.Equal(0, noPackages.RootElement.GetProperty("data").GetProperty(CountProperty).GetInt32());
        using var names = JsonDocument.Parse(await ArchiveProviderTools.ListArchivePackageNamesAsync(session.Id, FirstPackage, limit: 1));
        var package = names.RootElement.GetProperty("data");
        Assert.Equal("package", package.GetProperty("kind").GetString());
        Assert.Equal(0, package.GetProperty("names")[0].GetProperty("index").GetInt32());
        using var pastEnd = JsonDocument.Parse(await ArchiveProviderTools.ListArchivePackageNamesAsync(session.Id, "/", offset: int.MaxValue));
        Assert.False(pastEnd.RootElement.GetProperty("data").GetProperty("hasMore").GetBoolean());
        using var unknown = JsonDocument.Parse(await ArchiveProviderTools.ListArchivePackageNamesAsync(session.Id, "/Game/absent"));
        Assert.False(unknown.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.Equal("FileNotFoundException", unknown.RootElement.GetProperty("exceptionType").GetString());
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveProviderService.ListNames(session.Id, "/", limit: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveProviderService.ListNames(session.Id, "/", limit: 1001));
    }

    [Fact]
    public async Task ArchiveAliasesResolveFilePathsAndRetainErrorsForBadInputs()
    {
        var session = OpenFixturePak();
        var mounted = session.Provider.Files.Keys.Single(p => p.EndsWith("First.uasset", StringComparison.OrdinalIgnoreCase));
        foreach (var path in new[] { mounted, FirstPackage, "\\game\\assets\\FIRST.uasset", "/Game/Assets/First.First",
            "/Game/Assets/First.First_C", "SoundClass'/Game/Assets/First.TestSoundClass'" })
        {
            using var result = JsonDocument.Parse(await ArchiveProviderTools.ResolveArchivePathAsync(session.Id, path));
            Assert.True(result.RootElement.GetProperty(SuccessProperty).GetBoolean());
            var data = result.RootElement.GetProperty("data");
            Assert.True(data.GetProperty(FoundProperty).GetBoolean());
            Assert.Equal(mounted, data.GetProperty("resolvedPath").GetString(), ignoreCase: true);
        }
        using var exports = JsonDocument.Parse(await ArchiveTools.ReadPackageExportsAsync(session.Id, FirstPackage, limit: 1));
        Assert.True(exports.RootElement.GetProperty(SuccessProperty).GetBoolean());
        using var notFound = JsonDocument.Parse(await ArchiveProviderTools.ResolveArchivePathAsync(session.Id, "/"));
        Assert.False(notFound.RootElement.GetProperty("data").GetProperty(FoundProperty).GetBoolean());
        Assert.Throws<ArgumentException>(() => ArchiveProviderService.ResolvePath(session.Id, "/Game/../outside"));
        Assert.Throws<FileNotFoundException>(() => ArchiveProviderService.ReadFileBytes(session.Id, "/Game/missing"));
        Assert.Throws<ArgumentException>(() => ArchiveProviderService.ListNames(session.Id, FirstPackage, query: "First"));
    }

    [Fact]
    public void VirtualContentFolderCanBeNestedBelowTheContentMount()
    {
        var session = OpenFixturePak(withSidecar: true);
        var directoryPage = JsonSerializer.SerializeToElement(ArchiveProviderService.ListNames(session.Id, "/Game/Content"));
        Assert.EndsWith("Content/Content/Nested.uasset", Assert.Single(directoryPage.GetProperty("packages").EnumerateArray()).GetString());
    }

    [Fact]
    public void PhysicalSidecarsDoNotAliasTheirPackageAndTrailingSlashSelectsDirectory()
    {
        var session = OpenFixturePak(withSidecar: true);
        foreach (var prefix in new[] { "Example/Content/Assets/First", FirstPackage })
        {
            var bytes = JsonSerializer.SerializeToElement(ArchiveProviderService.ReadFileBytes(session.Id, prefix + ".uexp"));
            Assert.Equal(new byte[] { 5, 6, 7 }, Convert.FromBase64String(bytes.GetProperty("base64").GetString()!));
            Assert.Throws<FileNotFoundException>(() => ArchiveProviderService.ReadFileBytes(session.Id, prefix + ".ubulk"));
            Assert.Throws<FileNotFoundException>(() => ArchiveProviderService.ReadFileBytes(session.Id, prefix + ".txt"));
            var folder = JsonSerializer.SerializeToElement(ArchiveProviderService.ListNames(session.Id, prefix + "/"));
            Assert.Equal("directory", folder.GetProperty("kind").GetString());
            Assert.Equal(1, folder.GetProperty(TotalCountProperty).GetInt32());
        }
    }

    [Fact]
    public void AmbiguousGameAliasesRequireAnExactMountedPath()
    {
        var input = Path.Combine(directory, "ambiguous");
        foreach (var project in new[] { "FirstProject", "SecondProject" })
        {
            var content = Path.Combine(input, project, ContentFolder);
            Directory.CreateDirectory(content);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", FixtureName), Path.Combine(content, "Shared.uasset"));
        }
        var pakDirectory = Path.Combine(directory, "ambiguous-pak");
        Directory.CreateDirectory(pakDirectory);
        ArchiveService.CreatePakFromDirectory(input, Path.Combine(pakDirectory, "test.pak"));
        var session = ArchiveService.Open(pakDirectory, FixtureProfile);
        sessions.Add(session.Id);
        Assert.Throws<InvalidOperationException>(() => ArchiveProviderService.ResolvePath(session.Id, "/Game/Shared"));
        var exact = session.Provider.Files.Keys.Single(path => path.StartsWith("FirstProject/", StringComparison.OrdinalIgnoreCase));
        using var resolved = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ResolvePath(session.Id, exact)));
        Assert.True(resolved.RootElement.GetProperty(FoundProperty).GetBoolean());
    }

    [Fact]
    public void ResolveAndReadFile_UseMountedPathAndBoundedPages()
    {
        var session = Open();
        var path = session.Provider.Files.Keys.Single(p => p.EndsWith("sample.bin", StringComparison.OrdinalIgnoreCase));
        using var resolved = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ResolvePath(session.Id, path)));
        Assert.True(resolved.RootElement.GetProperty(FoundProperty).GetBoolean());
        using var result = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ReadFileBytes(session.Id, path, 1, 2)));
        Assert.Equal(new byte[] { 1, 2 }, Convert.FromBase64String(result.RootElement.GetProperty("base64").GetString()!));
        Assert.True(result.RootElement.GetProperty("hasMore").GetBoolean());
        using var beyond = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ReadFileBytes(session.Id, path, int.MaxValue)));
        Assert.Equal(0, beyond.RootElement.GetProperty(CountProperty).GetInt32());
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveProviderService.ReadFileBytes(session.Id, path, length: 262145));
        Assert.Throws<FileNotFoundException>(() => ArchiveProviderService.ReadFileBytes(session.Id, "missing.bin"));
    }

    [Fact]
    public void PackageDetailsAndImports_ExposeBoundedMetadata()
    {
        var session = Open();
        var path = session.Provider.Files.Keys.Single(p => p.EndsWith(FixtureName, StringComparison.OrdinalIgnoreCase));
        using var details = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.GetPackageDetails(session.Id, path)));
        Assert.Equal("legacy", details.RootElement.GetProperty("format").GetString());
        using var imports = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ListImports(session.Id, path, limit: 1)));
        Assert.True(imports.RootElement.GetProperty(CountProperty).GetInt32() <= 1);
        Assert.Equal(details.RootElement.GetProperty("ImportMapLength").GetInt32(), imports.RootElement.GetProperty(TotalCountProperty).GetInt32());
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveProviderService.ListImports(session.Id, path, offset: -1));
        using var names = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.ListNames(session.Id, path, limit: 1)));
        Assert.Equal(1, names.RootElement.GetProperty(CountProperty).GetInt32());
        Assert.Equal(0, names.RootElement.GetProperty("names")[0].GetProperty("index").GetInt32());
        Assert.Equal(details.RootElement.GetProperty("nameCount").GetInt32(), names.RootElement.GetProperty(TotalCountProperty).GetInt32());
    }

    [Fact]
    public void Localization_ReturnsFallbackAndChecksSession()
    {
        var session = Open();
        using var result = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveProviderService.GetLocalization(session.Id, "missing", "key", "fallback")));
        Assert.False(result.RootElement.GetProperty(FoundProperty).GetBoolean());
        Assert.Equal("fallback", result.RootElement.GetProperty("value").GetString());
        Assert.Throws<ArgumentException>(() => ArchiveProviderService.LoadLocalization(session.Id, "../English"));
        Assert.Throws<ArgumentException>(() => ArchiveProviderService.LoadLocalization(session.Id, "0"));
        Assert.Throws<KeyNotFoundException>(() => ArchiveProviderService.GetLocalization("missing", "namespace", "key"));
    }

    private MCP_UAsset_Toolkit.Source.Models.ArchiveSession Open()
    {
        var session = ArchiveService.Open(directory, FixtureProfile);
        sessions.Add(session.Id);
        return session;
    }

    private MCP_UAsset_Toolkit.Source.Models.ArchiveSession OpenFixturePak(bool withSidecar = false)
    {
        var input = Path.Combine(directory, "pak-input");
        var content = Path.Combine(input, ProjectFolder, ContentFolder, "Assets");
        Directory.CreateDirectory(content);
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", FixtureName);
        File.Copy(fixture, Path.Combine(content, "First.uasset"));
        if (withSidecar)
        {
            File.WriteAllBytes(Path.Combine(content, "First.uexp"), [5, 6, 7]);
            Directory.CreateDirectory(Path.Combine(content, "First"));
            File.Copy(fixture, Path.Combine(content, "First", "Child.uasset"));
            var nested = Directory.CreateDirectory(Path.Combine(input, ProjectFolder, ContentFolder, ContentFolder));
            File.Copy(fixture, Path.Combine(nested.FullName, "Nested.uasset"));
        }
        File.Copy(fixture, Path.Combine(content, "Second.umap"));
        Directory.CreateDirectory(Path.Combine(input, ProjectFolder, ContentFolder, "NoPackages"));
        File.WriteAllText(Path.Combine(input, ProjectFolder, ContentFolder, "NoPackages", "readme.txt"), "not a package");
        var output = Path.Combine(directory, "pak-output");
        Directory.CreateDirectory(output);
        ArchiveService.CreatePakFromDirectory(input, Path.Combine(output, "test.pak"));
        var session = ArchiveService.Open(output, FixtureProfile);
        sessions.Add(session.Id);
        return session;
    }

    public void Dispose()
    {
        foreach (var session in sessions) ArchiveService.Close(session);
        Directory.Delete(directory, recursive: true);
    }
}
