using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Actor;
using CUE4Parse.UE4.Assets.Exports.Animation;
using CUE4Parse.UE4.Assets.Exports.Component.Landscape;
using CUE4Parse.UE4.Assets.Exports.Component.SplineMesh;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Exports.GeometryCollection;
using CUE4Parse.UE4.Assets.Exports.HairStrands;
using CUE4Parse.UE4.Assets.Exports.Material;
using CUE4Parse.UE4.Assets.Exports.Paper2D;
using CUE4Parse.UE4.Assets.Exports.Rig;
using CUE4Parse.UE4.Assets.Exports.StaticMesh;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Objects.Engine;
using CUE4Parse.UE4.Objects.Engine.Animation;
using CUE4Parse_Conversion;
using CUE4Parse_Conversion.Dto;
using CUE4Parse_Conversion.Exporters;
using CUE4Parse_Conversion.Exporters.Paper2D;
using CUE4Parse_Conversion.Options;
using CUE4Parse_Conversion.Sounds;
using MCP_UAsset_Toolkit.Source.Models;

namespace MCP_UAsset_Toolkit.Source.Services;

public static class MediaExportService
{
    internal const long MaximumBytes = 512L * 1024 * 1024;

    public static object Export(string sessionId, string virtualPath, string objectName, string outputDirectory,
        string mode, MediaExportOptions? options, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        options ??= new();
        var maxBytes = options.MaxBytes;
        if (maxBytes is < 1 or > MaximumBytes) throw new ArgumentOutOfRangeException(nameof(options.MaxBytes));
        var settings = options.ToExportOptions();
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputDirectory));
        if (Path.Exists(target)) throw new IOException("Choose a new output directory. Existing files are never replaced.");
        var parent = Path.GetDirectoryName(target) ?? throw new ArgumentException("Choose a directory below the drive root.");
        ArchiveService.EnsureSafeOutputTarget(parent, target);
        var session = ArchiveService.Get(sessionId);
        lock (session.SyncRoot)
        {
            cancellationToken.ThrowIfCancellationRequested();
            session.ThrowIfDisposed();
            session.LastAccessedAt = DateTime.UtcNow;
            var file = ArchiveQueryService.RequirePackageFile(session, virtualPath);
            var package = session.Provider.LoadPackage(file);
            var value = package.GetExportOrNull(objectName, StringComparison.Ordinal)
                ?? throw new KeyNotFoundException($"Object '{objectName}' was not found. Use list_archive_objects for exact names.");
            var stage = Path.Combine(parent, $".media-{Guid.NewGuid():N}");
            try
            {
                using var output = new GuardedExportSession(stage, settings);
                switch (mode.ToLowerInvariant())
                {
                    case "json": output.Add(new JsonPropertiesExporter(value)); break;
                    case "embedded": output.Add(new EmbeddedFilesExporter(value)); break;
                    case "audio": WriteAudio(output, value, options.DecompressAudio); break;
                    case "auto":
                        if (value is CUE4Parse.UE4.Assets.Exports.Sound.USoundWave
                            or CUE4Parse.UE4.Assets.Exports.Sound.Node.USoundNodeWave
                            or CUE4Parse.UE4.Assets.Exports.Wwise.UAkMediaAssetData)
                            WriteAudio(output, value, options.DecompressAudio);
                        else output.Add(value);
                        break;
                    default: throw new ArgumentException("Use auto, audio, embedded or json.", nameof(mode));
                }
                output.Run(cancellationToken);
                var files = output.Paths.Select(path => new FileInfo(path)).ToArray();
                if (files.Length == 0 || files.Any(f => !f.Exists || f.Length == 0))
                    throw new InvalidDataException("Conversion produced no usable output.");
                var bytes = files.Sum(f => f.Length);
                if (bytes > maxBytes) throw new IOException($"Converted output exceeds the {maxBytes} byte limit.");
                var result = new { virtualPath = file.Path, objectName, outputDirectory = target, bytesWritten = bytes,
                    files = files.Select(f => Path.GetRelativePath(stage, f.FullName)).Order(StringComparer.Ordinal).ToArray() };
                cancellationToken.ThrowIfCancellationRequested();
                ArchiveService.EnsureSafeOutputTarget(parent, target);
                Directory.Move(stage, target);
                return result;
            }
            finally
            {
                if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
            }
        }
    }

    private static void WriteAudio(GuardedExportSession output, UObject value, bool decompress)
    {
        SoundDecoder.Decode(value, decompress, out var extension, out var bytes);
        if (bytes is not { Length: > 0 } || string.IsNullOrWhiteSpace(extension))
            throw new InvalidDataException("No supported audio payload was found. Try the embedded export mode.");
        File.WriteAllBytes(output.ResolveOutputPath(value.Name, extension), bytes);
    }
}

