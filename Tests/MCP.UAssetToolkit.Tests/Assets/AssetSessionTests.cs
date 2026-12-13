using MCP_UAsset_Toolkit.Source.Models;
using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.UnrealTypes;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

[CollectionDefinition("Asset sessions", DisableParallelization = true)]
public class AssetSessionCollection;

[Collection("Asset sessions")]
public sealed class AssetSessionTests : IDisposable
{
    private const string SuccessProperty = "success";
    private readonly string directory = Path.Combine(Path.GetTempPath(), "UAssetToolkitTests", Guid.NewGuid().ToString("N"));
    private string AssetPath => Path.Combine(directory, "TestSoundClass.uasset");

    public AssetSessionTests()
    {
        Directory.CreateDirectory(directory);
        AssetSessionService.ClearAllSessions(discardChanges: true);
        EngineVersionService.ClearVersion();
    }

    private AssetSession LoadFixture()
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "TestSoundClass.uasset"), AssetPath);
        return AssetSessionService.GetOrLoadSession(AssetPath, EngineVersion.VER_UE4_27);
    }

    [Fact]
    public async Task MissingVersionGivesActionableRecoveryForImplicitAndBatchLoads()
    {
        var path = Path.Combine(directory, "DataTable.uasset");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "DataTable.uasset"), path);

        using var implicitRead = JsonDocument.Parse(await AssetAnalysisTools.GetPackageVersionsAsync(path));
        var error = implicitRead.RootElement;
        Assert.False(error.GetProperty(SuccessProperty).GetBoolean());
        Assert.Equal("engine_version_required", error.GetProperty("code").GetString());
        Assert.Equal("set_engine_version", error.GetProperty("nextTool").GetString());
        Assert.Equal("uasset://guides/start", error.GetProperty("guideUri").GetString());
        Assert.Equal(nameof(UnknownEngineVersionException), error.GetProperty("exceptionType").GetString());
        Assert.NotEmpty(error.GetProperty("details").GetString()!);
        Assert.Null(AssetSessionService.GetSession(path));

        var failed = Assert.Single(AssetBatchService.Validate([path]));
        Assert.False(failed.Success);
        Assert.Contains("set_engine_version", failed.Error);
        Assert.Null(AssetSessionService.GetSession(path));

        using var retry = JsonDocument.Parse(await SessionTools.OpenAssetAsync(path, new() { EngineVersion = "4.18" }));
        Assert.True(retry.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.Equal(EngineVersion.VER_UE4_18, AssetSessionService.GetSession(path)!.EngineVersion);
        Assert.False(EngineVersionService.IsVersionSet);
    }

    [Fact]
    public async Task WorkflowGuideReflectsLiveDefaultsWithoutLoadingOrChangingAssets()
    {
        var session = LoadFixture();
        await VersionTools.SetEngineVersionAsync("5.4");
        using var guide = JsonDocument.Parse(await WorkflowGuides.GetWorkflowGuideAsync());
        var data = guide.RootElement.GetProperty("data");
        Assert.Equal("5.4", data.GetProperty("engineDefault").GetProperty("version").GetString());
        Assert.Equal(WorkflowGuides.PrepareAsset(), data.GetProperty("guide").GetString());
        Assert.Equal(EngineVersion.VER_UE4_27, session.EngineVersion);
        Assert.Same(session, Assert.Single(AssetSessionService.GetAllSessions()));
        Assert.False(session.IsDirty);

        await VersionTools.SetEngineVersionAsync("auto");
        using var current = JsonDocument.Parse(await WorkflowGuides.GetWorkflowGuideAsync("editing"));
        Assert.False(current.RootElement.GetProperty("data").GetProperty("engineDefault").GetProperty("isSet").GetBoolean());
        using var invalid = JsonDocument.Parse(await WorkflowGuides.GetWorkflowGuideAsync("../other.md"));
        Assert.False(invalid.RootElement.GetProperty(SuccessProperty).GetBoolean());
    }

    [Fact]
    public async Task VersionSwitchProtectsDirtySessionsAndLeavesOtherDefaultsAlone()
    {
        var session = LoadFixture();
        await VersionTools.SetEngineVersionAsync("UE5_4");
        Assert.Equal(EngineVersion.VER_UE4_27, session.EngineVersion);
        AssetSessionService.MarkDirty(AssetPath);
        using var rejected = JsonDocument.Parse(await VersionTools.SetEngineVersionAsync("auto", AssetPath));
        Assert.False(rejected.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.Same(session, AssetSessionService.GetSession(AssetPath));
        Assert.True(session.IsDirty);
        using var unchanged = JsonDocument.Parse(await VersionTools.SetEngineVersionAsync("4.27", AssetPath));
        Assert.True(unchanged.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.Same(session, AssetSessionService.GetSession(AssetPath));
        AssetSessionService.SaveSession(AssetPath);
        using var changed = JsonDocument.Parse(await VersionTools.SetEngineVersionAsync("auto", AssetPath));
        Assert.True(changed.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.Equal(EngineVersion.UNKNOWN, AssetSessionService.GetSession(AssetPath)!.EngineVersion);
        Assert.Equal(EngineVersion.VER_UE5_4, EngineVersionService.CurrentVersion);
        await VersionTools.SetEngineVersionAsync("auto");
        Assert.False(EngineVersionService.IsVersionSet);
    }

    [Fact]
    public async Task EveryDisplayedVersionRoundTripsAndInternalMarkersAreRejected()
    {
        using var result = JsonDocument.Parse(await VersionTools.GetSupportedEngineVersionsAsync());
        var versions = result.RootElement.GetProperty("data").GetProperty("versions").EnumerateArray().ToArray();
        foreach (var item in versions)
        {
            var version = ToolHelpers.ParseEngineVersion(item.GetProperty("displayVersion").GetString()!);
            Assert.Equal(version, ToolHelpers.ParseEngineVersion(item.GetProperty("enumName").GetString()!));
        }
        Assert.Contains(versions, item => item.GetProperty("displayVersion").GetString() == "5.0EA");
        Assert.Equal(EngineVersion.VER_UE5_8, ToolHelpers.ParseEngineVersion("UE 5.8.1"));
        Assert.Throws<ArgumentException>(() => ToolHelpers.ParseEngineVersion("VER_UE4_AUTOMATIC_VERSION_PLUS_ONE"));
        Assert.Throws<ArgumentException>(() => ToolHelpers.ParseEngineVersion("5.4.invalid"));
    }

    [Fact]
    public void SelectiveParsingSurvivesReloadAndCanBeOverridden()
    {
        var original = LoadFixture();
        var index = original.Asset.Exports.FindIndex(e => e is NormalExport) + 1;
        var skipped = AssetSessionService.GetOrLoadSession(AssetPath, forceReload: true, options: new() { SkipExports = [index] });
        Assert.IsType<RawExport>(skipped.Asset.Exports[index - 1]);
        Assert.IsType<RawExport>(AssetSessionService.ReloadSession(AssetPath).Asset.Exports[index - 1]);
        var forced = AssetSessionService.GetOrLoadSession(AssetPath, forceReload: true, options: new() { ForceReadExports = [index] });
        Assert.IsAssignableFrom<NormalExport>(forced.Asset.Exports[index - 1]);
        Assert.Throws<ArgumentException>(() => AssetSessionService.GetOrLoadSession(AssetPath, forceReload: true, options: new() { SkipExports = [0] }));
        Assert.Same(forced, AssetSessionService.GetSession(AssetPath));
    }

    [Fact]
    public async Task ImportsAndSaveAsRefuseToReplaceAnUnsavedTarget()
    {
        var asset = LoadFixture().Asset;
        var target = Path.Combine(directory, "target.uasset");
        var pending = AssetSessionService.RegisterSession(target, new UAsset(), isDirty: true);
        var json = asset.SerializeJson();
        var source = Path.Combine(directory, "source.json");
        File.WriteAllText(source, json);
        using var disk = JsonDocument.Parse(await AssetJsonTools.ImportFromJsonFileAsync(source, target));
        using var memory = JsonDocument.Parse(await AssetJsonTools.ImportAssetFromJsonAsync(json, target, saveToDisk: false));
        Assert.False(disk.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.False(memory.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.Throws<InvalidOperationException>(() => AssetSessionService.SaveSession(AssetPath, target));
        Assert.Same(pending, AssetSessionService.GetSession(target));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void RegisteredAssetCanBeUsedBeforeItsFileExists()
    {
        var session = AssetSessionService.RegisterSession(AssetPath, new UAsset(), isDirty: true);

        Assert.False(File.Exists(AssetPath));
        Assert.Same(session, AssetSessionService.GetOrLoadSession(AssetPath));
        Assert.Same(session, AssetSessionService.GetOrLoadSession(Path.Combine(directory, ".", "TestSoundClass.uasset")));
        Assert.True(session.IsDirty);
    }

    [Fact]
    public void CloseRequiresExplicitDiscardForDirtySession()
    {
        var session = AssetSessionService.RegisterSession(AssetPath, new UAsset(), isDirty: true);

        Assert.Throws<InvalidOperationException>(() => AssetSessionService.CloseSession(AssetPath));
        Assert.Same(session, AssetSessionService.GetSession(AssetPath));
        Assert.True(AssetSessionService.CloseSession(AssetPath, discardChanges: true));
        Assert.Null(AssetSessionService.GetSession(AssetPath));
        Assert.False(AssetSessionService.CloseSession(AssetPath));
    }

    [Fact]
    public void ClearRefusesEntireOperationIfAnySessionIsDirty()
    {
        AssetSessionService.RegisterSession(AssetPath, new UAsset());
        AssetSessionService.RegisterSession(Path.Combine(directory, "Dirty.uasset"), new UAsset(), isDirty: true);

        Assert.Throws<InvalidOperationException>(() => AssetSessionService.ClearAllSessions());
        Assert.Equal(2, AssetSessionService.GetAllSessions().Count);
        AssetSessionService.ClearAllSessions(discardChanges: true);
        Assert.Empty(AssetSessionService.GetAllSessions());
    }

    [Fact]
    public void ReloadDiscardsEditsOnlyWhenRequestedAndPreservesEngineVersion()
    {
        var session = LoadFixture();
        var originalFolder = session.Asset.FolderName.Value;
        session.Asset.FolderName = new FString("Unsaved");
        AssetSessionService.MarkDirty(AssetPath);
        EngineVersionService.SetVersion(EngineVersion.VER_UE5_3, "5.3");

        Assert.Throws<InvalidOperationException>(() => AssetSessionService.ReloadSession(AssetPath));
        Assert.Same(session, AssetSessionService.GetSession(AssetPath));
        var reloaded = AssetSessionService.ReloadSession(AssetPath, discardChanges: true);

        Assert.NotSame(session, reloaded);
        Assert.False(reloaded.IsDirty);
        Assert.Equal(EngineVersion.VER_UE4_27, reloaded.EngineVersion);
        Assert.Equal(originalFolder, reloaded.Asset.FolderName.Value);
    }

    [Fact]
    public void FailedReloadKeepsOriginalDirtySession()
    {
        var session = LoadFixture();
        AssetSessionService.MarkDirty(AssetPath);
        File.WriteAllText(AssetPath, "invalid asset");

        Assert.ThrowsAny<Exception>(() => AssetSessionService.ReloadSession(AssetPath, discardChanges: true));
        Assert.Same(session, AssetSessionService.GetSession(AssetPath));
        Assert.True(session.IsDirty);
    }

    [Fact]
    public void SaveAsKeepsSourceDirtyAndSaveClearsIt()
    {
        var session = LoadFixture();
        session.Asset.FolderName = new FString("ChangedFolder");
        AssetSessionService.MarkDirty(AssetPath);
        var copyPath = Path.Combine(directory, "copy", "Saved.uasset");

        var copy = AssetSessionService.SaveSession(AssetPath, copyPath);
        Assert.True(copy.success);
        Assert.True(copy.fileSize > 0);
        Assert.True(session.IsDirty);
        Assert.Equal("ChangedFolder", new UAsset(copyPath, EngineVersion.VER_UE4_27).FolderName.Value);

        AssetSessionService.SaveSession(AssetPath);
        Assert.False(session.IsDirty);
        Assert.Equal("ChangedFolder", new UAsset(AssetPath, EngineVersion.VER_UE4_27).FolderName.Value);
    }

    [Fact]
    public async Task InvalidStructureEditsLeaveTheNameTableAndSessionUntouched()
    {
        const string unusedName = "UnusedName";
        var session = LoadFixture();
        var before = UAssetContext.Serialize(session.Asset);
        foreach (var response in new[]
        {
            await AssetStructureTools.AddExportAsync(AssetPath, unusedName, exportType: "MistypedClass"),
            await AssetStructureTools.AddExportAsync(AssetPath, unusedName, classIndex: int.MinValue),
            await AssetStructureTools.AddImportAsync(AssetPath, "Package", "Class", int.MaxValue, unusedName),
            await AssetEditTools.EditImportAsync(AssetPath, 1, objectName: unusedName, outerIndex: -1),
            await AssetEditTools.EditExportInfoAsync(AssetPath, 1, new ExportInfoUpdate { ObjectName = unusedName, OuterIndex = 1 })
        })
        {
            using var error = JsonDocument.Parse(response);
            Assert.False(error.RootElement.GetProperty(SuccessProperty).GetBoolean(), response);
        }
        Assert.False(session.IsDirty);
        Assert.Equal(before, UAssetContext.Serialize(session.Asset));
    }

    [Fact]
    public async Task RemovingAnEntryProtectsLaterReferencesAndMaintainsTheDependencyMap()
    {
        var asset = new UAsset { Imports = [], Exports = [], DependsMap = [[], [1]] };
        asset.Imports.Add(new Import());
        asset.Imports.Add(new Import());
        asset.Exports.Add(new RawExport { ClassIndex = new(-2) });
        asset.Exports.Add(new RawExport { OuterIndex = new(1) });
        var session = AssetSessionService.RegisterSession(AssetPath, asset);
        using var import = JsonDocument.Parse(await AssetEditTools.RemoveImportAsync(AssetPath, 1));
        using var export = JsonDocument.Parse(await AssetEditTools.RemoveExportAsync(AssetPath, 1));
        Assert.False(import.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.False(export.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.False(session.IsDirty);
        Assert.Equal(2, asset.Imports.Count);
        Assert.Equal(2, asset.Exports.Count);
        using var tail = JsonDocument.Parse(await AssetEditTools.RemoveExportAsync(AssetPath, 2));
        Assert.True(tail.RootElement.GetProperty(SuccessProperty).GetBoolean(), tail.RootElement.ToString());
        Assert.Single(asset.Exports);
        Assert.Empty(Assert.Single(asset.DependsMap));
        Assert.True(session.IsDirty);
    }

    [Theory]
    [InlineData("""{"Exports":[{"$type":"Unexpected.Type, Other"}]}""")]
    [InlineData("""{"Exports":[{"$type":null}]}""")]
    [InlineData("""{"Exports":[],"Exports":[]}""")]
    public async Task InvalidImportMetadataFailsBeforeRegisteringOrWriting(string json)
    {
        using var response = JsonDocument.Parse(await AssetJsonTools.ImportAssetFromJsonAsync(json, AssetPath));
        Assert.False(response.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.False(File.Exists(AssetPath));
        Assert.Null(AssetSessionService.GetSession(AssetPath));
    }

    [Theory]
    [InlineData("TestMaterial.uasset", EngineVersion.VER_UE4_27, null)]
    [InlineData("Boomerang.uasset", EngineVersion.VER_UE5_1, "Clay.usmap")]
    public void MetadataValidationAcceptsEditorAndCookedAssetTypes(string file, EngineVersion engine, string? mappings)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var session = AssetSessionService.GetOrLoadSession(Path.Combine(root, file), engine,
            mappingsPath: mappings is null ? null : Path.Combine(root, mappings));
        var json = UAssetContext.Serialize(session.Asset);
        Assert.Contains("\"$type\"", json);
        AssetJsonMetadata.Validate(json);
        Assert.False(session.IsDirty);
    }

    [Fact]
    public async Task JsonImportWithoutSavingCanBeEditedAndSavedToNewPath()
    {
        var source = LoadFixture();
        var target = Path.Combine(directory, "new", "Imported.uasset");
        using var response = JsonDocument.Parse(await AssetJsonTools.ImportAssetFromJsonAsync(source.Asset.SerializeJson(), target, saveToDisk: false));

        Assert.True(response.RootElement.GetProperty("success").GetBoolean());
        Assert.False(File.Exists(target));
        var imported = AssetSessionService.GetOrLoadSession(target);
        Assert.True(imported.IsDirty);
        imported.Asset.FolderName = new FString("ImportedFolder");

        AssetSessionService.SaveSession(target);
        Assert.False(imported.IsDirty);
        Assert.Equal("ImportedFolder", new UAsset(target, EngineVersion.VER_UE4_27).FolderName.Value);
    }

    [Fact]
    public async Task SessionToolsReturnStructuredErrorsWithoutLosingEdits()
    {
        var session = AssetSessionService.RegisterSession(AssetPath, new UAsset(), isDirty: true);
        using var close = JsonDocument.Parse(await SessionTools.CloseSessionAsync(AssetPath));
        using var reload = JsonDocument.Parse(await SessionTools.ReloadSessionAsync(AssetPath));
        using var clear = JsonDocument.Parse(await SessionTools.ClearAllSessionsAsync());

        Assert.False(close.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.False(reload.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.False(clear.RootElement.GetProperty(SuccessProperty).GetBoolean());
        Assert.Same(session, AssetSessionService.GetSession(AssetPath));
    }

    public void Dispose()
    {
        AssetSessionService.ClearAllSessions(discardChanges: true);
        EngineVersionService.ClearVersion();
        Directory.Delete(directory, recursive: true);
    }
}
