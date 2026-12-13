using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.Versions;

namespace MCP_UAsset_Toolkit.Source.Services;

/// <summary>Bounded provider queries for an existing archive session.</summary>
public static class ArchiveProviderService
{
    private const int MaxFileBytes = 4 * 1024 * 1024;
    private const int MaxPageSize = 1000;

    public static object ListGames(string? query = null, int offset = 0, int limit = 100)
    {
        ArchiveQueryService.ValidatePage(offset, limit);
        var filter = ArchiveService.NormalizeProfile(query ?? "");
        var names = Enum.GetNames<EGame>().Where(name => name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
        var page = names.Skip(offset).Take(limit).ToArray();
        return new { count = page.Length, totalCount = names.Length, offset, limit, hasMore = page.Length > 0 && offset < names.Length - page.Length, games = page };
    }

    public static object ListLanguages() => new { languages = Enum.GetNames<ELanguage>() };

    public static object GetLocalizationInfo(string sessionId)
    {
        var session = ArchiveService.Get(sessionId);
        lock (session.SyncRoot)
        {
            session.ThrowIfDisposed();
            session.LastAccessedAt = DateTime.UtcNow;
            var localization = session.Provider.Internationalization;
            var cultures = localization.AvailableCultures.Take(MaxPageSize).ToArray();
            return new { culture = localization.Culture, availableCultures = cultures, truncated = localization.AvailableCultures.Count > cultures.Length, namespaceCount = localization.Count };
        }
    }

