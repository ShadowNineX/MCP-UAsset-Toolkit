using System.ComponentModel;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using ModelContextProtocol.Server;
using Newtonsoft.Json;
using UAssetAPI.Unversioned;
using static MCP_UAsset_Toolkit.Source.Services.MappingQueryService;

namespace MCP_UAsset_Toolkit.Source.Tools;

[McpServerToolType]
public static class MappingInspectionTools
{
    [McpServerTool, Description("Search loaded mapping schema names with pagination. Supply mappingsPath or use the global mappings.")]
    public static Task<string> ListMappingSchemasAsync(string query = "", string? mappingsPath = null, int offset = 0, int limit = 100)
    {
        return ToolHelpers.ExecuteAsync(() =>
        {
            var mappings = GetMappings(mappingsPath);
            var result = AssetSearch.Search(mappings.Schemas.Keys.Order(StringComparer.Ordinal), query, name => [name], offset, limit);
            return ToolHelpers.FormatSuccess(new { count = result.Matches.Count, totalCount = result.TotalCount, offset, limit, hasMore = result.HasMore, schemas = result.Matches });
        });
    }

    [McpServerTool, Description("Inspect a mapping schema and its inherited property layout, including type details for arrays, maps, structs and enums.")]
    public static Task<string> GetMappingSchemaAsync(string schemaName, string? mappingsPath = null, string? modulePath = null, int offset = 0, int limit = 100)
    {
        return ToolHelpers.ExecuteAsync(() =>
        {
            var mappings = GetMappings(mappingsPath);
            var schema = mappings.GetSchemaFromName(schemaName, modulePath: modulePath);
            var page = AssetSearch.Search(mappings.GetAllProperties(schemaName, modulePath), "", property => [property.Name], offset, limit);
            var properties = page.Matches.Select(property => new
            {
                name = property.Name, schemaIndex = property.SchemaIndex, arrayIndex = property.ArrayIndex,
                arraySize = property.ArraySize, flags = property.PropertyFlags.ToString(),
                type = property.PropertyData?.Type.ToString(),
                typeDetails = JsonConvert.SerializeObject(property.PropertyData, Formatting.Indented)
            });
            return ToolHelpers.FormatSuccess(new { name = schema.Name, superType = schema.SuperType, modulePath = schema.ModulePath,
                count = page.Matches.Count, totalCount = page.TotalCount, offset, limit, hasMore = page.HasMore, properties });
        });
    }

    [McpServerTool, Description("Export mappings to diagnostic JSON. This is a lossy visualization, not reloadable .jmap/.usmap. Existing output is preserved unless overwrite=true.")]
    public static Task<string> ExportMappingsJsonAsync(string outputPath, string? mappingsPath = null, bool overwrite = false)
    {
        return ToolHelpers.ExecuteAsync(() =>
        {
            var mappings = GetMappings(mappingsPath);
            var path = Path.GetFullPath(outputPath);
            if (string.Equals(path, mappings.FilePath, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a diagnostic output path different from the source mappings.");
            if (!overwrite && File.Exists(path)) throw new IOException("Output already exists; choose a new path or set overwrite=true.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                // UsmapSchema and UsmapEnum now have Parent links back to the owning mappings.
                var serializer = new JsonSerializer { Formatting = Formatting.Indented, ReferenceLoopHandling = ReferenceLoopHandling.Ignore };
                using (var writer = File.CreateText(temporary))
                    serializer.Serialize(writer, mappings);
                File.Move(temporary, path, overwrite);
                return ToolHelpers.FormatSuccess(new { outputPath = path });
            }
            finally
            {
                File.Delete(temporary);
            }
        });
    }

    [McpServerTool, Description("Copy a .usmap and patch the copy with an Unreal engine version. The source is preserved; output must be a new file.")]
    public static Task<string> PatchMappingsVersionAsync(string mappingsPath, string outputPath, string engineVersion)
    {
        return ToolHelpers.ExecuteAsync(() =>
        {
            var version = ToolHelpers.ParseEngineVersion(engineVersion);
            if (version == UAssetAPI.UnrealTypes.EngineVersion.UNKNOWN) throw new ArgumentException("An explicit engine version is required.");
            var source = Path.GetFullPath(mappingsPath);
            var target = Path.GetFullPath(outputPath);
            if (!File.Exists(source)) throw new FileNotFoundException("Mappings file not found.", source);
            if (File.Exists(target)) throw new IOException("Output already exists; choose a new path.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(source, temporary, overwrite: false);
                Usmap.PatchUsmapWithVersion(temporary, version);
                File.Move(temporary, target, overwrite: false);
                return ToolHelpers.FormatSuccess(new { outputPath = target, engineVersion = version.ToString() });
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        });
    }

}
