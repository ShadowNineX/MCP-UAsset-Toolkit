using System.Reflection;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools.Common;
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

        var options = DiscoverTools(assembly, version);
        await using var server = McpServer.Create(new StdioServerTransport(options), options);
        await server.RunAsync();
        return 0;
    }

    private static McpServerOptions DiscoverTools(Assembly assembly, string version)
    {
        var options = new McpServerOptions
        {
            ServerInfo = new() { Name = "MCP UAsset Toolkit", Version = version },
            ServerInstructions = "Change the default anytime with set_engine_version or include filePath to switch one asset. Use load_mappings for default mappings. " +
                "Edits stay in memory until save_asset. Save before ending the client session.",
            ToolCollection = [],
            ResourceCollection = []
        };

        foreach (var type in assembly.GetTypes())
        {
            var tools = type.IsDefined(typeof(McpServerToolTypeAttribute));
            var resources = type.IsDefined(typeof(McpServerResourceTypeAttribute));
            if (!tools && !resources) continue;
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                if (tools && method.IsDefined(typeof(McpServerToolAttribute)))
                    options.ToolCollection.Add(McpServerTool.Create(method, target: null));
                if (resources && method.IsDefined(typeof(McpServerResourceAttribute)))
                    options.ResourceCollection.Add(McpServerResource.Create(method, target: null));
            }
        }

        return options;
    }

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
