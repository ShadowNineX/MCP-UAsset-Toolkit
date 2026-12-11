using UAssetAPI;
using UAssetAPI.UnrealTypes;

namespace MCP_UAsset_Toolkit.Source.Models;

public class AssetSession(string filePath, UAsset asset, EngineVersion engineVersion, string? mappingsPath = null)
{
    public string FilePath { get; set; } = filePath;
    public UAsset Asset { get; set; } = asset;
    public EngineVersion EngineVersion { get; set; } = engineVersion;
    public bool IsDirty { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastAccessedAt { get; set; } = DateTime.UtcNow;
    public string? MappingsPath { get; set; } = mappingsPath;
    internal ExportReadOptions ReadOptions { get; init; } = new();
}

internal sealed record ExportReadOptions(int[]? Skip = null, int[]? Force = null, bool LoadUexp = true)
{
    public ExportReadOptions Apply(AssetLoadOptions? options) => new(
        ToIndices(options?.SkipExports) ?? Skip, ToIndices(options?.ForceReadExports) ?? Force,
        options?.LoadUexp ?? LoadUexp);

    private static int[]? ToIndices(int[]? values)
    {
        if (values is null) return null;
        if (values.Length > 1000 || values.Any(i => i < 1))
            throw new ArgumentException("Supply at most 1000 positive, 1-based export indices.");
        return values.Distinct().Select(i => i - 1).ToArray();
    }
}
