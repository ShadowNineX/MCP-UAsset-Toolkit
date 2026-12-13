using System.ComponentModel;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using ModelContextProtocol.Server;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.UnrealTypes;

namespace MCP_UAsset_Toolkit.Source.Tools;

[McpServerToolType]
public static class AssetDataTools
{
    [McpServerTool, Description("Read and parse a .uasset file to access its structure")]
    public static Task<string> ReadAssetAsync(
        [Description("Full path to the .uasset file")]
        string filePath)
    {
        return ToolHelpers.ExecuteAsync(() => {
            var session = AssetSessionService.GetOrLoadSession(filePath);
            var asset = session.Asset;

            return ToolHelpers.FormatSuccess(new
            {
                filePath = session.FilePath,
                engineVersion = session.EngineVersion.ToString(),
                objectVersion = asset.ObjectVersion.ToString(),
                packageFlags = asset.PackageFlags.ToString(),
                exportCount = asset.Exports.Count,
                importCount = asset.Imports.Count,
                isDirty = session.IsDirty
            });
        });
    }

    [McpServerTool, Description("Get general information about a .uasset file")]
    public static Task<string> GetGeneralInfoAsync(
        [Description("Full path to the .uasset file")]
        string filePath)
    {
        return ToolHelpers.ExecuteAsync(() => {
            var session = AssetSessionService.GetOrLoadSession(filePath);
            var asset = session.Asset;

            return ToolHelpers.FormatSuccess(new
            {
                legacyFileVersion = asset.LegacyFileVersion,
                isUnversioned = asset.IsUnversioned,
                fileVersionLicenseeUE = asset.FileVersionLicenseeUE,
                packageGuid = asset.PackageGuid.ToString(),
                packageFlags = asset.PackageFlags.ToString(),
                packageSource = asset.PackageSource,
                folderName = asset.FolderName?.ToString() ?? "None",
                isDirty = session.IsDirty
            });
        });
    }

    [McpServerTool, Description("List all exports in a .uasset file. For large assets use search_exports with an empty query and pagination.")]
    public static Task<string> ListExportsAsync(
        [Description("Full path to the .uasset file")]
        string filePath)
    {
        return ToolHelpers.ExecuteAsync(() => {
            var session = AssetSessionService.GetOrLoadSession(filePath);
            var asset = session.Asset;

            var exports = asset.Exports.Select((export, index) => new
            {
                index = index + 1,
                objectName = export.ObjectName.ToString(),
                outerIndex = export.OuterIndex.Index,
                classIndex = export.ClassIndex?.Index ?? 0,
                className = ResolveClassName(asset, export.ClassIndex),
                superIndex = export.SuperIndex.Index,
                templateIndex = export.TemplateIndex.Index,
                exportType = export.GetType().Name,
                objectFlags = export.ObjectFlags.ToString(),
                serialSize = export.SerialSize,
                serialOffset = export.SerialOffset,
                export.bForcedExport,
                export.bNotForClient,
                export.bNotForServer,
                packageGuid = export.PackageGuid.ToString(),
                isInheritedInstance = export.IsInheritedInstance,
                packageFlags = export.PackageFlags.ToString(),
                export.bNotAlwaysLoadedForEditorGame,
                export.bIsAsset,
                generatePublicHash = export.GeneratePublicHash,
                serializationBeforeSerializationDependencies = export.SerializationBeforeSerializationDependencies.Count,
                createBeforeSerializationDependencies = export.CreateBeforeSerializationDependencies.Count,
                serializationBeforeCreateDependencies = export.SerializationBeforeCreateDependencies.Count,
                createBeforeCreateDependencies = export.CreateBeforeCreateDependencies.Count
            }).ToList();

            return ToolHelpers.FormatSuccess(new
            {
                count = exports.Count,
                exports
            });
        });
    }

