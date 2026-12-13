using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.UnrealTypes;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

[Collection("Asset sessions")]
public sealed class AssetDataPagingTests : IDisposable
{
    private const string SuccessProperty = "success";
    private const string ClassIndexProperty = "classIndex";

    private readonly string path = Path.Combine(Path.GetTempPath(), $"asset-data-{Guid.NewGuid():N}.uasset");
    private readonly UAsset asset = new() { Imports = [], Exports = [] };

    public AssetDataPagingTests()
    {
        asset.Imports.Add(new Import
        {
            ObjectName = FName.DefineDummy(asset, "ImportedClass"),
            ClassName = FName.DefineDummy(asset, "Class"),
            ClassPackage = FName.DefineDummy(asset, "/Script/CoreUObject"),
            OuterIndex = new FPackageIndex(0)
        });
        foreach (var (name, index) in new[]
        {
            ("LocalClass", 0), ("Imported", -1), ("Local", 1),
            ("InvalidImport", -99), ("InvalidExport", 99), ("MinimumIndex", int.MinValue)
        })
        {
            asset.Exports.Add(new RawExport
            {
                ObjectName = FName.DefineDummy(asset, name),
                ClassIndex = new FPackageIndex(index),
                OuterIndex = new FPackageIndex(0),
                SuperIndex = new FPackageIndex(0),
                TemplateIndex = new FPackageIndex(0)
            });
        }
        asset.ClearNameIndexList();
        asset.AddNameReference(new FString("FirstName"));
        asset.AddNameReference(new FString("SecondName"));
        asset.AddNameReference(new FString("ThirdName"));
        AssetSessionService.RegisterSession(path, asset);
    }

    [Fact]
    public async Task ExportToolsResolveSignedClassIndicesAndKeepMalformedEntriesVisible()
    {
        using var list = JsonDocument.Parse(await AssetDataTools.ListExportsAsync(path));
        Assert.True(list.RootElement.GetProperty(SuccessProperty).GetBoolean());
        var exports = list.RootElement.GetProperty("data").GetProperty("exports");
        var expected = new[] { "Class", "ImportedClass", "LocalClass", "Unresolved", "Unresolved", "Unresolved" };
        Assert.Equal(expected.Length, exports.GetArrayLength());
        for (var index = 0; index < expected.Length; index++)
        {
            Assert.Equal(expected[index], exports[index].GetProperty("className").GetString());
            using var detail = JsonDocument.Parse(await AssetDataTools.GetExportDataAsync(path, index + 1));
            Assert.True(detail.RootElement.GetProperty(SuccessProperty).GetBoolean());
            var data = detail.RootElement.GetProperty("data");
            Assert.Equal(expected[index], data.GetProperty("className").GetString());
            Assert.Equal(exports[index].GetProperty(ClassIndexProperty).GetInt32(), data.GetProperty(ClassIndexProperty).GetInt32());
        }
        Assert.Equal(int.MinValue, exports[5].GetProperty(ClassIndexProperty).GetInt32());
        using var search = JsonDocument.Parse(await AssetDataTools.SearchExportsAsync(path, "localclass"));
        var matches = search.RootElement.GetProperty("data").GetProperty("matches");
        Assert.Equal(2, matches.GetArrayLength());
        Assert.Equal(3, matches[1].GetProperty("index").GetInt32());
        Assert.Equal(1, matches[1].GetProperty(ClassIndexProperty).GetInt32());
        asset.Exports[0].ClassIndex = null!;
        using var missing = JsonDocument.Parse(await AssetDataTools.GetExportDataAsync(path, 1));
        Assert.True(missing.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.Equal(0, missing.RootElement.GetProperty("data").GetProperty(ClassIndexProperty).GetInt32());
        Assert.Equal("Class", missing.RootElement.GetProperty("data").GetProperty("className").GetString());
    }

    [Fact]
    public async Task EmptyQueryPagesAllThreeCollectionsAndExtremeOffsetsStayEmpty()
    {
        foreach (var (firstResponse, endResponse) in new[]
        {
            (await AssetDataTools.SearchExportsAsync(path, "", limit: 1), await AssetDataTools.SearchExportsAsync(path, "", offset: int.MaxValue)),
            (await AssetDataTools.SearchImportsAsync(path, "", limit: 1), await AssetDataTools.SearchImportsAsync(path, "", offset: int.MaxValue)),
            (await AssetDataTools.SearchNameMapAsync(path, "", limit: 1), await AssetDataTools.SearchNameMapAsync(path, "", offset: int.MaxValue))
        })
        {
            using var first = JsonDocument.Parse(firstResponse);
            using var end = JsonDocument.Parse(endResponse);
            Assert.True(first.RootElement.GetProperty(SuccessProperty).GetBoolean());
            var data = first.RootElement.GetProperty("data");
            Assert.Equal(1, data.GetProperty("count").GetInt32());
            Assert.Equal(1, data.GetProperty("matches").GetArrayLength());
            Assert.Equal(data.GetProperty("totalCount").GetInt32() > 1, data.GetProperty("hasMore").GetBoolean());
            Assert.True(end.RootElement.GetProperty(SuccessProperty).GetBoolean());
            Assert.Equal(0, end.RootElement.GetProperty("data").GetProperty("count").GetInt32());
            Assert.False(end.RootElement.GetProperty("data").GetProperty("hasMore").GetBoolean());
        }
    }

    [Fact]
    public async Task SearchReturnsRegexAndValidationErrorsAsStructuredResults()
    {
        using var regex = JsonDocument.Parse(await AssetDataTools.SearchExportsAsync(path, "^invalid", useRegex: true, offset: 1, limit: 1));
        var data = regex.RootElement.GetProperty("data");
        Assert.Equal(2, data.GetProperty("totalCount").GetInt32());
        Assert.Equal("InvalidExport", data.GetProperty("matches")[0].GetProperty("objectName").GetString());
        Assert.False(data.GetProperty("hasMore").GetBoolean());
        using var invalidRegex = JsonDocument.Parse(await AssetDataTools.SearchNameMapAsync(path, "[", useRegex: true));
        Assert.False(invalidRegex.RootElement.GetProperty(SuccessProperty).GetBoolean());
        using var invalidLimit = JsonDocument.Parse(await AssetDataTools.SearchImportsAsync(path, "", limit: 0));
        Assert.False(invalidLimit.RootElement.GetProperty(SuccessProperty).GetBoolean());
        using var invalidOffset = JsonDocument.Parse(await AssetDataTools.SearchExportsAsync(path, "", offset: -1));
        Assert.False(invalidOffset.RootElement.GetProperty(SuccessProperty).GetBoolean());
    }

    public void Dispose() => AssetSessionService.CloseSession(path, discardChanges: true);
}
