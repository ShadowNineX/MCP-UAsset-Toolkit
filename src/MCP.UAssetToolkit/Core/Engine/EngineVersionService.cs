using UAssetAPI.UnrealTypes;

namespace MCP_UAsset_Toolkit.Source.Services;

public static class EngineVersionService
{
    internal const string SelectionHint =
        "Automatic detection could not determine the engine version. Use the project's UE major.minor or ask the user. " +
        "Call set_engine_version with version for this project or retry open_asset with options.engineVersion for one file. " +
        "Supply matching mappings if required. Do not guess or repeat auto.";

    private static EngineVersion? _currentVersion;
    private static string? _versionString;

    public static EngineVersion? CurrentVersion => _currentVersion;
    public static string? VersionString => _versionString;

    public static bool IsVersionSet => _currentVersion.HasValue;

    public static void SetVersion(EngineVersion version, string versionString)
    {
        _currentVersion = version;
        _versionString = versionString;
    }

    public static void ClearVersion()
    {
        _currentVersion = null;
        _versionString = null;
    }

    public static EngineVersion GetVersionOrThrow()
    {
        if (!_currentVersion.HasValue)
        {
            throw new InvalidOperationException("Engine version not set. Please set the engine version first using set_engine_version tool.");
        }
        return _currentVersion.Value;
    }
}
