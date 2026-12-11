using System.ComponentModel;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using ModelContextProtocol.Server;

namespace MCP_UAsset_Toolkit.Source.Tools;

[McpServerToolType]
public static class MappingWorkflowTools
{
    [McpServerTool, Description("List cached mapping file paths with pagination; indicates the current global mapping.")]
    public static Task<string> ListLoadedMappingsAsync(string query = "", int offset = 0, int limit = 100) =>
        ToolHelpers.ExecuteAsync(() =>
        {
            var page = MappingWorkflowService.ListLoaded(query, offset, limit);
            return ToolHelpers.FormatSuccess(new { globalMappingsPath = MappingService.GlobalMappingsPath, count = page.Matches.Count,
                totalCount = page.TotalCount, offset = page.Offset, limit = page.Limit, hasMore = page.HasMore, mappings = page.Matches });
        });

    [McpServerTool, Description("Clear the cached mappings and global selection. Existing asset sessions retain their mapping references.")]
    public static Task<string> ClearMappingsAsync() => ToolHelpers.ExecuteAsync(() =>
    {
        var count = MappingService.GetLoadedMappings().Count;
        MappingService.ClearMappings();
        return ToolHelpers.FormatSuccess(new { clearedCount = count });
    });

    [McpServerTool, Description("Search a mapping schema's own and inherited properties, optionally including available default values. Results are paginated and long defaults are truncated.")]
    public static Task<string> SearchMappingPropertiesAsync(string schemaName, string query = "", string? mappingsPath = null,
        string? modulePath = null, bool includeDefaults = false, int offset = 0, int limit = 100) =>
        ToolHelpers.ExecuteAsync(() =>
        {
            var page = MappingWorkflowService.SearchProperties(schemaName, query, mappingsPath, modulePath, includeDefaults, offset, limit);
            return ToolHelpers.FormatSuccess(new { count = page.Matches.Count, totalCount = page.TotalCount,
                offset = page.Offset, limit = page.Limit, hasMore = page.HasMore, properties = page.Matches.Select(entry => new { declaringSchema = entry.DeclaringSchema, modulePath = entry.ModulePath, name = entry.Name, schemaIndex = entry.SchemaIndex, arrayIndex = entry.ArrayIndex, arraySize = entry.ArraySize, type = entry.Type, hasDefault = entry.HasDefault, defaultJson = entry.DefaultJson, defaultTruncated = entry.DefaultTruncated }) });
        });
}
