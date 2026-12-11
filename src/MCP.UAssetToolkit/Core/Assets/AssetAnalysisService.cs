using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.Kismet.Bytecode;
using UAssetAPI.UnrealTypes;

namespace MCP_UAsset_Toolkit.Source.Services;

public static class AssetAnalysisService
{
    private static void ValidatePage(int offset, int limit)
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

    public static object GetScript(UAsset asset, int exportIndex, int offset, int limit)
    {
        ValidatePage(offset, limit);
        var export = AssetInspectionService.GetExport(asset, exportIndex) as StructExport ?? throw new ArgumentException("Export must be a struct, class, or function export.");
        var script = export.ScriptBytecode;
        var truncated = false;
        var jsonBudget = 32768;
        var items = (script ?? []).Skip(offset).Take(limit).Select(expr => new
        {
            token = expr.Token.ToString(), type = expr.GetType().Name,
            native = SerializeExpression(asset, expr, ref jsonBudget, ref truncated)
        }).ToArray();
        return new { exportIndex, parsed = script is not null, rawByteCount = export.ScriptBytecodeRaw?.Length ?? 0, export.ScriptBytecodeSize,
            offset, total = script?.Length ?? 0, hasMore = (long)offset + limit < (script?.Length ?? 0), truncated, expressions = items };
    }

    private static object? SerializeExpression(UAsset asset, KismetExpression expression, ref int remaining, ref bool truncated)
    {
        if (remaining <= 0) { truncated = true; return null; }
        try
        {
            // UAssetAPI's serializer handles its own names, package indices and nested expression types.
            var json = asset.SerializeJsonObject(expression);
            if (json.Length > 8192 || json.Length > remaining) { truncated = true; return null; }
            using var document = JsonDocument.Parse(json);
            remaining -= json.Length;
            return document.RootElement.Clone();
        }
        catch (Exception ex) when (ex is Newtonsoft.Json.JsonException or JsonException or InvalidOperationException)
        {
            truncated = true;
            return null;
        }
    }
}
