using System.ComponentModel;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using ModelContextProtocol.Server;

namespace MCP_UAsset_Toolkit.Source.Tools;

[McpServerToolType]
public static class MaterialInspectionTools
{
    [McpServerTool, Description("Inspect cached material parameters, GUIDs and local instance overrides, or directly owned graph exports. Choose kind parameters or nodes. Filter by name with query. Follow nextOffset while hasMore. Cooked packages may omit graph data. Limit 1 to 100.")]
    public static Task<string> GetArchiveMaterialExpressionsAsync(MaterialInspectionService service,
        string sessionId, string virtualPath, string objectName, string kind = "parameters", string? query = null, int offset = 0, int limit = 25) =>
        ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(service.Inspect(sessionId, virtualPath, objectName, kind, query, offset, limit)));
}
