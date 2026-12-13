using MCP_UAsset_Toolkit.Source.Models;
using Microsoft.Extensions.DependencyInjection;
using UAssetAPI;

namespace MCP_UAsset_Toolkit.Source.Services;

internal static class AnalysisRegistration
{
    // Resolve the session at call time so reloads, edits and engine changes stay visible.
    internal static IServiceCollection AddToolkitAnalysis(this IServiceCollection services) => services
        .AddSingleton<Func<string, UAsset>>(path => AssetSessionService.GetOrLoadSession(path).Asset)
        .AddSingleton<Func<string, ArchiveSession>>(ArchiveService.Get)
        .AddSingleton<KismetAnalysisService>()
        .AddSingleton<MaterialInspectionService>();
}
