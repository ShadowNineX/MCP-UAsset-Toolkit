using System.Text.Json;
using System.Text.Json.Nodes;
using MCP_UAsset_Toolkit.Source.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace MCP_UAsset_Toolkit.Source.Tools.Common;

public static class ToolHelpers
{
    public static Task<string> ExecuteAsync(Func<string> operation)
    {
        return Task.Run(() =>
        {
            try
            {
                // UAssetAPI and the global mapping/version caches are mutable. Hold
                // the same gate for the complete MCP operation, including reads.
                return AssetSessionService.ExecuteOperation(operation);
            }
            catch (Exception ex)
            {
                return FormatError(ex.Message, ex);
            }
        });
    }

    public const string FileNotFoundError = "File not found or invalid path";
    public const string VersionNotSetError = "Engine version not set. Use set_engine_version tool first.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        IgnoreReadOnlyProperties = false
    };

    internal const string VersionPrefix = "VER_UE";
    internal static readonly IReadOnlyDictionary<string, EngineVersion> SupportedVersions =
        Enum.GetNames<EngineVersion>()
            .Where(name => name.StartsWith(VersionPrefix, StringComparison.Ordinal) && name[VersionPrefix.Length..] is [>= '0' and <= '9', '_', >= '0' and <= '9', ..])
            .ToDictionary(name => name[VersionPrefix.Length..].Replace('_', '.'), Enum.Parse<EngineVersion>, StringComparer.OrdinalIgnoreCase);

    public static EngineVersion ParseEngineVersion(string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        var value = version.Trim();
        if (value.Equals("auto", StringComparison.OrdinalIgnoreCase) || value.Equals("UNKNOWN", StringComparison.OrdinalIgnoreCase))
            return EngineVersion.UNKNOWN;

        if (value.StartsWith(VersionPrefix, StringComparison.OrdinalIgnoreCase)) value = value[VersionPrefix.Length..];
        else if (value.StartsWith("UE", StringComparison.OrdinalIgnoreCase)) value = value[2..].TrimStart();

        value = value.Replace('_', '.').Replace(".EA", "EA", StringComparison.OrdinalIgnoreCase);
        if (Version.TryParse(value, out var release) && release.Build >= 0)
            value = $"{release.Major}.{release.Minor}";
        if (SupportedVersions.TryGetValue(value, out var result)) return result;

        throw new ArgumentException($"Unsupported engine version: '{version}'. Use get_supported_engine_versions or 'auto'.");
    }

    public static string FormatSuccess(object? data = null, string? message = null, object? extra = null)
    {
        var dict = new Dictionary<string, object?>
        {
            ["success"] = true
        };

        if (message != null) dict["message"] = message;
        if (data != null) dict["data"] = data;

        if (extra != null)
        {
            var extraJson = JsonSerializer.SerializeToNode(extra);
            if (extraJson is JsonObject obj)
            {
                foreach (var kvp in obj)
                {
                    dict[kvp.Key] = kvp.Value;
                }
            }
        }

        return JsonSerializer.Serialize(dict, JsonOptions);
    }

    public static string FormatError(string error, Exception? ex = null)
    {
        var dict = new Dictionary<string, object?>
        {
            ["success"] = false,
            ["error"] = error
        };

        if (ex != null)
        {
            dict["exceptionType"] = ex.GetType().Name;
            dict["details"] = ex.Message;
        }
        if (ex is UnknownEngineVersionException)
        {
            dict["error"] = EngineVersionService.SelectionHint;
            dict["code"] = "engine_version_required";
            dict["nextTool"] = "set_engine_version";
            dict["guideUri"] = WorkflowGuides.StartUri;
        }

        return JsonSerializer.Serialize(dict, JsonOptions);
    }

    public static object? ConvertPropertyToValue(PropertyData? prop)
    {
        if (prop == null) return null;

        return prop switch
        {
            BoolPropertyData boolProp => boolProp.Value,
            BytePropertyData byteProp => byteProp.ByteType == BytePropertyType.Byte ? byteProp.Value : byteProp.EnumValue?.ToString(),
            IntPropertyData intProp => intProp.Value,
            Int8PropertyData int8Prop => int8Prop.Value,
            Int16PropertyData int16Prop => int16Prop.Value,
            Int64PropertyData int64Prop => int64Prop.Value,
            UInt16PropertyData uInt16Prop => uInt16Prop.Value,
            UInt32PropertyData uInt32Prop => uInt32Prop.Value,
            UInt64PropertyData uInt64Prop => uInt64Prop.Value,
            FloatPropertyData floatProp => floatProp.Value,
            DoublePropertyData doubleProp => doubleProp.Value,
            StrPropertyData strProp => strProp.Value?.ToString(),
            Utf8StrPropertyData utf8StrProp => utf8StrProp.Value?.ToString(),
            NamePropertyData nameProp => nameProp.Value?.ToString(),
            EnumPropertyData enumProp => enumProp.Value?.ToString(),
            TextPropertyData textProp => textProp.CultureInvariantString?.ToString() ?? textProp.Value?.ToString(),
            ObjectPropertyData objProp => new { index = objProp.Value.Index, isImport = objProp.Value.IsImport(), isExport = objProp.Value.IsExport() },
            SetPropertyData setProp => setProp.Value?.Select(ConvertPropertyToValue).ToList(),
            ArrayPropertyData arrayProp => arrayProp.Value?.Select(ConvertPropertyToValue).ToList(),
            StructPropertyData structProp => structProp.Value?.Select(p => new
            {
                name = p.Name?.ToString(),
                type = p.PropertyType?.ToString(),
                value = ConvertPropertyToValue(p)
            }).ToList(),
            MapPropertyData mapProp => mapProp.Value?.Select(kvp => new
            {
                key = ConvertPropertyToValue(kvp.Key),
                value = ConvertPropertyToValue(kvp.Value)
            }).ToList(),
            _ => prop.ToString()
        };
    }

    public static PropertyData CreatePropertyData(
        string propertyType,
        FName name,
        JsonElement value,
        UAsset asset)
    {
        return MCP_UAsset_Toolkit.Source.Services.PrimitivePropertyService.Create(propertyType, name, value, asset);
    }
}