    [McpServerTool, Description("List all imports in a .uasset file. For large assets use search_imports with an empty query and pagination.")]
    public static Task<string> ListImportsAsync(
        [Description("Full path to the .uasset file")]
        string filePath)
    {
        return ToolHelpers.ExecuteAsync(() => {
            var session = AssetSessionService.GetOrLoadSession(filePath);
            var asset = session.Asset;

            var imports = asset.Imports.Select((import, index) => new
            {
                index = index + 1,
                classPackage = import.ClassPackage.ToString(),
                className = import.ClassName.ToString(),
                outerIndex = import.OuterIndex.Index,
                objectName = import.ObjectName.ToString(),
                packageName = import.PackageName?.ToString(),
                import.bImportOptional
            }).ToList();

            return ToolHelpers.FormatSuccess(new
            {
                count = imports.Count,
                imports
            });
        });
    }

    [McpServerTool, Description("List all custom versions in a .uasset file")]
    public static Task<string> ListCustomVersionsAsync(
        [Description("Full path to the .uasset file")]
        string filePath)
    {
        return ToolHelpers.ExecuteAsync(() => {
            var session = AssetSessionService.GetOrLoadSession(filePath);
            var asset = session.Asset;

            if (asset.CustomVersionContainer == null || asset.CustomVersionContainer.Count == 0)
            {
                return ToolHelpers.FormatSuccess(new
                {
                    count = 0,
                    customVersions = Array.Empty<object>()
                });
            }

            var customVersions = asset.CustomVersionContainer.Select(cv => new
            {
                friendlyName = cv.FriendlyName ?? CustomVersion.GetCustomVersionFriendlyNameFromGuid(cv.Key),
                version = cv.Version,
                key = cv.Key.ToString(),
                name = cv.Name?.ToString()
            }).ToList();

            return ToolHelpers.FormatSuccess(new
            {
                count = customVersions.Count,
                customVersions
            });
        });
    }

    [McpServerTool, Description("Get the name map (string table) from a .uasset file. For large assets use search_name_map with an empty query and pagination.")]
    public static Task<string> GetNameMapAsync(
        [Description("Full path to the .uasset file")]
        string filePath)
    {
        return ToolHelpers.ExecuteAsync(() => {
            var session = AssetSessionService.GetOrLoadSession(filePath);
            var asset = session.Asset;
            var nameMap = asset.GetNameMapIndexList();

            var nameEntries = nameMap.Select((name, index) => new
            {
                index,
                name = name?.Value ?? "null",
                encoding = name?.Encoding?.WebName ?? "unknown"
            }).ToList();

            return ToolHelpers.FormatSuccess(new
            {
                count = nameEntries.Count,
                names = nameEntries
            });
        });
    }

    [McpServerTool, Description("Get detailed data for a specific export by index (1-based)")]
    public static Task<string> GetExportDataAsync(
        [Description("Full path to the .uasset file")]
        string filePath,
        [Description("Export index (1-based)")]
        int exportIndex)
    {
        return ToolHelpers.ExecuteAsync(() => {
            var session = AssetSessionService.GetOrLoadSession(filePath);
            var asset = session.Asset;

            if (exportIndex < 1 || exportIndex > asset.Exports.Count)
            {
                return ToolHelpers.FormatError($"Export index {exportIndex} out of range (1-{asset.Exports.Count})");
            }

            var export = asset.Exports[exportIndex - 1];

            var exportData = new
            {
                index = exportIndex,
                objectName = export.ObjectName.ToString(),
                classIndex = export.ClassIndex?.Index ?? 0,
                className = ResolveClassName(asset, export.ClassIndex),
                exportType = export.GetType().Name,
                serialSize = export.SerialSize,
                serialOffset = export.SerialOffset,
                export.bForcedExport,
                export.bNotForClient,
                export.bNotForServer,
                properties = export is NormalExport normalExport
                    ? normalExport.Data?.Select(prop => new
                    {
                        name = prop.Name.ToString(),
                        propertyType = prop.PropertyType.ToString(),
                        value = ToolHelpers.ConvertPropertyToValue(prop)
                    }).ToList()
                    : null
            };

            return ToolHelpers.FormatSuccess(exportData);
        });
    }

