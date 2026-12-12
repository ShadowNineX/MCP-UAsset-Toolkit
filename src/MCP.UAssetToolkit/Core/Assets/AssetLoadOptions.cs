using System.ComponentModel;

namespace MCP_UAsset_Toolkit.Source.Models;

public sealed class AssetLoadOptions
{
    [Description("Use the asset's UE major.minor or 'auto' for a versioned package. Unversioned packages require a known engine version.")]
    public string? EngineVersion { get; init; }
    public string? MappingsPath { get; init; }
    [Description("UAssetAPI CustomSerializationFlags enum names; comma-separated for multiple flags.")]
    public string? CustomSerializationFlags { get; init; }
    public string? GameSpecificOverride { get; init; }
    [Description("1-based exports to leave as raw bytes. Supply [] to clear a previous selection on reload.")]
    public int[]? SkipExports { get; init; }
    [Description("1-based exports to parse even if listed in skipExports.")]
    public int[]? ForceReadExports { get; init; }
    [Description("Read a matching .uexp companion when present. Defaults to true.")]
    public bool? LoadUexp { get; init; }
    [Description("Map property names to [keyStructType, valueStructType] pairs.")]
    public Dictionary<string, string[]>? MapStructTypes { get; init; }
    [Description("Map array property names to their element struct type.")]
    public Dictionary<string, string>? ArrayStructTypes { get; init; }
}
