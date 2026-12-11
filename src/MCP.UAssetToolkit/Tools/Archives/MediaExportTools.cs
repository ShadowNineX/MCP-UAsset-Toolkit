using System.ComponentModel;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse_Conversion.Options;
using MCP_UAsset_Toolkit.Source.Models;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using ModelContextProtocol.Server;

namespace MCP_UAsset_Toolkit.Source.Tools;

[McpServerToolType]
public static class MediaExportTools
{
    private static readonly System.Text.Json.JsonSerializerOptions MediaJson = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    [McpServerTool, Description("List available media conversion modes, texture platforms, mesh formats and export settings. Availability depends on the selected object and its cooked payloads.")]
    public static Task<string> GetMediaExportOptionsAsync() => ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(new
    {
        modes = new[] { "auto", "audio", "embedded", "json" },
        defaults = System.Text.Json.JsonSerializer.SerializeToElement(new MediaExportOptions(), MediaJson),
        meshFormats = Enum.GetNames<EMeshFormat>(),
        meshQuality = Enum.GetNames<EMeshQuality>(),
        naniteFormats = Enum.GetNames<ENaniteMeshFormat>(),
        textureFormats = Enum.GetNames<ETextureFormat>(),
        texturePlatforms = Enum.GetNames<ETexturePlatform>(),
        animatedTextures = Enum.GetNames<EAnimatedTextureFormat>(),
        socketFormats = Enum.GetNames<ESocketFormat>(),
        maxBytes = MediaExportService.MaximumBytes
    }));

    [McpServerTool, Description("Convert one mounted package object to a new directory. Supports textures, meshes, skeletons, animations, materials, audio, scenes, embedded files and object JSON. Use list_archive_objects for exact names.")]
    public static Task<string> ExportArchiveObjectAsync(string sessionId, string virtualPath, string objectName,
        [Description("New local output directory. Existing targets are refused.")] string outputDirectory,
        [Description("auto selects a native exporter. Use audio, embedded or json for a specific representation.")] string mode = "auto",
        MediaExportOptions? options = null,
        CancellationToken cancellationToken = default) =>
        ToolHelpers.ExecuteAsync(() => ToolHelpers.FormatSuccess(MediaExportService.Export(
            sessionId, virtualPath, objectName, outputDirectory, mode, options, cancellationToken)));
}
