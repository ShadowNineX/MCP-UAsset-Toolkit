using UAssetAPI;
using UAssetAPI.ExportTypes;

namespace MCP_UAsset_Toolkit.Source.Services;

public sealed class KismetAnalysisService(Func<string, UAsset> loadAsset)
{
    internal KismetQuery ForExport(string filePath, int exportIndex) => new(loadAsset(filePath), exportIndex);

    internal object Search(string filePath, string query, string kind, int offset, int limit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        AssetAnalysisService.ValidatePage(offset, limit);
        KismetQuery.ValidateFilter(kind, query);
        var asset = loadAsset(filePath);
        var symbols = new KismetSymbols(asset);
        var links = new List<Dictionary<string, object>>(limit);
        int total = 0, scripts = 0, rawScripts = 0, partialScripts = 0;
        var remainingNodes = 1_000_000;
        for (var i = 0; i < asset.Exports.Count; i++)
        {
            if (asset.Exports[i] is not StructExport export) continue;
            if (export.ScriptBytecode is not { Length: > 0 })
            {
                if (export.ScriptBytecodeRaw is { Length: > 0 }) rawScripts++;
                continue;
            }
            scripts++;
            var result = new KismetQuery(asset, i + 1, symbols).Filter(kind, query)
                .Scan(Math.Max(0, offset - total), limit - links.Count, remainingNodes);
            remainingNodes -= result.Visited;
            total += result.Total;
            if (result.Incomplete) partialScripts++;
            foreach (var row in result.Links)
            {
                row["exportIndex"] = i + 1;
                row["exportName"] = KismetSymbols.Display(export.ObjectName?.ToString()) ?? "";
                links.Add(row);
            }
        }
        var nextOffset = offset + links.Count;
        return new { scripts, rawScripts, partialScripts, incomplete = rawScripts + partialScripts > 0,
            offset, limit, total, count = links.Count, hasMore = nextOffset < total, nextOffset, links };
    }
}
