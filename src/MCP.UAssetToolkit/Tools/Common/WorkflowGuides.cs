using System.ComponentModel;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using ModelContextProtocol.Server;

namespace MCP_UAsset_Toolkit.Source.Tools;

[McpServerResourceType, McpServerPromptType, McpServerToolType]
public static class WorkflowGuides
{
    internal const string Instructions =
        "Before reading or editing loose assets, check get_engine_version. Tools can open files implicitly. " +
        "Set the project's known UE version with set_engine_version, or pass options.engineVersion to open_asset. " +
        "Use set_engine_version with filePath to switch one open file. If auto fails, ask for the version instead of guessing. " +
        "Use load_mappings for default mappings. Archives need a separate engine version or profile from list_archive_games. " +
        "Prefer filtered pages. Use get_kismet_links for Blueprint references and get_archive_material_expressions for material parameters. " +
        "Keep edits in memory until a save is requested. See uasset://guides/start or call get_workflow_guide.";

    // Stable MCP resource identifiers shared by clients and the embedded Markdown.
    private const string GuideBase = "uasset://guides/";
    internal const string StartUri = GuideBase + "start";
    private const string EditingUri = GuideBase + "editing";
    private const string ArchivesUri = GuideBase + "archives";

    private static readonly string Start = ReadSkill();
    private static readonly string Editing = ReadMarkdown("editing.md");
    private static readonly string Archives = ReadMarkdown("archives.md");

    [McpServerResource(UriTemplate = StartUri, Title = "Engine selection and mappings", MimeType = "text/markdown")]
    [McpServerPrompt(Name = "prepare_asset"), Description("Choose the engine version and property mappings before opening an Unreal asset.")]
    public static string PrepareAsset() => Start;

    [McpServerResource(UriTemplate = EditingUri, Title = "Inspect Blueprints and safely edit assets", MimeType = "text/markdown")]
    [McpServerPrompt(Name = "edit_asset"), Description("Inspect assets and Kismet links, preview changes, validate and save a copy.")]
    public static string EditAsset() => Editing;

    [McpServerResource(UriTemplate = ArchivesUri, Title = "Archive game selection and media export", MimeType = "text/markdown")]
    [McpServerPrompt(Name = "browse_archive"), Description("Choose a CUE4Parse game, browse packages and export media.")]
    public static string BrowseArchive() => Archives;

    [McpServerTool, Description("Get a built-in guide and current engine default without opening files. Start here for engine selection, editing or archive help.")]
    public static Task<string> GetWorkflowGuideAsync(
        [Description("Guide name: start, editing or archives.")] string topic = "start") =>
        ToolHelpers.ExecuteAsync(() =>
        {
            var (uri, guide) = topic switch
            {
                "start" => (StartUri, Start),
                "editing" => (EditingUri, Editing),
                "archives" => (ArchivesUri, Archives),
                _ => throw new ArgumentException("Choose start, editing or archives.")
            };
            return ToolHelpers.FormatSuccess(new { topic, uri, guide, engineDefault = VersionTools.DescribeDefault() });
        });

    private static string ReadSkill()
    {
        var skill = ReadMarkdown("SKILL.md");
        const string delimiter = "\n---\n";
        var end = skill.IndexOf(delimiter, StringComparison.Ordinal);
        if (!skill.StartsWith("---\n", StringComparison.Ordinal) || end < 0)
            throw new InvalidDataException("The UAsset skill is missing its metadata header.");
        return skill[(end + delimiter.Length)..].TrimStart()
            .Replace("references/editing.md", EditingUri, StringComparison.Ordinal)
            .Replace("references/archives.md", ArchivesUri, StringComparison.Ordinal);
    }

    private static string ReadMarkdown(string file)
    {
        using var stream = typeof(WorkflowGuides).Assembly.GetManifestResourceStream($"UAssetGuides/{file}")
            ?? throw new InvalidDataException($"Missing embedded guide {file}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }
}
