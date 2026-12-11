using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.Kismet.Bytecode;
using UAssetAPI.Kismet.Bytecode.Expressions;
using UAssetAPI.UnrealTypes;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

[Collection("Asset sessions")]
public class AssetAnalysisTests
{
    [Fact]
    public void PackageVersionsInspectRealFixtureWithoutChangingIt()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "TestSoundClass.uasset");
        var asset = new UAsset(path, EngineVersion.VER_UE4_27);
        var before = asset.SerializeJson();
        using var result = JsonDocument.Parse(JsonSerializer.Serialize(AssetAnalysisService.GetVersions(asset)));
        Assert.NotEmpty(result.RootElement.GetProperty("estimatedEngineVersion").GetString()!);
        Assert.Equal(before, asset.SerializeJson());
    }

    [Fact]
    public void ScriptInspectionReturnsConstantsAndPagesWithoutMutation()
    {
        var script = new StructExport { ScriptBytecode = [new EX_Return { ReturnExpression = new EX_IntConst { Value = 42 } }, new EX_IntConst { Value = 7 }] };
        var asset = new UAsset { Exports = [script] };
        using var result = JsonDocument.Parse(JsonSerializer.Serialize(AssetAnalysisService.GetScript(asset, 1, 0, 1)));
        Assert.True(result.RootElement.GetProperty("hasMore").GetBoolean());
        Assert.Equal(42, result.RootElement.GetProperty("expressions")[0].GetProperty("native").GetProperty("ReturnExpression").GetProperty("Value").GetInt32());
        Assert.Equal(2, script.ScriptBytecode.Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetAnalysisService.GetScript(asset, 1, 0, 101));
    }

    [Fact]
    public void ClassAncestryStopsAtCyclesAndDefaultsRejectNumericVersions()
    {
        var asset = new UAsset { Exports = [new StructExport { SuperStruct = new FPackageIndex(1) }] };
        using var result = JsonDocument.Parse(JsonSerializer.Serialize(AssetAnalysisService.GetClassMetadata(asset, 1)));
        Assert.Equal("cycle", result.RootElement.GetProperty("ancestryStopped").GetString());
        Assert.Throws<ArgumentException>(() => AssetAnalysisService.GetDefaultVersions("auto", 0, 10, null));
        using var defaults = JsonDocument.Parse(JsonSerializer.Serialize(AssetAnalysisService.GetDefaultVersions("4.27", 0, 2, null)));
        Assert.True(defaults.RootElement.GetProperty("total").GetInt32() > 0);
        Assert.Equal(2, defaults.RootElement.GetProperty("versions").GetArrayLength());
        using var named = JsonDocument.Parse(JsonSerializer.Serialize(AssetAnalysisService.GetDefaultVersions("VER_UE4_27", 0, 2, null)));
        Assert.Equal(defaults.RootElement.GetRawText(), named.RootElement.GetRawText());
    }
}
