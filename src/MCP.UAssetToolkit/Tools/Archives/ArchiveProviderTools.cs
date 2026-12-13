using System.ComponentModel;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using ModelContextProtocol.Server;

namespace MCP_UAsset_Toolkit.Source.Tools;

[McpServerToolType]
public static class ArchiveProviderTools
{
    [McpServerTool, Description("List CUE4Parse game and engine version identifiers, optionally filtered by name. If a title has no profile, use its known engine version. Results are paginated.")]
    public static Task<string> ListArchiveGamesAsync(string? query = null, int offset = 0, int limit = 100) => ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(ArchiveProviderService.ListGames(query, offset, limit)));

    [McpServerTool, Description("List CUE4Parse language identifiers supported by the installed provider.")]
    public static Task<string> ListArchiveLanguagesAsync() => ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(ArchiveProviderService.ListLanguages()));

    [McpServerTool, Description("Get the archive provider's current culture, available cultures and loaded localization namespace count.")]
    public static Task<string> GetArchiveLocalizationInfoAsync(string sessionId) => ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(ArchiveProviderService.GetLocalizationInfo(sessionId)));

    [McpServerTool, Description("Load a named CUE4Parse language from mounted localization resources into an archive session. Resource count and total size are bounded.")]
    public static Task<string> LoadArchiveLocalizationAsync(string sessionId, string language) => ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(ArchiveProviderService.LoadLocalization(sessionId, language)));

    [McpServerTool, Description("Resolve a CUE4Parse virtual path against an open archive session and report its normalized and mounted paths.")]
    public static Task<string> ResolveArchivePathAsync(string sessionId, string virtualPath) => ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(ArchiveProviderService.ResolvePath(sessionId, virtualPath)));

    [McpServerTool, Description("Read a page of a virtual file as base64. The source file must be at most 4 MiB; each page is at most 262144 bytes.")]
    public static Task<string> ReadArchiveFileBytesAsync(string sessionId, string virtualPath, int offset = 0, int length = 65536) => ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(ArchiveProviderService.ReadFileBytes(sessionId, virtualPath, offset, length)));

    [McpServerTool, Description("Get package format, import and export counts, name count, and loading status for one mounted Unreal package.")]
    public static Task<string> GetArchivePackageDetailsAsync(string sessionId, string virtualPath) => ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(ArchiveProviderService.GetPackageDetails(sessionId, virtualPath)));

    [McpServerTool, Description("List Unreal package imports. Legacy imports include class and outer metadata; IoStore imports include their encoded object index and type. Results are paginated.")]
    public static Task<string> ListArchivePackageImportsAsync(string sessionId, string virtualPath, int offset = 0, int limit = 100) => ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(ArchiveProviderService.ListImports(sessionId, virtualPath, offset, limit)));

    [McpServerTool, Description("List a package's zero-based name map or enumerate package paths under a mounted directory such as / or /Game. query filters directory package paths. Results are paginated.")]
    public static Task<string> ListArchivePackageNamesAsync(string sessionId, string virtualPath, int offset = 0, int limit = 100, string? query = null) => ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(ArchiveProviderService.ListNames(sessionId, virtualPath, offset, limit, query)));

    [McpServerTool, Description("Look up a key in localization data already loaded by an archive provider; return the supplied fallback when missing.")]
    public static Task<string> GetArchiveLocalizedStringAsync(string sessionId, string namespaceName, string key, string fallback = "") => ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(ArchiveProviderService.GetLocalization(sessionId, namespaceName, key, fallback)));
}
