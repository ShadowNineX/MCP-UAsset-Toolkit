using CUE4Parse.UE4.Assets.Exports.Material;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse_Conversion.Options;
using CUE4Parse_Conversion.Writers.UEFormat.Enums;

namespace MCP_UAsset_Toolkit.Source.Models;

public sealed class MediaExportOptions
{
    public EMeshFormat MeshFormat { get; init; } = EMeshFormat.Gltf2;
    public ENaniteMeshFormat NaniteMeshFormat { get; init; } = ENaniteMeshFormat.NoNanite;
    public EMeshQuality MeshQuality { get; init; } = EMeshQuality.Highest;
    public ETexturePlatform TexturePlatform { get; init; } = ETexturePlatform.DesktopMobile;
    public ETextureFormat TextureFormat { get; init; } = ETextureFormat.Png;
    public EAnimatedTextureFormat AnimatedTextureFormat { get; init; } = EAnimatedTextureFormat.Auto;
    public int TextureQuality { get; init; } = 100;
    public int PngCompressionLevel { get; init; } = 3;
    public bool TgaRleCompression { get; init; } = true;
    public bool ExportHdrTexturesAsHdr { get; init; } = true;
    public bool ExportAllTextureMips { get; init; }
    public EMaterialDepth MaterialDepth { get; init; } = EMaterialDepth.TopLayerOnly;
    public bool ExportMaterials { get; init; }
    public bool ExportMorphTargets { get; init; } = true;
    public ESocketFormat SocketFormat { get; init; } = ESocketFormat.Bone;
    public EFileCompressionFormat CompressionFormat { get; init; } = EFileCompressionFormat.None;
    public bool IncludeDisabledMeshSections { get; init; }
    public long MaxBytes { get; init; } = 512L * 1024 * 1024;
    public bool DecompressAudio { get; init; } = true;

    internal ExportOptions ToExportOptions()
    {
        if (TextureQuality is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(TextureQuality));
        if (PngCompressionLevel is < 0 or > 9) throw new ArgumentOutOfRangeException(nameof(PngCompressionLevel));
        return new ExportOptions(MeshFormat, NaniteMeshFormat, MeshQuality, TexturePlatform, TextureFormat,
            TextureQuality, ExportHdrTexturesAsHdr, ExportAllTextureMips, MaterialDepth, ExportMaterials,
            ExportMorphTargets, SocketFormat, CompressionFormat, PngCompressionLevel, TgaRleCompression,
            IncludeDisabledMeshSections, AnimatedTextureFormat);
    }
}