    [McpServerTool, Description("Search the name map by substring or regular expression")]
    public static Task<string> SearchNameMapAsync(
        [Description("Full path to the .uasset file")]
        string filePath,
        [Description("Search query string")]
        string query,
        [Description("Zero-based offset into matching entries")]
        int offset = 0,
        [Description("Maximum results to return (1-1000)")]
        int limit = 100,
        [Description("Interpret the query as a regular expression")]
        bool useRegex = false)
    {
        return ToolHelpers.ExecuteAsync(() => {
            var session = AssetSessionService.GetOrLoadSession(filePath);
            var nameMap = session.Asset.GetNameMapIndexList();

            var candidates = nameMap
                .Select((name, index) => new { index, value = name?.Value ?? string.Empty });

            var results = AssetSearch.Search(candidates, query, static candidate => new[] { candidate.value }, offset, limit, useRegex);

            return ToolHelpers.FormatSuccess(new
            {
                count = results.Matches.Count,
                matches = results.Matches,
                query,
                totalCount = results.TotalCount,
                offset = results.Offset,
                limit = results.Limit,
                hasMore = results.HasMore
            });
        });
    }

    [McpServerTool, Description("Search imports by object name, class name, or class package")]
    public static Task<string> SearchImportsAsync(
        [Description("Full path to the .uasset file")]
        string filePath,
        [Description("Search query string")]
        string query,
        [Description("Zero-based offset into matching entries")]
        int offset = 0,
        [Description("Maximum results to return (1-1000)")]
        int limit = 100,
        [Description("Interpret the query as a regular expression")]
        bool useRegex = false)
    {
        return ToolHelpers.ExecuteAsync(() => {
            var session = AssetSessionService.GetOrLoadSession(filePath);
            var asset = session.Asset;

            var candidates = asset.Imports
                .Select((imp, index) => new
                {
                    index = index + 1,
                    objectName = imp.ObjectName.ToString(),
                    className = imp.ClassName.ToString(),
                    classPackage = imp.ClassPackage.ToString(),
                    outerIndex = imp.OuterIndex.Index
                });

            var results = AssetSearch.Search(
                candidates,
                query,
                static candidate => new[] { candidate.objectName, candidate.className, candidate.classPackage },
                offset,
                limit,
                useRegex);

            return ToolHelpers.FormatSuccess(new
            {
                count = results.Matches.Count,
                matches = results.Matches,
                query,
                totalCount = results.TotalCount,
                offset = results.Offset,
                limit = results.Limit,
                hasMore = results.HasMore
            });
        });
    }

    [McpServerTool, Description("Search exports by object name or class name")]
    public static Task<string> SearchExportsAsync(
        [Description("Full path to the .uasset file")]
        string filePath,
        [Description("Search query string")]
        string query,
        [Description("Zero-based offset into matching entries")]
        int offset = 0,
        [Description("Maximum results to return (1-1000)")]
        int limit = 100,
        [Description("Interpret the query as a regular expression")]
        bool useRegex = false)
    {
        return ToolHelpers.ExecuteAsync(() => {
            var session = AssetSessionService.GetOrLoadSession(filePath);
            var asset = session.Asset;

            var candidates = asset.Exports
                .Select((exp, index) => new
                {
                    index = index + 1,
                    objectName = exp.ObjectName.ToString(),
                    classIndex = exp.ClassIndex?.Index ?? 0,
                    className = ResolveClassName(asset, exp.ClassIndex),
                    exportType = exp.GetType().Name
                });

            var results = AssetSearch.Search(
                candidates,
                query,
                static candidate => new[] { candidate.objectName, candidate.className },
                offset,
                limit,
                useRegex);

            return ToolHelpers.FormatSuccess(new
            {
                count = results.Matches.Count,
                matches = results.Matches,
                query,
                totalCount = results.TotalCount,
                offset = results.Offset,
                limit = results.Limit,
                hasMore = results.HasMore
            });
        });
    }

    private static string ResolveClassName(UAsset asset, FPackageIndex? classIndex)
    {
        const string unresolved = "Unresolved";
        var index = classIndex?.Index ?? 0;
        if (index == 0) return "Class";
        if (index < 0)
        {
            var importIndex = -(long)index - 1;
            return importIndex < asset.Imports.Count
                ? asset.Imports[(int)importIndex].ObjectName?.ToString() ?? unresolved
                : unresolved;
        }
        var exportIndex = (long)index - 1;
        return exportIndex < asset.Exports.Count
            ? asset.Exports[(int)exportIndex].ObjectName?.ToString() ?? unresolved
            : unresolved;
    }
}
