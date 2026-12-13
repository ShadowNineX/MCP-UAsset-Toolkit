using System.Reflection;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools;
using MCP_UAsset_Toolkit.Source.Tools.Common;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace MCP_UAsset_Toolkit.Source;

public static class Program
{
    private const string Usage = "MCP UAsset Toolkit [--engine-version 5.4] [--mappings <path>]\n" +
        "Launch from an MCP client using stdio. Both defaults are optional and can be changed through MCP.";

    public static async Task<int> Main(string[] args)
    {
        var assembly = typeof(Program).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
        if (args is ["--help"] or ["-h"] or ["--version"])
        {
            Console.WriteLine(args[0] == "--version" ? version : Usage);
            return 0;
        }

        // UAssetAPI can write diagnostics via Console.WriteLine. Reserve the raw stdout stream for MCP.
        Console.SetOut(Console.Error);
        try
        {
            ConfigureDefaults(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine(Usage);
            return 2;
        }

        await using var services = new ServiceCollection().AddToolkitAnalysis().BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        var options = CreateServerOptions(assembly, version, services);
        await using var server = McpServer.Create(new StdioServerTransport(options), options, null, services);
        await server.RunAsync();
        return 0;
    }

    internal static McpServerOptions CreateServerOptions(Assembly assembly, string version, IServiceProvider services)
    {
        var options = new McpServerOptions
        {
            ServerInfo = new() { Name = "MCP UAsset Toolkit", Version = version },
            ServerInstructions = WorkflowGuides.Instructions,
            ToolCollection = [],
            ResourceCollection = [],
            PromptCollection = []
        };

        var types = assembly.GetTypes();
        foreach (var method in Discover<McpServerToolTypeAttribute, McpServerToolAttribute>(types))
            options.ToolCollection.Add(McpServerTool.Create(method, target: null, options: new() { Services = services }));
        foreach (var method in Discover<McpServerResourceTypeAttribute, McpServerResourceAttribute>(types))
            options.ResourceCollection.Add(McpServerResource.Create(method, target: null));
        foreach (var method in Discover<McpServerPromptTypeAttribute, McpServerPromptAttribute>(types))
            options.PromptCollection.Add(McpServerPrompt.Create(method, target: null));

        return options;
    }

    private static IEnumerable<MethodInfo> Discover<TContainer, TMethod>(Type[] types)
        where TContainer : Attribute where TMethod : Attribute =>
        types.Where(type => type.IsDefined(typeof(TContainer)))
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(method => method.IsDefined(typeof(TMethod)));

    private static void ConfigureDefaults(string[] args)
    {
        for (var i = 0; i < args.Length; i += 2)
        {
            if (i + 1 == args.Length) throw new ArgumentException("Expected an option and its value.");
            var value = args[i + 1];
            switch (args[i])
            {
                case "--engine-version":
                    var version = ToolHelpers.ParseEngineVersion(value);
                    if (version != UAssetAPI.UnrealTypes.EngineVersion.UNKNOWN)
                        EngineVersionService.SetVersion(version, value);
                    else EngineVersionService.ClearVersion();
                    break;
                case "--mappings":
                    MappingService.SetGlobalMappings(value);
                    break;
                default:
                    throw new ArgumentException("Unknown launch option.");
            }
        }
    }
}
