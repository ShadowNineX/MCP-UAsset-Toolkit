using System.Text.Json;
using UAssetAPI;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

namespace MCP_UAsset_Toolkit.Source.Services;

/// <summary>Creates and updates supported scalar properties without discarding existing metadata.</summary>
public static class PrimitivePropertyService
{
    public static string NormalizeType(string type)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        var name = type.Trim();
        if (name.EndsWith("PropertyData", StringComparison.OrdinalIgnoreCase)) name = name[..^12];
        else if (name.EndsWith("Property", StringComparison.OrdinalIgnoreCase)) name = name[..^8];
        return name.ToLowerInvariant();
    }

    public static PropertyData Create(string type, FName name, JsonElement value, UAsset asset, bool dummyNames = false)
    {
        PropertyData property = NormalizeType(type) switch
        {
            "bool" => new BoolPropertyData(name), "byte" => new BytePropertyData(name),
            "int" => new IntPropertyData(name), "int8" => new Int8PropertyData(name),
            "int16" => new Int16PropertyData(name), "int64" => new Int64PropertyData(name),
            "uint16" => new UInt16PropertyData(name), "uint32" => new UInt32PropertyData(name),
            "uint64" => new UInt64PropertyData(name), "float" => new FloatPropertyData(name),
            "double" => new DoublePropertyData(name), "str" => new StrPropertyData(name),
            "utf8str" => new Utf8StrPropertyData(name), "name" => new NamePropertyData(name),
            "text" => new TextPropertyData(name), "enum" => new EnumPropertyData(name),
            "object" => new ObjectPropertyData(name),
            _ => throw new NotSupportedException($"Property type '{type}' is not supported for dynamic creation directly. Consider JSON import or edit.")
        };
        if (property is BytePropertyData b) b.ByteType = value.ValueKind == JsonValueKind.String ? BytePropertyType.FName : BytePropertyType.Byte;
        SetValue(property, value, asset, dummyNames);
        return property;
    }

    public static bool IsSupported(PropertyData property) => property is BoolPropertyData or BytePropertyData or IntPropertyData or Int8PropertyData or Int16PropertyData or Int64PropertyData or UInt16PropertyData or UInt32PropertyData or UInt64PropertyData or FloatPropertyData or DoublePropertyData or StrPropertyData or Utf8StrPropertyData or NamePropertyData or TextPropertyData or EnumPropertyData or ObjectPropertyData;

    public static void SetValue(PropertyData property, JsonElement value, UAsset asset, bool dummyNames = false)
    {
        FName NameValue() => dummyNames ? FName.DefineDummy(asset, RequireString(value)) : FName.FromString(asset, RequireString(value));
        switch (property)
        {
            case BoolPropertyData p: p.Value = value.GetBoolean(); break;
            case IntPropertyData p: p.Value = value.GetInt32(); break;
            case Int8PropertyData p: p.Value = value.GetSByte(); break;
            case Int16PropertyData p: p.Value = value.GetInt16(); break;
            case Int64PropertyData p: p.Value = value.GetInt64(); break;
            case UInt16PropertyData p: p.Value = value.GetUInt16(); break;
            case UInt32PropertyData p: p.Value = value.GetUInt32(); break;
            case UInt64PropertyData p: p.Value = value.GetUInt64(); break;
            case FloatPropertyData p: p.Value = value.GetSingle(); break;
            case DoublePropertyData p: p.Value = value.GetDouble(); break;
            case StrPropertyData p: p.Value = FString.FromString(RequireString(value)); break;
            case Utf8StrPropertyData p: p.Value = FString.FromString(RequireString(value)); break;
            case NamePropertyData p: p.Value = NameValue(); break;
            case EnumPropertyData p: p.Value = NameValue(); break;
            case BytePropertyData p when p.ByteType == BytePropertyType.Byte: p.Value = value.GetByte(); break;
            case BytePropertyData p when p.ByteType == BytePropertyType.FName: p.EnumValue = NameValue(); break;
            case TextPropertyData p: SetTextValue(p, value); break;
            case ObjectPropertyData p: p.Value = new FPackageIndex(ObjectIndex(value)); break;
            default: throw new NotSupportedException($"Property type '{property.GetType().Name}' is not supported for primitive updates.");
        }
    }

    private static string RequireString(JsonElement value) => value.GetString() ?? throw new ArgumentException("Value must be a JSON string.");
    private static int ObjectIndex(JsonElement value) => value.ValueKind == JsonValueKind.Object
        ? value.GetProperty("index").GetInt32() : value.GetInt32();

    private static void SetTextValue(TextPropertyData property, JsonElement value)
    {
        var source = FString.FromString(RequireString(value));
        switch (property.HistoryType)
        {
            case TextHistoryType.Base:
            case TextHistoryType.None: property.CultureInvariantString = source; break;
            case TextHistoryType.RawText: property.Value = source; break;
            default: throw new NotSupportedException($"Text history '{property.HistoryType}' is not supported for direct edits. Use patch_asset_document for complex FText history.");
        }
    }
}
