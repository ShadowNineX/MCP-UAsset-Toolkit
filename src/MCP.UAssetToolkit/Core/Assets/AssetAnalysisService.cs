using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.Kismet.Bytecode;
using UAssetAPI.UnrealTypes;

namespace MCP_UAsset_Toolkit.Source.Services;

public static class AssetAnalysisService
{
    private const int ScriptPageBudget = 32_768;

    internal static void ValidatePage(int offset, int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (limit is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(limit), "Limit must be between 1 and 100.");
    }

    public static object GetVersions(UAsset asset)
    {
        // The static overload avoids changing the asset's internal version cache.
        var versions = asset.CustomVersionContainer ?? [];
        return new { objectVersion = asset.ObjectVersion.ToString(), objectVersionValue = (int)asset.ObjectVersion,
            objectVersionUE5 = asset.ObjectVersionUE5.ToString(), objectVersionUE5Value = (int)asset.ObjectVersionUE5,
            asset.FileVersionLicenseeUE, asset.IsUnversioned, estimatedEngineVersion = UAsset.GetEngineVersion(asset.ObjectVersion, asset.ObjectVersionUE5, versions).ToString(), customVersionCount = versions.Count };
    }

    public static object GetCustomVersions(UAsset asset, int offset, int limit, string? search)
        => PageVersions(asset.CustomVersionContainer ?? [], offset, limit, search);

    public static object GetDefaultVersions(string engineVersion, int offset, int limit, string? search)
    {
        var version = ToolHelpers.ParseEngineVersion(engineVersion);
        if (version == EngineVersion.UNKNOWN) throw new ArgumentException("An explicit engine version is required for default custom versions.", nameof(engineVersion));
        return PageVersions(UAsset.GetDefaultCustomVersionContainer(version), offset, limit, search);
    }

    private static object PageVersions(IReadOnlyCollection<CustomVersion> versions, int offset, int limit, string? search)
    {
        ValidatePage(offset, limit);
        var matching = versions.Where(v => string.IsNullOrEmpty(search) || v.Key.ToString().Contains(search, StringComparison.OrdinalIgnoreCase) || (v.FriendlyName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)).ToArray();
        return new { offset, limit, total = matching.Length, hasMore = (long)offset + limit < matching.Length,
            versions = matching.Skip(offset).Take(limit).Select(v => new { key = v.Key, v.FriendlyName, v.Version, v.IsSerialized }).ToArray() };
    }

    public static object GetClassMetadata(UAsset asset, int exportIndex)
    {
        var export = AssetInspectionService.GetExport(asset, exportIndex);
        if (export is not StructExport structure) throw new ArgumentException("Export must be a struct, class, or function export.");
        var ancestry = new List<object>();
        var seen = new HashSet<int>();
        var next = structure.SuperStruct?.Index ?? 0;
        string? stopped = null;
        while (next != 0 && ancestry.Count < 64)
        {
            if (!seen.Add(next)) { stopped = "cycle"; break; }
            if (next < 0)
            {
                var index = -(long)next - 1;
                if (index >= asset.Imports.Count) { stopped = "invalid import"; break; }
                ancestry.Add(new { packageIndex = next, name = asset.Imports[(int)index].ObjectName?.ToString(), kind = "import" });
                stopped = "external import"; break;
            }
            if (next > asset.Exports.Count) { stopped = "invalid export"; break; }
            var parent = asset.Exports[next - 1];
            ancestry.Add(new { packageIndex = next, name = parent.ObjectName?.ToString(), kind = "export" });
            next = (parent as StructExport)?.SuperStruct?.Index ?? 0;
        }
        if (next != 0 && stopped is null) stopped = "limit";
        var cls = structure as ClassExport;
        return new { exportIndex, name = export.ObjectName?.ToString(), type = export.GetType().Name,
            superStruct = structure.SuperStruct?.Index, children = (structure.Children ?? []).Take(100).Select(x => x.Index).ToArray(), childCount = structure.Children?.Length ?? 0,
            loadedPropertyCount = structure.LoadedProperties?.Length ?? 0, scriptBytecodeSize = structure.ScriptBytecodeSize,
            classFlags = cls?.ClassFlags.ToString(), classWithin = cls?.ClassWithin?.Index, classGeneratedBy = cls?.ClassGeneratedBy?.Index,
            classDefaultObject = cls?.ClassDefaultObject?.Index, functionFlags = (structure as FunctionExport)?.FunctionFlags.ToString(), ancestry, ancestryStopped = stopped };
    }

    public static object GetScript(UAsset asset, int exportIndex, int offset, int limit, bool includeNative = true)
    {
        ValidatePage(offset, limit);
        var export = AssetInspectionService.GetExport(asset, exportIndex) as StructExport ?? throw new ArgumentException("Export must be a struct, class, or function export.");
        var script = export.ScriptBytecode;
        var symbols = new KismetSymbols(asset);
        var items = new List<object>(limit);
        var truncated = false;
        var itemBudget = limit == 1 ? ScriptPageBudget : 8_192;
        var jsonBudget = ScriptPageBudget;
        foreach (var expr in (script ?? []).Skip(offset).Take(limit))
        {
            var index = offset + items.Count;
            var token = expr.Token.ToString();
            var summary = KismetSymbols.Display(symbols.Resolve(expr).Name);
            if (!includeNative)
            {
                items.Add(new { index, token, summary });
                continue;
            }
            var native = SerializeExpression(asset, expr, itemBudget, ref jsonBudget, out var omitted);
            if (omitted == "page budget") { truncated = true; break; }
            if (omitted is null)
                items.Add(new { index, token, type = expr.GetType().Name, summary, native });
            else
            {
                truncated = true;
                items.Add(new { index, token, type = expr.GetType().Name, summary, native, omitted,
                    documentPointer = $"/Exports/{exportIndex - 1}/ScriptBytecode/{index}" });
            }
        }
        var nextOffset = offset + items.Count;
        return new { exportIndex, parsed = script is not null, rawByteCount = export.ScriptBytecodeRaw?.Length ?? 0, export.ScriptBytecodeSize,
            offset, limit, count = items.Count, total = script?.Length ?? 0, hasMore = nextOffset < (script?.Length ?? 0),
            nextOffset, truncated, expressions = items };
    }

    private static object? SerializeExpression(UAsset asset, KismetExpression expression, int itemBudget, ref int remaining, out string? omitted)
    {
        omitted = null;
        if (remaining <= 0) { omitted = "page budget"; return null; }
        try
        {
            // UAssetAPI's serializer handles its own names, package indices and nested expression types.
            var json = asset.SerializeJsonObject(expression);
            if (json.Length > ScriptPageBudget)
            {
                omitted = "Use read_asset_document with documentPointer.";
                return null;
            }
            using var document = JsonDocument.Parse(json);
            var encodedLength = JsonSerializer.Serialize(document.RootElement).Length;
            if (encodedLength > itemBudget)
            {
                omitted = encodedLength <= ScriptPageBudget ? "Retry at this index with limit=1." : "Use read_asset_document with documentPointer.";
                return null;
            }
            if (encodedLength > remaining) { omitted = "page budget"; return null; }
            remaining -= encodedLength;
            return document.RootElement.Clone();
        }
        catch (Exception ex) when (ex is Newtonsoft.Json.JsonException or JsonException or InvalidOperationException)
        {
            omitted = "unsupported native expression";
            return null;
        }
    }
}