    public static object LoadLocalization(string sessionId, string language)
    {
        if (string.IsNullOrWhiteSpace(language) || !Enum.GetNames<ELanguage>().Any(name => name.Equals(language, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Language must be a named CUE4Parse language identifier.", nameof(language));
        var parsedLanguage = Enum.Parse<ELanguage>(language, ignoreCase: true);
        var session = ArchiveService.Get(sessionId);
        lock (session.SyncRoot)
        {
            session.ThrowIfDisposed();
            session.LastAccessedAt = DateTime.UtcNow;
            var resources = session.Provider.Files.Values.Where(file => file.Path.EndsWith(".locres", StringComparison.OrdinalIgnoreCase) || file.Path.EndsWith(".locmeta", StringComparison.OrdinalIgnoreCase)).Take(1001).ToArray();
            if (resources.Length > 1000 || resources.Any(file => file.Size < 0 || file.Size > 64L * 1024 * 1024) || resources.Sum(file => file.Size) > 64L * 1024 * 1024)
                throw new InvalidOperationException("Localization resources exceed the limit of 1000 files or 64 MiB.");
            var loaded = session.Provider.LoadLocalization(parsedLanguage, CancellationToken.None);
            return new { language = parsedLanguage.ToString(), loaded, culture = session.Provider.Internationalization.Culture };
        }
    }

    public static object ResolvePath(string sessionId, string virtualPath)
    {
        if (string.IsNullOrWhiteSpace(virtualPath)) throw new ArgumentException("Virtual path cannot be empty.", nameof(virtualPath));
        var session = ArchiveService.Get(sessionId);
        lock (session.SyncRoot)
        {
            session.ThrowIfDisposed();
            session.LastAccessedAt = DateTime.UtcNow;
            var normalizedPath = ArchivePaths.Normalize(virtualPath);
            var found = ArchivePaths.TryFindFile(session, virtualPath, out var file);
            return new { virtualPath, normalizedPath, found, resolvedPath = file?.Path };
        }
    }

    public static object ReadFileBytes(string sessionId, string virtualPath, int offset = 0, int length = 65536)
    {
        if (string.IsNullOrWhiteSpace(virtualPath)) throw new ArgumentException("Virtual path cannot be empty.", nameof(virtualPath));
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        if (length is < 1 or > 262144) throw new ArgumentOutOfRangeException(nameof(length), "length must be between 1 and 262144.");
        var session = ArchiveService.Get(sessionId);
        lock (session.SyncRoot)
        {
            session.ThrowIfDisposed();
            session.LastAccessedAt = DateTime.UtcNow;
            var file = ArchiveQueryService.RequireFile(session, virtualPath);
            if (file.Size < 0 || file.Size > MaxFileBytes) throw new InvalidOperationException($"Virtual file exceeds the {MaxFileBytes} byte read limit.");
            var data = session.Provider.SaveAsset(file);
            if (data.Length > MaxFileBytes) throw new InvalidOperationException($"Virtual file exceeds the {MaxFileBytes} byte read limit.");
            var start = Math.Min(offset, data.Length);
            var count = Math.Min(length, data.Length - start);
            return new { virtualPath = file.Path, totalBytes = data.Length, offset, count, hasMore = start + count < data.Length, base64 = Convert.ToBase64String(data, start, count) };
        }
    }

    public static object GetPackageDetails(string sessionId, string virtualPath)
    {
        var session = ArchiveService.Get(sessionId);
        lock (session.SyncRoot)
        {
            session.ThrowIfDisposed();
            session.LastAccessedAt = DateTime.UtcNow;
            var file = ArchiveQueryService.RequirePackageFile(session, virtualPath);
            var package = session.Provider.LoadPackage(file);
            var summary = package.Summary;
            return new { virtualPath = file.Path, package.Name, package.ArchiveName, package.ImportMapLength, package.ExportMapLength, nameCount = package.NameMap.Length, package.IsFullyLoaded, package.CanDeserialize, format = package switch { Package => "legacy", IoPackage => "iostore", _ => "other" },
                summary = summary is null ? null : new { fileVersion = summary.FileVersionUE.ToString(), flags = summary.PackageFlags.ToString(), summary.TotalHeaderSize, summary.bUnversioned, summary.PackageName } };
        }
    }

    public static object ListImports(string sessionId, string virtualPath, int offset = 0, int limit = 100)
    {
        ArchiveQueryService.ValidatePage(offset, limit);
        var session = ArchiveService.Get(sessionId);
        lock (session.SyncRoot)
        {
            session.ThrowIfDisposed();
            session.LastAccessedAt = DateTime.UtcNow;
            var file = ArchiveQueryService.RequirePackageFile(session, virtualPath);
            var package = session.Provider.LoadPackage(file);
            if (package is Package legacy)
            {
                var imports = legacy.ImportMap.Skip(offset).Take(limit).Select((entry, index) => new { index = offset + index + 1, objectName = entry?.ObjectName.ToString(), className = entry?.ClassName.ToString(), classPackage = entry?.ClassPackage.ToString(), packageName = entry?.PackageName.ToString(), outerIndex = entry?.OuterIndex?.Index, optional = entry?.ImportOptional }).ToArray();
                return new { virtualPath = file.Path, format = "legacy", count = imports.Length, totalCount = legacy.ImportMap.Length, offset, limit, hasMore = imports.Length > 0 && offset < legacy.ImportMap.Length - imports.Length, imports };
            }
            if (package is IoPackage io)
            {
                var imports = io.ImportMap.Skip(offset).Take(limit).Select((entry, index) => new { index = offset + index + 1, type = entry.Type.ToString(), entry.Value, entry.IsNull, entry.IsScriptImport, entry.IsPackageImport }).ToArray();
                return new { virtualPath = file.Path, format = "iostore", count = imports.Length, totalCount = io.ImportMap.Length, offset, limit, hasMore = imports.Length > 0 && offset < io.ImportMap.Length - imports.Length, imports };
            }
            throw new NotSupportedException("Import metadata is unavailable for this package format.");
        }
    }

    public static object ListNames(string sessionId, string virtualPath, int offset = 0, int limit = 100, string? query = null)
    {
        ArchiveQueryService.ValidatePage(offset, limit);
        var session = ArchiveService.Get(sessionId);
        lock (session.SyncRoot)
        {
            session.ThrowIfDisposed();
            session.LastAccessedAt = DateTime.UtcNow;
            if (!ArchivePaths.TryFindFile(session, virtualPath, out var file))
            {
                var packages = ArchivePaths.FindPackagesInDirectory(session, virtualPath);
                if (!ArchivePaths.DirectoryExists(session, virtualPath))
                    throw new FileNotFoundException($"Mounted package or directory not found: {virtualPath}. Use list_archive_files to find mounted paths.");
                var (page, totalCount) = ArchivePaths.Page(packages, query, offset, limit);
                return new { virtualPath, kind = "directory", count = page.Length, totalCount, offset, limit, hasMore = offset < totalCount - page.Length, nextOffset = offset + page.Length, packages = page };
            }
            if (!file!.IsUePackage) throw new InvalidOperationException($"Virtual file '{file.Path}' is not an Unreal package.");
            if (!string.IsNullOrWhiteSpace(query)) throw new ArgumentException("Query filters package paths in a directory. Omit query to read a package name map.", nameof(query));
            var package = session.Provider.LoadPackage(file);
            var names = package.NameMap.Skip(offset).Take(limit).Select((entry, index) => new { index = offset + index, name = entry.Name }).ToArray();
            return new { virtualPath = file.Path, kind = "package", count = names.Length, totalCount = package.NameMap.Length, offset, limit, hasMore = names.Length > 0 && offset < package.NameMap.Length - names.Length, names };
        }
    }

    public static object GetLocalization(string sessionId, string namespaceName, string key, string fallback = "")
    {
        if (string.IsNullOrWhiteSpace(namespaceName)) throw new ArgumentException("Namespace cannot be empty.", nameof(namespaceName));
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Key cannot be empty.", nameof(key));
        if (fallback.Length > 10000) throw new ArgumentOutOfRangeException(nameof(fallback));
        var session = ArchiveService.Get(sessionId);
        lock (session.SyncRoot)
        {
            session.ThrowIfDisposed();
            session.LastAccessedAt = DateTime.UtcNow;
            var localization = session.Provider.Internationalization;
            var found = localization.TryGetValue(namespaceName, out var entries) && entries.TryGetValue(key, out _);
            var value = found ? entries![key] : fallback;
            if (value.Length > 10000) throw new InvalidOperationException("Localized value exceeds the 10000 character response limit.");
            return new { namespaceName, key, found, value, culture = localization.Culture };
        }
    }

}
