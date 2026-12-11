using System.ComponentModel;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using ModelContextProtocol.Server;

namespace MCP_UAsset_Toolkit.Source.Tools;

[McpServerToolType]
public static class AssetDocumentQueryTools
{
    [McpServerTool, Description("Search JSON document leaf paths and values in the current asset session, using an optional RFC 6901 subtree pointer. Results are paginated; long paths and values are truncated.")]
    public static Task<string> SearchAssetDocumentAsync(string filePath, string query = "", string pointer = "", int offset = 0, int limit = 100) =>
        ToolHelpers.ExecuteAsync(() =>
        {
            var page = AssetDocumentQueryService.Search(filePath, query, pointer, offset, limit);
            return ToolHelpers.FormatSuccess(new { count = page.Entries.Count, totalCount = page.TotalCount, offset = page.Offset, limit = page.Limit, hasMore = page.HasMore, matches = page.Entries });
        });

    [McpServerTool, Description("Compare two current asset sessions as UAssetAPI JSON. Supply a separate file path for a saved copy. Missing and null values are distinct; results are paginated and long values are truncated.")]
    public static Task<string> CompareAssetDocumentsAsync(string leftFilePath, string rightFilePath, string query = "", int offset = 0, int limit = 100) =>
        ToolHelpers.ExecuteAsync(() =>
        {
            var page = AssetDocumentQueryService.Compare(leftFilePath, rightFilePath, query, offset, limit);
            return ToolHelpers.FormatSuccess(new { count = page.Entries.Count, totalCount = page.TotalCount, offset = page.Offset, limit = page.Limit, hasMore = page.HasMore, differences = page.Entries });
        });
}
