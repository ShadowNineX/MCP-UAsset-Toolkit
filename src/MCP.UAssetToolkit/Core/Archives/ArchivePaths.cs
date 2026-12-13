using CUE4Parse.FileProvider.Objects;
using MCP_UAsset_Toolkit.Source.Models;

namespace MCP_UAsset_Toolkit.Source.Services;

/// <summary>Resolves Unreal virtual paths against the files actually mounted in a provider.</summary>
internal static class ArchivePaths
{
    private const string GamePrefix = "Game/";

    internal static string Normalize(string virtualPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(virtualPath);
        var path = virtualPath.Trim().Replace('\\', '/');
        // A class-qualified UE object literal is unambiguous even if object and package names differ.
        var quote = path.IndexOf('\'');
        if (quote > 0 && path.EndsWith('\'') && quote < path.Length - 1)
        {
            path = path[(quote + 1)..^1];
            var dot = path.LastIndexOf('.');
            if (dot > path.LastIndexOf('/')) path = path[..dot];
        }
        path = path.Trim('/');
        if (path.Split('/').Any(part => part is "." or ".."))
            throw new ArgumentException("Virtual paths cannot contain traversal segments.", nameof(virtualPath));
        return path;
    }

    internal static bool TryFindFile(ArchiveSession session, string virtualPath, out GameFile? file)
    {
        var path = Normalize(virtualPath);
        file = null;
        if (path.Length == 0 || path.Equals("Game", StringComparison.OrdinalIgnoreCase) ||
            virtualPath.TrimEnd()[^1] is '/' or '\\') return false;

        // Prefer exact files, including sidecars. Foo.uexp must never resolve to Foo.uasset.
        if (session.Provider.Files.TryGetValue(path, out file)) return true;

        var matches = new Dictionary<string, GameFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in ExpandPackageNames(path))
        {
            if (session.Provider.Files.TryGetValue(candidate, out var direct))
                matches.TryAdd(direct.Path, direct);

            if (!candidate.StartsWith(GamePrefix, StringComparison.OrdinalIgnoreCase)) continue;
            var suffix = candidate[GamePrefix.Length..];
            if (GamePaths(session).TryGetValue(suffix, out var aliases))
                foreach (var mounted in aliases)
                    matches.TryAdd(mounted.Path, mounted);
        }

        if (matches.Count > 1)
            throw new InvalidOperationException($"Virtual path '{virtualPath}' matches multiple mounted files. Use the complete mounted path.");
        if (matches.Count == 0) return TryProviderPath(session, virtualPath, path, out file);
        file = matches.Values.Single();
        return true;
    }

    private static bool TryProviderPath(ArchiveSession session, string virtualPath, string path, out GameFile? file)
    {
        file = null;
        // Keep CUE4Parse plugin resolution while protecting requests for physical file extensions.
        try
        {
            if (!session.Provider.TryGetGameFile(virtualPath, out var upstream)) return false;
            if (!IsPackageReference(path) &&
                !Path.GetFileName(upstream.Path).Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)) return false;
            file = upstream;
            return true;
        }
        catch (IndexOutOfRangeException)
        {
            return false;
        }
    }

    internal static IEnumerable<string> FindPackagesInDirectory(ArchiveSession session, string virtualPath)
    {
        var path = Normalize(virtualPath);
        var gameRoot = IsGamePath(session, path);
        var suffix = gameRoot ? path["Game".Length..].TrimStart('/') : "";
        session.PackagePaths ??= SortedFiles(session).Where(file => session.Provider.Files[file].IsUePackage).ToArray();
        var prefix = (gameRoot ? suffix : path) + "/";
        if (path.Length == 0) return session.PackagePaths;
        if (!gameRoot) return session.PackagePaths.Where(file => file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        return session.PackagePaths.Where(file => IsGamePackage(file, prefix));
    }

    private static bool IsGamePackage(string path, string prefix)
    {
        var start = GameRelativeStart(path);
        return start >= 0 && (prefix.Length == 1 || path.AsSpan(start).StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    internal static string[] SortedFiles(ArchiveSession session) => session.FilePaths ??= session.Provider.Files.Keys
        .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ThenBy(path => path, StringComparer.Ordinal).ToArray();

    internal static (string[] Items, int Total) Page(IEnumerable<string> paths, string? query, int offset, int limit)
    {
        if (string.IsNullOrWhiteSpace(query) && paths is string[] sorted)
            return (sorted.Skip(offset).Take(limit).ToArray(), sorted.Length);

        var matches = new List<string>(limit);
        var total = 0;
        foreach (var path in paths)
        {
            if (!string.IsNullOrWhiteSpace(query) && !path.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            if (total++ >= offset && matches.Count < limit) matches.Add(path);
        }
        return (matches.ToArray(), total);
    }

    // A project may itself be named Game. Its mounted Game/Content path is already complete.
    private static bool IsGamePath(ArchiveSession session, string path)
    {
        if (path.Equals("Game", StringComparison.OrdinalIgnoreCase)) return true;
        if (!path.StartsWith(GamePrefix, StringComparison.OrdinalIgnoreCase)) return false;
        if (!path.Equals("Game/Content", StringComparison.OrdinalIgnoreCase) &&
            !path.StartsWith("Game/Content/", StringComparison.OrdinalIgnoreCase)) return true;
        var prefix = path + "/";
        return !SortedFiles(session).Any(file => file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    internal static bool DirectoryExists(ArchiveSession session, string virtualPath)
    {
        var path = Normalize(virtualPath);
        if (path.Length == 0 || path.Equals("Game", StringComparison.OrdinalIgnoreCase)) return true;
        if (IsGamePath(session, path))
        {
            var prefix = path[GamePrefix.Length..] + "/";
            return GamePaths(session).Keys.Any(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }
        return session.Provider.Files.Keys.Any(key => key.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase));
    }

    private static Dictionary<string, List<GameFile>> GamePaths(ArchiveSession session)
    {
        if (session.GamePaths is not null) return session.GamePaths;
        var index = new Dictionary<string, List<GameFile>>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in session.Provider.Files.Values)
        {
            var start = GameRelativeStart(file.Path);
            if (start < 0) continue;
            var path = file.Path[start..];
            if (!index.TryGetValue(path, out var list))
            {
                list = [];
                index[path] = list;
            }
            list.Add(file);
        }
        session.GamePaths = index;
        return index;
    }

    private static int GameRelativeStart(string path)
    {
        var slash = path.IndexOf('/');
        if (slash < 1 || path.StartsWith("Engine/", StringComparison.OrdinalIgnoreCase)) return -1;
        const string prefix = "/Content/";
        return path.AsSpan(slash).StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? slash + prefix.Length : -1;
    }

    private static bool IsPackageReference(string path)
    {
        var leaf = path.AsSpan(path.LastIndexOf('/') + 1);
        var dot = leaf.LastIndexOf('.');
        if (dot < 0) return true;
        var suffix = leaf[(dot + 1)..];
        if (suffix.EndsWith("_C", StringComparison.OrdinalIgnoreCase)) suffix = suffix[..^2];
        return dot > 0 && suffix.Equals(leaf[..dot], StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> ExpandPackageNames(string path)
    {
        yield return path;
        if (!IsPackageReference(path)) yield break;

        var slash = path.LastIndexOf('/');
        var dot = path.LastIndexOf('.');
        if (dot > slash) path = path[..dot];
        yield return path + ".uasset";
        yield return path + ".umap";
    }
}
