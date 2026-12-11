using System.ComponentModel;
using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using ModelContextProtocol.Server;
using UAssetAPI.UnrealTypes;

namespace MCP_UAsset_Toolkit.Source.Tools;

[McpServerToolType, McpServerResourceType]
public static class VersionTools
{
    [McpServerTool, Description("Change the Unreal Engine version now. Omit filePath to set the default for future assets. Supply filePath to open or reload just that file without discarding edits.")]
    public static Task<string> SetEngineVersionAsync(
        [Description("Version such as 4.27, 5.0EA, 5.4, UE5_8, or auto for asset detection.")] string version,
        [Description("Optional asset path. Other open assets and the default are unchanged.")] string? filePath = null)
    {
        return ToolHelpers.ExecuteAsync(() =>
        {
            var engineVersion = ToolHelpers.ParseEngineVersion(version);
            if (filePath is not null)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
                var existing = AssetSessionService.GetSession(filePath);
                var reload = existing != null && existing.EngineVersion != engineVersion;
                if (reload && existing!.IsDirty)
                    return ToolHelpers.FormatError("This asset has unsaved changes. Use save_asset first, or explicitly discard edits with close_session before changing its version.");
                var session = AssetSessionService.GetOrLoadSession(filePath, engineVersion, forceReload: reload);
                return ToolHelpers.FormatSuccess(new
                {
                    version, engineVersion = engineVersion.ToString(), filePath = session.FilePath,
                    reloaded = reload, isDirty = session.IsDirty
                }, "Asset version selected. Other sessions and the default are unchanged.");
            }

            if (engineVersion == EngineVersion.UNKNOWN) EngineVersionService.ClearVersion();
            else EngineVersionService.SetVersion(engineVersion, version);
            return ToolHelpers.FormatSuccess(new { version, engineVersion = engineVersion.ToString() },
                $"Engine version set to {version} for new assets. Pass filePath to change an open asset.");
        });
    }

    [McpServerTool, Description("Check the default Unreal Engine version or the version selected for an open asset without loading it.")]
    public static Task<string> GetEngineVersionAsync(string? filePath = null) => ToolHelpers.ExecuteAsync(() =>
    {
        if (filePath is null) return ToolHelpers.FormatSuccess(DescribeDefault());
        var session = AssetSessionService.GetSession(filePath)
            ?? throw new InvalidOperationException("Asset is not open. Use open_asset or set_engine_version with filePath.");
        return ToolHelpers.FormatSuccess(new
        {
            filePath = session.FilePath, engineVersion = session.EngineVersion.ToString(),
            mappingsPath = session.MappingsPath, isDirty = session.IsDirty
        });
    });

    [McpServerTool, Description("Get list of all supported Unreal Engine versions")]
    public static Task<string> GetSupportedEngineVersionsAsync() => ToolHelpers.ExecuteAsync(() =>
    {
        var versions = ToolHelpers.SupportedVersions.Keys.Select(displayVersion => new
        {
            enumName = ToolHelpers.VersionPrefix + displayVersion.Replace('.', '_'), displayVersion
        }).ToArray();
        return ToolHelpers.FormatSuccess(new { count = versions.Length, versions });
    });

    [McpServerResource(UriTemplate = "engine://version", Title = "Current Unreal Engine version")]
    public static Task<string> GetEngineVersionResourceAsync() =>
        ToolHelpers.ExecuteAsync(() => JsonSerializer.Serialize(DescribeDefault()));

    private static object DescribeDefault() => EngineVersionService.IsVersionSet
        ? new { isSet = true, version = EngineVersionService.VersionString, engineVersion = EngineVersionService.CurrentVersion.ToString() }
        : new { isSet = false, message = "Automatic version detection. Use set_engine_version to select a default." };
}
