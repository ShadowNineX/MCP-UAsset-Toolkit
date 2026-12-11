using System.Text.Json.Nodes;
using MCP_UAsset_Toolkit.Source.Services;
using UAssetAPI;
using UAssetAPI.UnrealTypes;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

[Collection("Asset sessions")]
public sealed class AssetDocumentQueryTests
{
    [Fact]
    public void SearchEscapesPointersAndBoundsPagesAndValues()
    {
        var node = new JsonObject { ["a/b~c"] = new string('x', 300), ["other"] = 42 };
        var result = AssetDocumentQueryService.SearchDocument(node, "", limit: 1);
        var first = Assert.Single(result.Entries);
        Assert.Equal("/a~1b~0c", first.Pointer);
        Assert.True(first.LeftTruncated);
        Assert.Equal(256, first.LeftValue!.Length);
        Assert.Equal(2, result.TotalCount);
        Assert.True(result.HasMore);
        Assert.Equal("/other", Assert.Single(AssetDocumentQueryService.SearchDocument(node, offset: 1, limit: 1).Entries).Pointer);
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetDocumentQueryService.SearchDocument(node, limit: 1001));
    }

    [Fact]
    public void CompareDistinguishesMissingFromNullAndSupportsEscapedKeys()
    {
        var left = JsonNode.Parse("{\"a/b\":null,\"same\":1}");
        var right = JsonNode.Parse("{\"same\":1,\"new~key\":null}");
        var page = AssetDocumentQueryService.CompareDocuments(left, right, limit: 1);
        Assert.Equal(2, page.TotalCount);
        Assert.True(page.HasMore);
        var first = Assert.Single(page.Entries);
        Assert.Equal("/a~1b", first.Pointer);
        Assert.True(first.LeftExists);
        Assert.Equal("null", first.LeftValue);
        Assert.False(first.RightExists);
        var second = Assert.Single(AssetDocumentQueryService.CompareDocuments(left, right, offset: 1).Entries);
        Assert.Equal("/new~0key", second.Pointer);
        Assert.False(second.LeftExists);
        Assert.True(second.RightExists);
        Assert.Equal("null", second.RightValue);
    }

    [Fact]
    public void QueriesUseLiveSessionAndNeverChangeDirtyStateEvenOnError()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "TestSoundClass.uasset");
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".uasset");
        var asset = new UAsset(fixture, EngineVersion.VER_UE4_27);
        var session = AssetSessionService.RegisterSession(path, asset, EngineVersion.VER_UE4_27);
        try
        {
            asset.FolderName = new FString("LiveSessionValue");
            var search = AssetDocumentQueryService.Search(path, "LiveSessionValue");
            Assert.Contains(search.Entries, item => item.Pointer == "/FolderName");
            Assert.Empty(AssetDocumentQueryService.Compare(path, path).Entries);
            Assert.ThrowsAny<Exception>(() => AssetDocumentQueryService.Search(path, pointer: "/invalid~2"));
            Assert.Same(asset, session.Asset);
            Assert.Equal("LiveSessionValue", asset.FolderName.Value);
            Assert.False(session.IsDirty);
        }
        finally { AssetSessionService.CloseSession(path, discardChanges: true); }
    }
}
