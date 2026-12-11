using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

[Collection("Asset sessions")]
public sealed class AssetPropertyTests
{
    private const string Success = "success";
    private static string FixturePath => Path.Combine(AppContext.BaseDirectory, "Fixtures", "TestSoundClass.uasset");

    [Fact]
    public async Task WritesAcceptTypeSpellingsAndObjectIndexFormsAndRejectWithoutMutation()
    {
        var asset = new UAsset(FixturePath, EngineVersion.VER_UE4_27);
        var index = asset.Exports.FindIndex(export => export is NormalExport) + 1;
        Assert.True(index > 0);
        var session = AssetSessionService.RegisterSession(FixturePath, asset, EngineVersion.VER_UE4_27);
        try
        {
            var before = asset.GetNameMapIndexList().Select(value => value.ToString()).ToArray();
            using var invalid = JsonDocument.Parse(await AssetPropertyTools.SetExportPropertyAsync(FixturePath, index, "NewInvalidName", "IntProperty", "\"bad\""));
            Assert.False(invalid.RootElement.GetProperty(Success).GetBoolean());
            Assert.Equal(before, asset.GetNameMapIndexList().Select(value => value.ToString()).ToArray());
            Assert.False(session.IsDirty);
            foreach (var spelling in new[] { "Int", "IntProperty", "IntPropertyData" })
            {
                using var result = JsonDocument.Parse(await AssetPropertyTools.SetExportPropertyAsync(FixturePath, index, "ToolkitInt", spelling, "42"));
                Assert.True(result.RootElement.GetProperty(Success).GetBoolean());
            }
            foreach (var value in new[] { "-1", "{\"index\":-1}" })
            {
                using var result = JsonDocument.Parse(await AssetPropertyTools.SetExportPropertyAsync(FixturePath, index, "ToolkitObject", "ObjectProperty", value));
                Assert.True(result.RootElement.GetProperty(Success).GetBoolean());
                Assert.Equal(-1, result.RootElement.GetProperty("data").GetProperty("newValue").GetProperty("index").GetInt32());
            }
            Assert.True(session.IsDirty);
        }
        finally { AssetSessionService.CloseSession(FixturePath, discardChanges: true); }
    }

    [Fact]
    public async Task ExistingEnumByteAndTextMetadataSurvivesUpdates()
    {
        var asset = new UAsset(FixturePath, EngineVersion.VER_UE4_27);
        var index = asset.Exports.FindIndex(export => export is NormalExport) + 1;
        var export = (NormalExport)asset.Exports[index - 1];
        export.Data ??= [];
        var enumType = FName.FromString(asset, "EToolkitTest");
        export.Data.Add(new EnumPropertyData(FName.FromString(asset, "ToolkitEnum")) { EnumType = enumType, Value = FName.FromString(asset, "Old") });
        export.Data.Add(new BytePropertyData(FName.FromString(asset, "ToolkitByte")) { EnumType = enumType, ByteType = BytePropertyType.FName, EnumValue = FName.FromString(asset, "Old") });
        export.Data.Add(new TextPropertyData(FName.FromString(asset, "ToolkitText")) { HistoryType = TextHistoryType.Base, Namespace = FString.FromString("Namespace"), CultureInvariantString = FString.FromString("Old") });
        AssetSessionService.RegisterSession(FixturePath, asset, EngineVersion.VER_UE4_27);
        try
        {
            foreach (var (name, type) in new[] { ("ToolkitEnum", "Enum"), ("ToolkitByte", "ByteProperty"), ("ToolkitText", "TextPropertyData") })
            {
                using var result = JsonDocument.Parse(await AssetPropertyTools.SetExportPropertyAsync(FixturePath, index, name, type, "\"New\""));
                Assert.True(result.RootElement.GetProperty(Success).GetBoolean());
            }
            var enumeration = Assert.IsType<EnumPropertyData>(export.Data.Single(p => p.Name.ToString() == "ToolkitEnum"));
            Assert.Equal("EToolkitTest", enumeration.EnumType.ToString());
            Assert.Equal("New", enumeration.Value.ToString());
            var byteProperty = Assert.IsType<BytePropertyData>(export.Data.Single(p => p.Name.ToString() == "ToolkitByte"));
            Assert.Equal(BytePropertyType.FName, byteProperty.ByteType);
            Assert.Equal("EToolkitTest", byteProperty.EnumType.ToString());
            var text = Assert.IsType<TextPropertyData>(export.Data.Single(p => p.Name.ToString() == "ToolkitText"));
            Assert.Equal("Namespace", text.Namespace.ToString());
            Assert.Equal("New", text.CultureInvariantString.ToString());
        }
        finally { AssetSessionService.CloseSession(FixturePath, discardChanges: true); }
    }
}
