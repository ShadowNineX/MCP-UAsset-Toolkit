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

    [McpServerTool, Description("Inspect top-level Kismet expressions. Export index is 1-based, offset is 0-based. Set includeNative=false for compact summaries. Follow nextOffset while hasMore. Retry an omitted item at its index with limit=1 for the full page budget. Use get_kismet_links to search nested references.")]
    public static Task<string> GetKismetExpressionsAsync(string filePath, int exportIndex, int offset = 0, int limit = 25, bool includeNative = true) => ToolHelpers.ExecuteAsync(() =>
        ToolHelpers.FormatSuccess(AssetAnalysisService.GetScript(AssetSessionService.GetOrLoadSession(filePath).Asset, exportIndex, offset, limit, includeNative)));

    [McpServerTool, Description("Find nested Blueprint references by receiver, member, owner or token. Choose kind all, context, call, property, delegate, object or jump. Export index is 1-based. Follow nextOffset while hasMore. Use expressionIndex as get_kismet_expressions offset. skipBytes is a null-context bytecode skip.")]
    public static Task<string> GetKismetLinksAsync(KismetAnalysisService analysis, string filePath, int exportIndex,
        string kind = "all", string? query = null, int offset = 0, int limit = 25) => ToolHelpers.ExecuteAsync(() =>
        ToolHelpers.FormatSuccess(analysis.ForExport(filePath, exportIndex).Filter(kind, query).Page(offset, limit)));

    [McpServerTool, Description("Find a symbol or token across all parsed Blueprint functions in one asset. Returns exportIndex and expressionIndex for follow-up. Set kind as in get_kismet_links. Raw or partial scripts set incomplete. Follow nextOffset while hasMore. Limit 1 to 100.")]
    public static Task<string> SearchKismetReferencesAsync(KismetAnalysisService analysis, string filePath, string query,
        string kind = "all", int offset = 0, int limit = 25) => ToolHelpers.ExecuteAsync(() =>
        ToolHelpers.FormatSuccess(analysis.Search(filePath, query, kind, offset, limit)));
}