// Every output passes through the same path policy as extraction, including filenames derived from package data.
internal sealed class GuardedExportSession(string stage, ExportOptions options) : IExportSession, IDisposable
{
    private readonly Queue<ExporterBase> pending = [];
    private readonly HashSet<string> queued = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly HashSet<string> paths = [with(StringComparer.OrdinalIgnoreCase)];
    public IReadOnlyCollection<string> Paths => paths;
    public ExportOptions Options => options;
    public DirectoryInfo BaseDirectory { get; } = new(stage);
    public ExportSessionCache Cache { get; } = new();
    public bool AttachMaterials => options.ExportMaterials && options.MeshFormat is EMeshFormat.Gltf2 or EMeshFormat.USD;
    public Action<StreamingLevelFilterArgs, CancellationToken>? StreamingLevelFilter => null;
    public SemaphoreSlim StreamingLevelFilterLock { get; } = new(1, 1);
    public PbrMaterialDto ResolveMaterial(UMaterialInterface material, EMaterialDepth? depth = null) =>
        Cache.ResolveMaterial(material, depth ?? options.MaterialDepth);

    public IExportSession Add(UObject export) => Add(export switch
    {
        UTexture texture => new TextureExporter(texture),
        UPaperSprite sprite => new SpriteExporter(sprite),
        UPaperFlipbook flipbook => new FlipbookExporter(flipbook),
        UMaterialInterface material => new MaterialExporter(material),
        UStaticMesh mesh => new StaticMeshExporter(mesh),
        USkinnedAsset mesh => new SkinnedAssetExporter(mesh),
        USkeleton skeleton => new SkeletonExporter(skeleton),
        UPoseAsset pose => new PoseAssetExporter(pose),
        UAnimationAsset animation => new AnimationExporter(animation),
        UGeometryCollection geometry => new GeometryCollectionExporter(geometry),
        UGroomAsset groom => new GroomExporter(groom),
        UDNAAsset dna => new DnaExporter(dna),
        USplineMeshComponent spline => new SplineMeshExporter(spline),
        ALandscapeProxy landscape => new LandscapeMeshExporter(landscape),
        ULandscapeComponent component => new LandscapeMeshExporter2(component),
        UWorld world => new WorldExporter(world),
        UBlueprintGeneratedClass blueprint => new BlueprintExporter(blueprint),
        _ when EmbeddedFilesDto.Supports(export) => new EmbeddedFilesExporter(export),
        _ => throw new NotSupportedException($"No native exporter for {export.ExportType}. Use mode=json or extract_archive_file.")
    });

    public IExportSession Add(ExporterBase exporter)
    {
        lock (pending)
        {
            if (!queued.Add(exporter.ObjectPath)) return this;
            if (queued.Count > 256) throw new InvalidOperationException("Export dependency limit of 256 objects exceeded.");
            exporter.Attach(this);
            pending.Enqueue(exporter);
        }
        return this;
    }

    public string ResolveOutputPath(string savePath, string ext, string? nameSuffix = null)
    {
        var relative = ArchiveService.SafeRelativePath($"{savePath}{nameSuffix}.{ext.ToLowerInvariant()}");
        var path = ArchiveService.EnsureUnderRoot(stage, relative);
        ArchiveService.EnsureSafeOutputTarget(stage, path);
        lock (paths)
        {
            if (paths.Count >= 1024) throw new IOException("Export limit of 1024 files exceeded.");
            if (!paths.Add(path) || Path.Exists(path)) throw new IOException("Duplicate conversion output path.");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    public void Run(CancellationToken cancellationToken)
    {
        while (pending.TryDequeue(out var exporter))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = exporter.ExportAsync(cancellationToken).GetAwaiter().GetResult();
            if (!result.Success) throw new InvalidDataException(result.Error?.Message ?? "Media conversion failed.", result.Error);
        }
    }

    public void Dispose() => StreamingLevelFilterLock.Dispose();
}
