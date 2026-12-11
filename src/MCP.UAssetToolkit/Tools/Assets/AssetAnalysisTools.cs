using System.ComponentModel;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using ModelContextProtocol.Server;

namespace MCP_UAsset_Toolkit.Source.Tools;

[McpServerToolType]
public static class AssetAnalysisTools
{
    [McpServerTool, Description("Inspect package object versions and UAssetAPI's estimated engine version. The estimate may be ambiguous, especially for unversioned assets.")]
    public static Task<string> GetPackageVersionsAsync(string filePath) => ToolHelpers.ExecuteAsync(() =>
        ToolHelpers.FormatSuccess(AssetAnalysisService.GetVersions(AssetSessionService.GetOrLoadSession(filePath).Asset)));

    [McpServerTool, Description("List or search a loaded asset's custom versions by friendly name or GUID. Offset is 0-based; limit is 1 to 100.")]
    public static Task<string> SearchCustomVersionsAsync(string filePath, int offset = 0, int limit = 100, string? search = null) => ToolHelpers.ExecuteAsync(() =>
        ToolHelpers.FormatSuccess(AssetAnalysisService.GetCustomVersions(AssetSessionService.GetOrLoadSession(filePath).Asset, offset, limit, search)));

    [McpServerTool, Description("List or search UAssetAPI's default custom versions for an engine version such as 5.4 or VER_UE5_4. Offset is 0-based; limit is 1 to 100.")]
    public static Task<string> ListDefaultCustomVersionsAsync(string engineVersion, int offset = 0, int limit = 100, string? search = null) => ToolHelpers.ExecuteAsync(() =>
        ToolHelpers.FormatSuccess(AssetAnalysisService.GetDefaultVersions(engineVersion, offset, limit, search)));

    [McpServerTool, Description("Inspect a struct, class or function export's metadata and in-package ancestry. Export index is 1-based; external ancestry ends at its import.")]
    public static Task<string> GetClassMetadataAsync(string filePath, int exportIndex) => ToolHelpers.ExecuteAsync(() =>
        ToolHelpers.FormatSuccess(AssetAnalysisService.GetClassMetadata(AssetSessionService.GetOrLoadSession(filePath).Asset, exportIndex)));

    [McpServerTool, Description("Inspect a bounded page of parsed Kismet expressions in a struct, class or function export. Export index is 1-based and expression offset is 0-based. Includes bounded native structured JSON; oversized or unsupported values are identified as omitted.")]
    public static Task<string> GetKismetExpressionsAsync(string filePath, int exportIndex, int offset = 0, int limit = 25) => ToolHelpers.ExecuteAsync(() =>
        ToolHelpers.FormatSuccess(AssetAnalysisService.GetScript(AssetSessionService.GetOrLoadSession(filePath).Asset, exportIndex, offset, limit)));
}
