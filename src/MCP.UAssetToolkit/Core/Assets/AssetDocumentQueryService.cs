using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace MCP_UAsset_Toolkit.Source.Services;

public sealed record DocumentQueryEntry(
    [property: JsonPropertyName("pointer")] string Pointer,
    [property: JsonPropertyName("pointerTruncated")] bool PointerTruncated,
    [property: JsonPropertyName("leftExists")] bool LeftExists,
    [property: JsonPropertyName("leftValue")] string? LeftValue,
    [property: JsonPropertyName("leftTruncated")] bool LeftTruncated,
    [property: JsonPropertyName("rightExists")] bool? RightExists = null,
    [property: JsonPropertyName("rightValue")] string? RightValue = null,
    [property: JsonPropertyName("rightTruncated")] bool RightTruncated = false);
public sealed record DocumentQueryPage(IReadOnlyList<DocumentQueryEntry> Entries, int TotalCount, int Offset, int Limit, bool HasMore);

/// <summary>Read-only, paginated searches and comparisons of asset document leaves.</summary>
public static class AssetDocumentQueryService
{
    private const int MaxValueCharacters = 256;
    private const int MaxPointerCharacters = 2048;

    public static DocumentQueryPage Search(string filePath, string query = "", string pointer = "", int offset = 0, int limit = 100) =>
        AssetSessionService.ExecuteOperation(() =>
        {
            var root = AssetDocumentService.ParseSerializedAsset(AssetSessionService.GetOrLoadSession(filePath).Asset);
            var node = AssetDocumentService.Resolve(root, AssetDocumentService.ParsePointer(pointer), pointer);
            return SearchDocument(node, query, pointer, offset, limit);
        });

    public static DocumentQueryPage Compare(string leftFilePath, string rightFilePath, string query = "", int offset = 0, int limit = 100) =>
        AssetSessionService.ExecuteOperation(() =>
        {
            var left = AssetDocumentService.ParseSerializedAsset(AssetSessionService.GetOrLoadSession(leftFilePath).Asset);
            var right = AssetDocumentService.ParseSerializedAsset(AssetSessionService.GetOrLoadSession(rightFilePath).Asset);
            return CompareDocuments(left, right, query, offset, limit);
        });

    public static DocumentQueryPage SearchDocument(JsonNode? node, string query = "", string pointer = "", int offset = 0, int limit = 100) =>
        Page(Leaves(pointer, node), query, offset, limit);

    public static DocumentQueryPage CompareDocuments(JsonNode? left, JsonNode? right, string query = "", int offset = 0, int limit = 100) =>
        Page(Differences(new("", true, left, true, right)), query, offset, limit);

    private readonly record struct Candidate(string Path, bool HasLeft, JsonNode? Left, bool? HasRight = null, JsonNode? Right = null)
    {
        public bool Matches(string query) =>
            Path.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            (HasLeft && Contains(Left, query)) ||
            (HasRight == true && Contains(Right, query));

        private static bool Contains(JsonNode? node, string query)
        {
            if (node is JsonValue value && value.TryGetValue<string>(out var text) &&
                text.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
            return Render(node).Contains(query, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static DocumentQueryPage Page(IEnumerable<Candidate> items, string query, int offset, int limit)
    {
        Validate(query, offset, limit);
        List<DocumentQueryEntry> matches = [with(capacity: limit)];
        var total = 0;
        foreach (var item in items)
        {
            if (!item.Matches(query)) continue;
            if (total >= offset && matches.Count < limit)
                matches.Add(Entry(item.Path, item.HasLeft, item.Left, item.HasRight, item.Right));
            total++;
        }
        return new(matches, total, offset, limit, offset + matches.Count < total);
    }

    private static IEnumerable<Candidate> Leaves(string path, JsonNode? node)
    {
        if (node is JsonObject obj)
            return obj.SelectMany(pair => Leaves(Child(path, pair.Key), pair.Value));
        if (node is JsonArray array)
            return array.SelectMany((value, i) => Leaves(ArrayPath(path, i), value));
        return [new(path, true, node)];
    }

    private static IEnumerable<Candidate> Differences(Candidate item)
    {
        if (item.Left is JsonObject left && item.Right is JsonObject right)
        {
            var keys = left.Select(p => p.Key).Union(right.Select(p => p.Key), StringComparer.Ordinal);
            return keys.Order(StringComparer.Ordinal).SelectMany(key =>
            {
                var hasLeft = left.TryGetPropertyValue(key, out var l);
                var hasRight = right.TryGetPropertyValue(key, out var r);
                return Differences(new(Child(item.Path, key), hasLeft, l, hasRight, r));
            });
        }
        if (item.Left is JsonArray a && item.Right is JsonArray b)
            return Enumerable.Range(0, Math.Max(a.Count, b.Count)).SelectMany(i =>
                Differences(new(ArrayPath(item.Path, i), i < a.Count, i < a.Count ? a[i] : null, i < b.Count, i < b.Count ? b[i] : null)));

        return item.HasLeft == item.HasRight && JsonNode.DeepEquals(item.Left, item.Right) ? [] : [item];
    }

    private static string ArrayPath(string path, int index) =>
        path + "/" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static DocumentQueryEntry Entry(string path, bool leftExists, JsonNode? left, bool? rightExists = null, JsonNode? right = null)
    {
        var leftRaw = leftExists ? Render(left) : null;
        var rightRaw = rightExists == true ? Render(right) : null;
        return new(Clip(path, MaxPointerCharacters), path.Length > MaxPointerCharacters, leftExists,
            leftRaw == null ? null : Clip(leftRaw, MaxValueCharacters), leftRaw?.Length > MaxValueCharacters,
            rightExists, rightRaw == null ? null : Clip(rightRaw, MaxValueCharacters), rightRaw?.Length > MaxValueCharacters);
    }
    private static string Render(JsonNode? node) => node switch { JsonObject => "{...}", JsonArray => "[...]", null => "null", _ => node.ToJsonString() };
    private static string Clip(string value, int max) => value.Length > max ? value[..max] : value;
    private static string Child(string path, string token) => path + "/" + token.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    private static void Validate(string query, int offset, int limit)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        if (limit is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(limit));
    }
}
