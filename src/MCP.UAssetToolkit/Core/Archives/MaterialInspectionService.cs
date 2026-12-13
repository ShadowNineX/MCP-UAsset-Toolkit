using System.Text.Json;
using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Material;
using MCP_UAsset_Toolkit.Source.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MCP_UAsset_Toolkit.Source.Services;

/// <summary>Reads material graph exports and cached parameter data without changing an archive.</summary>
public sealed class MaterialInspectionService(Func<string, ArchiveSession> getSession)
{
    private const int MaxValueJsonCharacters = 8_192;
    private const int MaxPageJsonCharacters = 32_768;
    private const int MaxPageSize = 100;
    private const int MaxMetadataCharacters = 512;
    private static readonly string[] ValueNames = ["ScalarValues", "VectorValues", "TextureValues"];
    private static readonly string[] ValueTypes = ["scalar", "vector", "texture"];

    public object Inspect(string sessionId, string virtualPath, string objectName, string kind = "parameters", string? query = null, int offset = 0, int limit = 25)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        ArchiveQueryService.ValidatePage(offset, limit);
        if (limit > MaxPageSize) throw new ArgumentOutOfRangeException(nameof(limit), $"limit must be between 1 and {MaxPageSize}.");
        if (kind is not ("parameters" or "nodes")) throw new ArgumentException("Choose 'parameters' or 'nodes'.", nameof(kind));
        if (query is { Length: > 256 }) throw new ArgumentException("Query must not exceed 256 characters.", nameof(query));
        var session = getSession(sessionId);
        lock (session.SyncRoot)
        {
            session.ThrowIfDisposed();
            session.LastAccessedAt = DateTime.UtcNow;
            var file = ArchiveQueryService.RequirePackageFile(session, virtualPath);
            var package = session.Provider.LoadPackage(file);
            var material = package.GetExportOrNull(objectName, StringComparison.Ordinal)
                ?? throw new KeyNotFoundException($"Object '{objectName}' was not found in package '{file.Path}'.");
            if (material is not UMaterialInterface materialInterface) throw new ArgumentException($"Object '{objectName}' is not a material.", nameof(objectName));

            var nodes = GetOwnedNodes(package, material);
            object data;
            if (kind == "parameters")
            {
                var materialJson = new JObject { ["CachedExpressionData"] = materialInterface.CachedExpressionData is null
                    ? null : JToken.Parse(JsonConvert.SerializeObject(materialInterface.CachedExpressionData, Formatting.None)) };
                var parameters = ExtractParameters(materialJson).ToList();
                if (materialInterface is UMaterialInstanceConstant instance)
                {
                    var overrides = new JObject
                    {
                        ["ScalarParameterValues"] = JToken.Parse(JsonConvert.SerializeObject(instance.ScalarParameterValues, Formatting.None)),
                        ["VectorParameterValues"] = JToken.Parse(JsonConvert.SerializeObject(instance.VectorParameterValues, Formatting.None)),
                        ["TextureParameterValues"] = JToken.Parse(JsonConvert.SerializeObject(instance.TextureParameterValues, Formatting.None))
                    };
                    parameters.AddRange(ExtractOverrides(overrides));
                }
                data = PageParameters(parameters, query, offset, limit);
            }
            else data = PageNodes(nodes, query, offset, limit);
            return new { virtualPath = file.Path, objectName, className = material.ExportType,
                graph = nodes.Count > 0 ? "available" : "unavailable", graphNodeCount = nodes.Count,
                graphNote = nodes.Count > 0 ? "Only expression exports directly owned by this material are listed. Links reflect serialized properties." :
                    "No expression exports directly owned by this material were found. Cooked packages may omit editor graph data; this does not prove why it is absent.",
                cachedDataAvailable = materialInterface.CachedExpressionData is not null,
                isMaterialInstance = materialInterface is UMaterialInstanceConstant,
                inheritanceNote = "Local instance overrides and cached defaults are reported separately. Parent materials are not loaded or merged.",
                kind, query, page = data };
        }
    }

    internal sealed record Parameter(string Source, string Type, int Index, string? Name, string? Association, int? LayerIndex,
        string? ExpressionGuid, bool GuidAligned, JsonElement? Value, bool ValueAligned, bool ValueOmitted, bool MetadataTruncated = false);
    internal sealed record MaterialNode(string Name, string ClassName, Func<JObject> ReadJson);
    internal sealed record Node(string Name, string ClassName, JsonElement? Properties, bool PropertiesOmitted, bool MetadataTruncated);

    private static IReadOnlyList<MaterialNode> GetOwnedNodes(IPackage package, UObject material)
    {
        if (package is Package legacy)
        {
            var materialIndex = legacy.GetExportIndex(material.Name, StringComparison.Ordinal) + 1;
            return legacy.ExportMap.Select((entry, index) => (entry, index))
                .Where(pair => pair.entry.OuterIndex?.Index == materialIndex)
                .Select(pair => (pair.index, name: pair.entry.ObjectName.Text,
                    className: legacy.ResolvePackageIndex(pair.entry.ClassIndex)?.Name.Text))
                .Where(pair => pair.className?.StartsWith("MaterialExpression", StringComparison.Ordinal) == true)
                .Select(pair => new MaterialNode(pair.name, pair.className!, () => JObject.Parse(
                    JsonConvert.SerializeObject(package.GetExport(pair.index), Formatting.None))))
                .ToArray();
        }
        return package.GetExports().Where(value => value.ExportType.StartsWith("MaterialExpression", StringComparison.Ordinal)
                && ReferenceEquals(value.Outer?.Object?.Value, material))
            .Select(node => new MaterialNode(node.Name, node.ExportType, () => JObject.Parse(JsonConvert.SerializeObject(node, Formatting.None))))
            .ToArray();
    }

    internal static IReadOnlyList<Parameter> ExtractParameters(JObject material)
    {
        var cached = material["CachedExpressionData"] as JObject;
        var legacy = cached?["Parameters"] is JObject;
        var parameters = cached?["Parameters"] as JObject ?? cached;
        if (parameters is null) return [];
        var result = new List<Parameter>();
        for (var group = 0; group < ValueNames.Length; group++)
        {
            var runtimeIndex = group == 2 && !legacy ? 3 : group;
            var runtime = GetRuntimeEntry(parameters, runtimeIndex);
            AppendCachedGroup(result, runtime, parameters[ValueNames[group]] as JArray, ValueTypes[group]);
        }
        return result;
    }

    private static JObject? GetRuntimeEntry(JObject parameters, int index)
    {
        if (parameters["RuntimeEntries"] is JArray groups) return groups.ElementAtOrDefault(index) as JObject;
        var key = index == 0 ? "RuntimeEntries" : $"RuntimeEntries[{index}]";
        return parameters[key] as JObject;
    }

    private static void AppendCachedGroup(List<Parameter> result, JObject? runtime, JArray? values, string valueType)
    {
        var infos = runtime?["ParameterInfos"] as JArray ?? runtime?["ParameterInfoSet"] as JArray;
        if (infos is null) return;
        var guids = runtime?["ExpressionGuids"] as JArray;
        var valuesAligned = values?.Count == infos.Count;
        var guidsAligned = guids?.Count == infos.Count;
        for (var i = 0; i < infos.Count; i++)
        {
            var info = infos[i] as JObject;
            var (boundedValue, omitted) = BoundedElement(valuesAligned ? values![i] : null);
            result.Add(new("cached-default", valueType, i, ScalarText(info?["Name"]), ScalarText(info?["Association"]),
                int.TryParse(info?["Index"]?.ToString(), System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var layerIndex) ? layerIndex : null,
                guidsAligned ? ScalarText(guids![i]) : null, guidsAligned, boundedValue, valuesAligned, omitted));
        }
    }

    internal static IReadOnlyList<Parameter> ExtractOverrides(JObject material)
    {
        var result = new List<Parameter>();
        string[] fields = ["ScalarParameterValues", "VectorParameterValues", "TextureParameterValues"];
        for (var group = 0; group < fields.Length; group++)
        {
            if (material[fields[group]] is not JArray values) continue;
            for (var i = 0; i < values.Count; i++)
            {
                var parameter = values[i] as JObject;
                var info = parameter?["ParameterInfo"] as JObject;
                var value = parameter?["ParameterValue"];
                var guid = ScalarText(parameter?["ExpressionGUID"] ?? parameter?["ExpressionGuid"]);
                var (boundedValue, omitted) = BoundedElement(value);
                result.Add(new("instance-override", ValueTypes[group], i,
                    ScalarText(info?["Name"]) ?? ScalarText(parameter?["ParameterName"]), ScalarText(info?["Association"]),
                    int.TryParse(info?["Index"]?.ToString(), System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out var layerIndex) ? layerIndex : null,
                    guid, guid is not null, boundedValue, value is not null, omitted));
            }
        }
        return result;
    }

    internal static object PageParameters(IReadOnlyList<Parameter> parameters, string? query, int offset, int limit)
    {
        var matches = parameters.Where(p => string.IsNullOrWhiteSpace(query) || (p.Name?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)).ToArray();
        var (page, nextOffset) = PageWithinBudget(matches.Select(p => p with
        {
            Name = Clip(p.Name), Association = Clip(p.Association), ExpressionGuid = Clip(p.ExpressionGuid),
            MetadataTruncated = IsLong(p.Name) || IsLong(p.Association) || IsLong(p.ExpressionGuid)
        }), offset, limit);
        return new { count = page.Length, totalCount = matches.Length, offset, limit, hasMore = nextOffset < matches.Length,
            nextOffset, pageCharacterLimit = MaxPageJsonCharacters, parameters = page };
    }

    internal static object PageNodes(IReadOnlyList<MaterialNode> nodes, string? query, int offset, int limit)
    {
        var matches = nodes.Where(n => string.IsNullOrWhiteSpace(query) || n.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
            || n.ClassName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        var candidates = matches.Select(node =>
        {
            JsonElement? boundedValue;
            bool omitted;
            try { (boundedValue, omitted) = BoundedElement(node.ReadJson()["Properties"]); }
            catch (Newtonsoft.Json.JsonException) { boundedValue = null; omitted = true; }
            return new Node(Clip(node.Name)!, Clip(node.ClassName)!, boundedValue,
                omitted, IsLong(node.Name) || IsLong(node.ClassName));
        });
        var (page, nextOffset) = PageWithinBudget(candidates, offset, limit);
        return new { count = page.Length, totalCount = matches.Length, offset, limit, hasMore = nextOffset < matches.Length,
            nextOffset, pageCharacterLimit = MaxPageJsonCharacters, nodes = page };
    }

    private static (T[] Page, int NextOffset) PageWithinBudget<T>(IEnumerable<T> items, int offset, int limit)
    {
        var page = new List<T>();
        var used = 0;
        foreach (var item in items.Skip(offset).Take(limit))
        {
            var size = System.Text.Json.JsonSerializer.Serialize(item).Length;
            if (page.Count > 0 && used + size > MaxPageJsonCharacters) break;
            if (size > MaxPageJsonCharacters) throw new InvalidOperationException("A material record exceeds the response limit.");
            used += size;
            page.Add(item);
        }
        return (page.ToArray(), offset + page.Count);
    }

    private static (JsonElement? Value, bool Omitted) BoundedElement(JToken? token)
    {
        if (token is null) return (null, false);
        var json = token.ToString(Formatting.None);
        if (json.Length > MaxValueJsonCharacters) return (null, true);
        try
        {
            using var document = JsonDocument.Parse(json);
            var element = document.RootElement;
            return System.Text.Json.JsonSerializer.Serialize(element).Length > MaxValueJsonCharacters
                ? (null, true) : (element.Clone(), false);
        }
        catch (System.Text.Json.JsonException)
        {
            return (null, true);
        }
    }

    private static string? ScalarText(JToken? value) => value?.Type == JTokenType.String ? value.Value<string>() : null;
    private static bool IsLong(string? value) => value?.Length > MaxMetadataCharacters;
    private static string? Clip(string? value) => IsLong(value) ? value![..MaxMetadataCharacters] : value;
}
