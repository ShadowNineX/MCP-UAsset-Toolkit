using System.Text.Json;
using UAssetAPI;

namespace MCP_UAsset_Toolkit.Source.Services;

/// <summary>Validate type tags before passing external JSON to UAssetAPI's polymorphic reader.</summary>
internal static class AssetJsonMetadata
{
    private static readonly HashSet<string> AllowedTypes = BuildAllowedTypes();

    private static HashSet<string> BuildAllowedTypes()
    {
        var types = typeof(UAsset).Assembly.GetExportedTypes()
            .Where(type => !type.ContainsGenericParameters && !type.IsAbstract)
            .ToArray();
        // Newtonsoft also emits $type for concrete dictionaries, including searchable names and thumbnails.
        var dictionaries = types.SelectMany(type => type.GetFields())
            .Select(field => field.FieldType)
            .Where(type => type.IsConstructedGenericType && !type.ContainsGenericParameters &&
                (type.GetGenericTypeDefinition() == typeof(Dictionary<,>) || type.GetGenericTypeDefinition() == typeof(SortedDictionary<,>)));
        return types.Concat(dictionaries).Select(MetadataName).ToHashSet(StringComparer.Ordinal);
    }

    private static string MetadataName(Type type)
    {
        var name = type.FullName;
        if (type.IsConstructedGenericType)
        {
            var args = type.GenericTypeArguments.Select(argument => $"[{MetadataName(argument)}]");
            name = $"{type.GetGenericTypeDefinition().FullName}[{string.Join(',', args)}]";
        }
        return $"{name}, {type.Assembly.GetName().Name}";
    }

    internal static void Validate(string json)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Expected a UAssetAPI JSON object.");
        ValidateElement(document.RootElement);
    }

    private static void ValidateElement(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) ValidateElement(item);
        }
        if (element.ValueKind != JsonValueKind.Object) return;
        foreach (var property in element.EnumerateObject())
        {
            if (property.NameEquals("$type") && (property.Value.ValueKind != JsonValueKind.String ||
                !AllowedTypes.Contains(property.Value.GetString()!)))
                throw new InvalidOperationException("Unknown $type metadata. Import JSON exported by the matching UAssetAPI version.");
            ValidateElement(property.Value);
        }
    }
}
