using MCP_UAsset_Toolkit.Source.Tools.Common;
using Newtonsoft.Json;
using UAssetAPI.Unversioned;

namespace MCP_UAsset_Toolkit.Source.Services;

public sealed record MappingPropertyEntry(string DeclaringSchema, string? ModulePath, string Name, int SchemaIndex,
    int ArrayIndex, int ArraySize, string? Type, bool HasDefault, string? DefaultJson, bool DefaultTruncated);

public static class MappingWorkflowService
{
    public static AssetSearchResult<string> ListLoaded(string query = "", int offset = 0, int limit = 100) =>
        AssetSearch.Search(MappingService.GetLoadedMappings().Keys.Order(StringComparer.OrdinalIgnoreCase), query,
            static path => [path], offset, limit);

    public static AssetSearchResult<MappingPropertyEntry> SearchProperties(string schemaName, string query = "",
        string? mappingsPath = null, string? modulePath = null, bool includeDefaults = false, int offset = 0, int limit = 100)
    {
        if (string.IsNullOrWhiteSpace(schemaName)) throw new ArgumentException("Schema name cannot be empty.", nameof(schemaName));
        var mappings = MappingQueryService.GetMappings(mappingsPath);
        var schema = mappings.GetSchemaFromName(schemaName, modulePath: modulePath);
        var visited = new HashSet<UsmapSchema>();
        var entries = new List<MappingPropertyEntry>();
        while (schema != null && visited.Add(schema))
        {
            foreach (var property in schema.Properties.Values.OrderBy(p => p.SchemaIndex).ThenBy(p => p.ArrayIndex))
            {
                object? defaultValue = null;
                var hasDefault = schema.DefaultValues?.TryGetValue(property.Name, out defaultValue) == true;
                var json = includeDefaults && hasDefault ? JsonConvert.SerializeObject(defaultValue) : null;
                const int maxDefaultLength = 4096;
                var truncated = json?.Length > maxDefaultLength;
                if (truncated) json = json![..maxDefaultLength];
                entries.Add(new MappingPropertyEntry(schema.Name, schema.ModulePath, property.Name, property.SchemaIndex,
                    property.ArrayIndex, property.ArraySize, property.PropertyData?.Type.ToString(), hasDefault, json, truncated));
            }
            schema = FindParent(mappings, schema.SuperType, schema.SuperTypeModulePath);
        }
        return AssetSearch.Search(entries, query, static entry => [entry.Name, entry.DeclaringSchema, entry.Type], offset, limit);
    }

    private static UsmapSchema? FindParent(Usmap mappings, string? name, string? modulePath)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (modulePath != null && mappings.Schemas.TryGetValue(modulePath + "." + name, out var qualified)) return qualified;
        if (mappings.Schemas.TryGetValue(name, out var direct)) return direct;
        var dot = name.LastIndexOf('.');
        return dot >= 0 && mappings.Schemas.TryGetValue(name[(dot + 1)..], out var shortName) ? shortName : null;
    }
}
