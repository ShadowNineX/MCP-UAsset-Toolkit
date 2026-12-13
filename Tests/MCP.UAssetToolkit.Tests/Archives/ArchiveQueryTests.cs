using System.Text.Json;
using System.Text.Json.Nodes;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

[Collection("Asset sessions")]
public sealed class ArchiveQueryTests : IDisposable
{
    private const string SoundClassName = "TestSoundClass";
    private const string SuccessProperty = "success";
    private const string HasMoreProperty = "hasMore";
    private const string PointerProperty = "pointer";
    private const string CountProperty = "count";
    private const string TruncatedProperty = "truncated";
    private const string MatchesProperty = "matches";

    private const string ObjectsProperty = "objects";
    private const string ReadShaderMapsProperty = "readShaderMaps";
    private const string ReadScriptDataProperty = "readScriptData";
    private const string ReadNaniteDataProperty = "readNaniteData";
    private const string SkipReferencedTexturesProperty = "skipReferencedTextures";
    private readonly string directory = Path.Combine(Path.GetTempPath(), "UAssetToolkitArchiveQueryTests", Guid.NewGuid().ToString("N"));
    private readonly List<string> sessions = [];

    [Fact]
    public async Task SearchArchiveObjectFindsPointersAndReadsSelectedValue()
    {
        var session = Open();
        var path = PackagePath(session.Id);
        using var search = JsonDocument.Parse(await ArchiveQueryTools.SearchArchiveObjectAsync(session.Id, path, SoundClassName, "testsoundclass", limit: 1));
        Assert.True(search.RootElement.GetProperty(SuccessProperty).GetBoolean(), search.RootElement.ToString());
        var first = search.RootElement.GetProperty("data");
        Assert.True(first.GetProperty("totalCount").GetInt32() >= 2);
        Assert.True(first.GetProperty(HasMoreProperty).GetBoolean());
        Assert.Equal(1, first.GetProperty("nextOffset").GetInt32());
        Assert.Equal("/Name", first.GetProperty(MatchesProperty)[0].GetProperty(PointerProperty).GetString());
        Assert.Equal("\"TestSoundClass\"", first.GetProperty(MatchesProperty)[0].GetProperty("value").GetString());

        using var focused = JsonDocument.Parse(await ArchiveQueryTools.ReadArchiveObjectAsync(session.Id, path, SoundClassName, pointer: "/Name"));
        Assert.True(focused.RootElement.GetProperty(SuccessProperty).GetBoolean(), focused.RootElement.ToString());
        Assert.Equal("\"TestSoundClass\"", focused.RootElement.GetProperty("data").GetProperty("json").GetString());
        using var next = JsonDocument.Parse(await ArchiveQueryTools.SearchArchiveObjectAsync(session.Id, path, SoundClassName, "testsoundclass", offset: 1, limit: 1));
        Assert.Equal(1, next.RootElement.GetProperty("data").GetProperty(CountProperty).GetInt32());
        Assert.NotEqual(first.GetProperty(MatchesProperty)[0].GetProperty(PointerProperty).GetString(), next.RootElement.GetProperty("data").GetProperty(MatchesProperty)[0].GetProperty(PointerProperty).GetString());
        using var missing = JsonDocument.Parse(await ArchiveQueryTools.SearchArchiveObjectAsync(session.Id, path, SoundClassName, "not-a-real-value"));
        Assert.Equal(0, missing.RootElement.GetProperty("data").GetProperty(CountProperty).GetInt32());
    }

    [Fact]
    public async Task ArchiveObjectSearchAndPointerReadValidateInputsAndCaps()
    {
        var session = Open();
        var path = PackagePath(session.Id);
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveQueryService.SearchObject(session.Id, path, SoundClassName, "x", offset: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveQueryService.SearchObject(session.Id, path, SoundClassName, "x", limit: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveQueryService.SearchObject(session.Id, path, SoundClassName, "x", limit: 1001));
        Assert.Throws<ArgumentException>(() => ArchiveQueryService.SearchObject(session.Id, path, SoundClassName, new string('x', 257)));
        using var badPointer = JsonDocument.Parse(await ArchiveQueryTools.ReadArchiveObjectAsync(session.Id, path, SoundClassName, pointer: "/Name~2"));
        Assert.False(badPointer.RootElement.GetProperty(SuccessProperty).GetBoolean());
        using var missingPointer = JsonDocument.Parse(await ArchiveQueryTools.ReadArchiveObjectAsync(session.Id, path, SoundClassName, pointer: "/does-not-exist"));
        Assert.False(missingPointer.RootElement.GetProperty(SuccessProperty).GetBoolean());
        using var small = JsonDocument.Parse(await ArchiveQueryTools.ReadArchiveObjectAsync(session.Id, path, SoundClassName, maxJsonCharacters: 3, pointer: "/Name"));
        Assert.True(small.RootElement.GetProperty("data").GetProperty("continuationBlocked").GetBoolean());
        Assert.False(small.RootElement.GetProperty("data").TryGetProperty("json", out _));
    }

    [Fact]
    public void SharedJsonSearchMatchesUnicodeValuesBeforeSerializingPreviews()
    {
        var root = JsonNode.Parse("""{"message":"Välkommen 世界"}""");
        var result = AssetDocumentQueryService.SearchDocument(root, "ÄLKOMMEN 世");
        Assert.Equal("/message", Assert.Single(result.Entries).Pointer);
    }

    [Fact]
    public void SharedJsonSearchEscapesPointersThatCanBeResolved()
    {
        var root = JsonNode.Parse("""{"A/B":{"~":["found"]}}""")!;
        var page = AssetDocumentQueryService.SearchDocument(root, "found", limit: 1);
        var match = Assert.Single(page.Entries);
        Assert.Equal("/A~1B/~0/0", match.Pointer);
        var value = AssetDocumentService.Resolve(root, AssetDocumentService.ParsePointer(match.Pointer), match.Pointer);
        Assert.Equal("found", value!.GetValue<string>());
    }

    public ArchiveQueryTests()
    {
        Directory.CreateDirectory(directory);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "TestSoundClass.uasset"), Path.Combine(directory, "TestSoundClass.uasset"));
    }

    [Fact]
    public void ReadObject_UsesExactNamedObjectAndRejectsMissingNames()
    {
        var session = Open();
        var virtualPath = PackagePath(session.Id);
        using var list = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.ListObjects(session.Id, virtualPath)));
        var objectName = list.RootElement.GetProperty(ObjectsProperty)[0].GetProperty("name").GetString()!;

        var read = ArchiveQueryService.ReadObject(session.Id, virtualPath, objectName);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(read));
        Assert.Equal(objectName, json.RootElement.GetProperty("objectName").GetString());
        Assert.Equal(objectName, json.RootElement.GetProperty("name").GetString());
        Assert.True(json.RootElement.GetProperty("found").GetBoolean());
        Assert.False(json.RootElement.GetProperty(TruncatedProperty).GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("json").GetString()));

        Assert.Throws<KeyNotFoundException>(() => ArchiveQueryService.ReadObject(session.Id, virtualPath, "DefinitelyMissingObject"));
    }

    [Fact]
    public async Task ReadPackageExports_UsesFreshPagesAndExposesSkipForOversizedExport()
    {
        var session = Open();
        var path = PackagePath(session.Id);
        using var all = JsonDocument.Parse(await ArchiveTools.ReadPackageExportsAsync(session.Id, path, limit: 10));
        var data = all.RootElement.GetProperty("data");
        var exports = data.GetProperty("exports").EnumerateArray().ToArray();
        Assert.True(exports.Length >= 2);
        var firstLength = exports[0].GetProperty("json").GetString()!.Length;
        var secondLength = exports[1].GetProperty("json").GetString()!.Length;
        var budget = Math.Max(firstLength, secondLength);
        using var first = JsonDocument.Parse(await ArchiveTools.ReadPackageExportsAsync(session.Id, path, limit: 10, maxJsonCharacters: budget));
        var page = first.RootElement.GetProperty("data");
        Assert.Equal(1, page.GetProperty(CountProperty).GetInt32());
        Assert.True(page.GetProperty(TruncatedProperty).GetBoolean());
        Assert.False(page.GetProperty("continuationBlocked").GetBoolean());
        Assert.True(page.GetProperty(HasMoreProperty).GetBoolean());
        Assert.Equal(1, page.GetProperty("nextOffset").GetInt32());
        Assert.Equal(JsonValueKind.Null, page.GetProperty("oversizedExport").ValueKind);
        using var next = JsonDocument.Parse(await ArchiveTools.ReadPackageExportsAsync(session.Id, path, offset: 1, limit: 1, maxJsonCharacters: budget));
        Assert.Equal(exports[1].GetProperty("name").GetString(), next.RootElement.GetProperty("data").GetProperty("exports")[0].GetProperty("name").GetString());
        using var blocked = JsonDocument.Parse(await ArchiveTools.ReadPackageExportsAsync(session.Id, path, limit: 1, maxJsonCharacters: 1));
        var skipped = blocked.RootElement.GetProperty("data");
        Assert.True(skipped.GetProperty("continuationBlocked").GetBoolean());
        Assert.Equal(0, skipped.GetProperty(CountProperty).GetInt32());
        Assert.True(skipped.GetProperty(HasMoreProperty).GetBoolean());
        Assert.Equal(1, skipped.GetProperty("nextOffset").GetInt32());
        Assert.Equal(0, skipped.GetProperty("oversizedExport").GetProperty("index").GetInt32());
        using var beyond = JsonDocument.Parse(await ArchiveTools.ReadPackageExportsAsync(session.Id, path, offset: int.MaxValue));
        Assert.False(beyond.RootElement.GetProperty("data").GetProperty(HasMoreProperty).GetBoolean());
    }

    [Fact]
    public void ListObjects_PaginatesAndEnforcesCaps()
    {
        var session = Open();
        var virtualPath = PackagePath(session.Id);
        using var firstPage = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.ListObjects(session.Id, virtualPath, offset: 0, limit: 1)));

        Assert.Equal(1, firstPage.RootElement.GetProperty(CountProperty).GetInt32());
        Assert.Equal(1, firstPage.RootElement.GetProperty(ObjectsProperty).GetArrayLength());
        Assert.True(firstPage.RootElement.GetProperty("totalCount").GetInt32() >= 1);
        Assert.True(firstPage.RootElement.GetProperty(ObjectsProperty)[0].TryGetProperty("name", out _));
        Assert.True(firstPage.RootElement.GetProperty(ObjectsProperty)[0].TryGetProperty("className", out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveQueryService.ListObjects(session.Id, virtualPath, limit: 1001));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveQueryService.ListObjects(session.Id, virtualPath, limit: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveQueryService.ListObjects(session.Id, virtualPath, offset: -1));

        var objectName = firstPage.RootElement.GetProperty(ObjectsProperty)[0].GetProperty("name").GetString()!;
        using var bounded = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.ReadObject(session.Id, virtualPath, objectName, maxJsonCharacters: 1)));
        Assert.True(bounded.RootElement.GetProperty(TruncatedProperty).GetBoolean());
        Assert.False(bounded.RootElement.TryGetProperty("json", out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveQueryService.ReadObject(session.Id, virtualPath, objectName, maxJsonCharacters: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArchiveQueryService.ReadObject(session.Id, virtualPath, objectName, maxJsonCharacters: 10_000_001));
        using var maximum = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.ReadObject(session.Id, virtualPath, objectName, maxJsonCharacters: 10_000_000)));
        Assert.False(maximum.RootElement.GetProperty(TruncatedProperty).GetBoolean());
        Assert.Equal(10_000_000, maximum.RootElement.GetProperty("maxJsonCharacters").GetInt32());
    }

    [Fact]
    public void FileInfo_ReturnsMetadataAndPackageQueriesRejectArbitraryFiles()
    {
        var arbitraryPath = Path.Combine(directory, "Payload.bin");
        File.WriteAllBytes(arbitraryPath, [1, 2, 3]);
        var session = Open();
        var virtualPath = session.Provider.Files.Keys.Single(path => path.EndsWith("Payload.bin", StringComparison.OrdinalIgnoreCase));

        using var info = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.GetFileInfo(session.Id, virtualPath)));
        Assert.Equal(virtualPath, info.RootElement.GetProperty("virtualPath").GetString());
        Assert.Equal(3, info.RootElement.GetProperty("size").GetInt64());
        Assert.Equal("bin", info.RootElement.GetProperty("extension").GetString());
        Assert.False(info.RootElement.GetProperty("isPackage").GetBoolean());
        Assert.True(info.RootElement.TryGetProperty("compressionMethod", out _));
        var container = info.RootElement.GetProperty("container");
        Assert.True(container.ValueKind is JsonValueKind.Null or JsonValueKind.Object);
        if (container.ValueKind == JsonValueKind.Object) Assert.True(container.TryGetProperty("path", out _));

        Assert.Throws<InvalidOperationException>(() => ArchiveQueryService.ListObjects(session.Id, virtualPath));
        Assert.Throws<InvalidOperationException>(() => ArchiveQueryService.ReadObject(session.Id, virtualPath, "Anything"));
    }

    [Fact]
    public void ReadOptions_PreserveUnsetDefaultsAndDoNotLeakAcrossSessions()
    {
        var first = Open();
        var second = Open();
        using var before = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.GetReadOptions(first.Id)));
        var originalShaderMaps = before.RootElement.GetProperty(ReadShaderMapsProperty).GetBoolean();
        using var secondDefaults = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.GetReadOptions(second.Id)));

        ArchiveQueryService.ConfigureReadOptions(first.Id, readShaderMaps: !originalShaderMaps);
        using var configured = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.GetReadOptions(first.Id)));
        Assert.Equal(!originalShaderMaps, configured.RootElement.GetProperty(ReadShaderMapsProperty).GetBoolean());
        Assert.Equal(before.RootElement.GetProperty(ReadScriptDataProperty).GetBoolean(), configured.RootElement.GetProperty(ReadScriptDataProperty).GetBoolean());
        using var secondCurrent = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.GetReadOptions(second.Id)));
        Assert.Equal(secondDefaults.RootElement.GetProperty(ReadShaderMapsProperty).GetBoolean(), secondCurrent.RootElement.GetProperty(ReadShaderMapsProperty).GetBoolean());
        Assert.Equal(secondDefaults.RootElement.GetProperty(ReadScriptDataProperty).GetBoolean(), secondCurrent.RootElement.GetProperty(ReadScriptDataProperty).GetBoolean());
        Assert.Equal(secondDefaults.RootElement.GetProperty(ReadNaniteDataProperty).GetBoolean(), secondCurrent.RootElement.GetProperty(ReadNaniteDataProperty).GetBoolean());
        Assert.Equal(secondDefaults.RootElement.GetProperty(SkipReferencedTexturesProperty).GetBoolean(), secondCurrent.RootElement.GetProperty(SkipReferencedTexturesProperty).GetBoolean());
        Assert.Equal(secondDefaults.RootElement.GetProperty("useLazyPackageSerialization").GetBoolean(), secondCurrent.RootElement.GetProperty("useLazyPackageSerialization").GetBoolean());

        ArchiveQueryService.ConfigureReadOptions(first.Id);
        using var unchanged = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.GetReadOptions(first.Id)));
        Assert.Equal(!originalShaderMaps, unchanged.RootElement.GetProperty(ReadShaderMapsProperty).GetBoolean());
        Assert.Throws<KeyNotFoundException>(() => ArchiveQueryService.GetReadOptions("missing"));
    }

    [Fact]
    public void ConfigureReadOptions_ExposesNullableBooleanInputs()
    {
        var parameters = typeof(ArchiveQueryTools)
            .GetMethod(nameof(ArchiveQueryTools.ConfigureArchiveReadOptionsAsync))!
            .GetParameters();

        Assert.Equal(typeof(string), parameters[0].ParameterType);
        Assert.All(parameters.Skip(1), parameter => Assert.Equal(typeof(bool?), parameter.ParameterType));
    }

    [Theory]
    [InlineData(ReadScriptDataProperty)]
    [InlineData(ReadNaniteDataProperty)]
    [InlineData(SkipReferencedTexturesProperty)]
    [InlineData("useLazyPackageSerialization")]
    public void EachAdditionalReadOptionChangesOnlyItsSelectedProvider(string property)
    {
        var first = Open();
        var second = Open();
        using var before = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.GetReadOptions(first.Id)));
        using var secondBefore = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.GetReadOptions(second.Id)));
        var value = !before.RootElement.GetProperty(property).GetBoolean();
        _ = property switch
        {
            ReadScriptDataProperty => ArchiveQueryService.ConfigureReadOptions(first.Id, readScriptData: value),
            ReadNaniteDataProperty => ArchiveQueryService.ConfigureReadOptions(first.Id, readNaniteData: value),
            SkipReferencedTexturesProperty => ArchiveQueryService.ConfigureReadOptions(first.Id, skipReferencedTextures: value),
            _ => ArchiveQueryService.ConfigureReadOptions(first.Id, useLazyPackageSerialization: value)
        };
        using var after = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.GetReadOptions(first.Id)));
        using var secondAfter = JsonDocument.Parse(JsonSerializer.Serialize(ArchiveQueryService.GetReadOptions(second.Id)));
        foreach (var option in new[] { ReadScriptDataProperty, ReadShaderMapsProperty, ReadNaniteDataProperty, SkipReferencedTexturesProperty, "useLazyPackageSerialization" })
        {
            Assert.Equal(option == property ? value : before.RootElement.GetProperty(option).GetBoolean(), after.RootElement.GetProperty(option).GetBoolean());
            Assert.Equal(secondBefore.RootElement.GetProperty(option).GetBoolean(), secondAfter.RootElement.GetProperty(option).GetBoolean());
        }
    }

    private MCP_UAsset_Toolkit.Source.Models.ArchiveSession Open()
    {
        var session = ArchiveService.Open(directory, "GAME_UE4_27");
        sessions.Add(session.Id);
        return session;
    }

    private static string PackagePath(string sessionId) => ArchiveService.Get(sessionId).Provider.Files.Keys.Single(path => path.EndsWith("TestSoundClass.uasset", StringComparison.OrdinalIgnoreCase));

    public void Dispose()
    {
        foreach (var id in sessions) ArchiveService.Close(id);
        Directory.Delete(directory, recursive: true);
    }
}
