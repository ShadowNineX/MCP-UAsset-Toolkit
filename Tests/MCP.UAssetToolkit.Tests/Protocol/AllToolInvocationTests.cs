using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

/// <summary>Exercises the public stdio MCP transport with bounded, non-destructive requests.</summary>
public sealed class AllToolInvocationTests
{
    private const string SetEngineVersion = "set_engine_version";
    private const string CloseSession = "close_session";
    private const string CloseArchiveSession = "close_archive_session";
    private const string MaterialName = "TestMaterial";
    // An intentional test case exists for every tool. New tools require explicit review here.
    private static readonly string[] KnownTools =
    [
        "add_custom_version",
        "add_export",
        "add_import",
        "add_name_map_entry",
        "add_soft_object_path",
        "batch_patch_assets",
        "batch_validate_assets",
        "clear_all_sessions",
        "clear_mappings",
        "clone_asset_session",
        CloseArchiveSession,
        CloseSession,
        "compare_asset_documents",
        "configure_archive_read_options",
        "convert_to_legacy",
        "convert_to_zen",
        "copy_data_table_row",
        "copy_export",
        "create_pak_from_directory",
        "edit_export_info",
        "edit_import",
        "edit_name_map_entry",
        "export_archive_object",
        "export_asset_to_json",
        "export_mappings_json",
        "export_to_json_file",
        "extract_archive_file",
        "extract_iostore_manifest",
        "generate_script_objects",
        "get_archive_file_info",
        "get_archive_localization_info",
        "get_archive_localized_string",
        "get_archive_material_expressions",
        "get_archive_package_details",
        "get_archive_read_options",
        "get_asset_dependencies",
        "get_asset_document_schema",
        "get_asset_info",
        "get_asset_load_options",
        "get_asset_registry_records",
        "get_class_metadata",
        "get_data_table_row",
        "get_engine_version",
        "get_export_bytes",
        "get_export_data",
        "get_export_properties",
        "get_full_asset_info",
        "get_gatherable_text_data",
        "get_general_info",
        "get_iostore_chunk",
        "get_kismet_expressions",
        "get_kismet_links",
        "get_mapping_diagnostics",
        "get_mapping_enum",
        "get_mapping_schema",
        "get_mappings_info",
        "get_media_export_options",
        "get_name_map",
        "get_package_versions",
        "get_soft_object_paths",
        "get_supported_engine_versions",
        "get_workflow_guide",
        "get_world_tile_info",
        "import_asset_from_json",
        "import_from_json_file",
        "inspect_asset_registry",
        "inspect_iostore",
        "list_active_sessions",
        "list_archive_files",
        "list_archive_games",
        "list_archive_languages",
        "list_archive_objects",
        "list_archive_package_imports",
        "list_archive_package_names",
        "list_archive_sessions",
        "list_custom_versions",
        "list_data_table_rows",
        "list_default_custom_versions",
        "list_exports",
        "list_imports",
        "list_loaded_mappings",
        "list_mapping_enums",
        "list_mapping_schemas",
        "load_archive_localization",
        "load_mappings",
        "open_archive_session",
        "open_asset",
        "pack_iostore_raw",
        "patch_asset_document",
        "patch_asset_document_batch",
        "patch_mappings_version",
        "print_script_objects",
        "read_archive_file_bytes",
        "read_archive_object",
        "read_asset",
        "read_asset_document",
        "read_package_exports",
        "reload_session",
        "remove_custom_version",
        "remove_data_table_row",
        "remove_export",
        "remove_export_property",
        "remove_import",
        "remove_soft_object_path",
        "replace_name_references",
        "resolve_archive_path",
        "retoc_status",
        "save_asset",
        "search_asset_document",
        "search_archive_object",
        "search_custom_versions",
        "search_exports",
        "search_imports",
        "search_iostore_entries",
        "search_kismet_references",
        "search_mapping_properties",
        "search_name_map",
        "set_asset_registry_tag",
        "set_data_table_row_property",
        SetEngineVersion,
        "set_export_bytes",
        "set_export_property",
        "submit_archive_key",
        "unpack_iostore",
        "unpack_iostore_raw",
        "validate_asset",
    ];

    private static readonly HashSet<string> FixtureReads = new(StringComparer.Ordinal)
    {
        "get_asset_dependencies", "get_asset_info", "get_asset_registry_records", "get_full_asset_info",
        "get_gatherable_text_data", "get_general_info", "get_name_map", "get_package_versions",
        "get_soft_object_paths", "get_world_tile_info", "list_custom_versions", "list_exports",
        "list_imports", "read_asset", "search_custom_versions", "search_exports", "search_imports",
        "search_name_map", "validate_asset"
    };

    private static readonly HashSet<string> ExpectedSuccess = new(FixtureReads, StringComparer.Ordinal)
    {
        "clear_all_sessions", "clear_mappings", CloseSession, "get_asset_document_schema", "get_asset_load_options",
        "get_engine_version", "get_mapping_diagnostics", "get_mappings_info", "get_media_export_options", "get_supported_engine_versions", "get_workflow_guide",
        "list_active_sessions", "list_archive_games", "list_archive_languages", "list_archive_sessions",
        "list_loaded_mappings", "list_default_custom_versions", CloseArchiveSession, SetEngineVersion
    };

    [Fact]
    public async Task EveryRegisteredToolRespondsToAnIsolatedSafeScenario()
    {
        var executable = Path.Combine(AppContext.BaseDirectory, "MCP UAsset Toolkit.exe");
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "TestSoundClass.uasset");
        Assert.True(File.Exists(executable), "The application executable must be copied to the test output.");
        Assert.True(File.Exists(fixture), "The asset fixture must be copied to the test output.");
        var temp = Path.Combine(Path.GetTempPath(), "ToolkitAllTools", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        var missing = Path.Combine(temp, "missing.uasset");

        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Failed to start toolkit.");
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var counter = 0;
        async Task<JsonElement> Request(string method, object parameters)
        {
            var id = ++counter;
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = parameters }));
            var line = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));
            Assert.False(string.IsNullOrEmpty(line), $"No response for {method}.");
            using var json = JsonDocument.Parse(line!);
            var root = json.RootElement;
            Assert.True(root.TryGetProperty("id", out var responseId) && responseId.GetInt32() == id, $"Unexpected response to {method}.");
            Assert.False(root.TryGetProperty("error", out var error), $"Protocol error in {method}: {error}");
            return root.GetProperty("result").Clone();
        }

        try
        {
            var tools = await DiscoverToolsAsync(Request, process.StandardInput);
            await AssertSafeScenariosAsync(Request, tools, fixture, missing);
            await AssertEditWorkflowAsync(Request, fixture, missing);
            await AssertKismetWorkflowAsync(Request);
            await AssertArchiveWorkflowAsync(Request);
            Assert.Empty(Directory.EnumerateFileSystemEntries(temp));
            process.StandardInput.Close();
            await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            Assert.Equal(0, process.ExitCode);
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(5000); }
            _ = await stderr;
            Directory.Delete(temp, recursive: true);
        }
    }

    private static async Task<Dictionary<string, JsonElement>> DiscoverToolsAsync(Func<string, object, Task<JsonElement>> request, StreamWriter stdin)
    {
        var init = await request("initialize", new { protocolVersion = "2025-11-25", capabilities = new { }, clientInfo = new { name = "toolkit-all-tools-tests", version = "1" } });
        Assert.Equal("MCP UAsset Toolkit", init.GetProperty("serverInfo").GetProperty("name").GetString());
        await stdin.WriteLineAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        var tools = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var response = await request("tools/list", cursor is null ? new { } : new { cursor });
            foreach (var item in response.GetProperty("tools").EnumerateArray())
                Assert.True(tools.TryAdd(item.GetProperty("name").GetString()!, item.Clone()), "Duplicate discovered tool.");
            cursor = response.TryGetProperty("nextCursor", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
        } while (cursor is not null);
        Assert.Equal(KnownTools.Order(StringComparer.Ordinal), tools.Keys.Order(StringComparer.Ordinal));
        Assert.True(tools.Count >= 120);
        return tools;
    }

    private static async Task AssertSafeScenariosAsync(Func<string, object, Task<JsonElement>> request, Dictionary<string, JsonElement> tools, string fixture, string missing)
    {
        var setVersion = await request("tools/call", new { name = SetEngineVersion, arguments = new { version = "4.27" } });
        Assert.True(ReadPayload(setVersion, SetEngineVersion).GetProperty("success").GetBoolean());
        foreach (var name in KnownTools)
        {
            var schema = tools[name].GetProperty("inputSchema");
            var arguments = CreateArguments(name, schema, fixture, missing);
            var result = await request("tools/call", new { name, arguments });
            Assert.False(result.TryGetProperty("isError", out var isError) && isError.GetBoolean(), $"{name} returned a binding or protocol error: {result}");
            AssertToolResult(name, ReadPayload(result, name));
        }
    }

    private static JsonObject CreateArguments(string name, JsonElement schema, string fixture, string missing)
    {
        var arguments = new JsonObject();
        if (schema.TryGetProperty("required", out var required))
            foreach (var item in required.EnumerateArray())
            {
                var field = item.GetString()!;
                var property = schema.GetProperty("properties").GetProperty(field);
                arguments[field] = RequiredValue(property, field, missing, name);
            }
        if (FixtureReads.Contains(name)) arguments["filePath"] = fixture;
        if (name == SetEngineVersion) arguments["version"] = "auto";
        if (name == "list_default_custom_versions") arguments["engineVersion"] = "5.4";
        return arguments;
    }

    private static void AssertToolResult(string name, JsonElement payload)
    {
        Assert.True(payload.TryGetProperty("success", out var success) && success.ValueKind is JsonValueKind.True or JsonValueKind.False, $"{name} omitted success: {payload}");
        if (ExpectedSuccess.Contains(name))
            Assert.True(success.GetBoolean(), $"{name} failed for its valid fixture: {payload}");
        else if (name == "retoc_status")
        {
            if (!success.GetBoolean()) Assert.Contains("retoc", payload.GetProperty("error").GetString(), StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            Assert.False(success.GetBoolean(), $"{name} accepted an invalid or nonexistent input: {payload}");
            Assert.False(string.IsNullOrWhiteSpace(payload.GetProperty("error").GetString()), $"{name} returned an empty error.");
        }
        if (name == CloseArchiveSession) Assert.False(payload.GetProperty("data").GetProperty("closed").GetBoolean());
    }

    private static async Task<JsonElement> Call(Func<string, object, Task<JsonElement>> request, string name, object arguments)
    {
        var response = await request("tools/call", new { name, arguments });
        Assert.False(response.TryGetProperty("isError", out var error) && error.GetBoolean(), $"{name} binding failed: {response}");
        var payload = ReadPayload(response, name);
        Assert.True(payload.GetProperty("success").GetBoolean(), $"{name} failed: {payload}");
        return payload.GetProperty("data").Clone();
    }

    private static async Task AssertEditWorkflowAsync(Func<string, object, Task<JsonElement>> request, string fixture, string filePath)
    {
        await Call(request, "clone_asset_session", new { filePath = fixture, targetFilePath = filePath });
        var added = await Call(request, "add_name_map_entry", new { filePath, name = "FixtureEntry" });
        var index = added.GetProperty("index").GetInt32();
        await Call(request, "edit_name_map_entry", new { filePath, index, newName = "UpdatedEntry" });
        var matches = await Call(request, "search_name_map", new { filePath, query = "UpdatedEntry" });
        Assert.Equal(1, matches.GetProperty("count").GetInt32());

        var import = await Call(request, "add_import", new { filePath, objectName = "Package", className = "Package",
            classPackage = "/Script/CoreUObject", outerIndex = 0 });
        var importIndex = import.GetProperty("importIndex").GetInt32();
        await Call(request, "edit_import", new { filePath, importIndex, objectName = "RenamedPackage" });
        var export = await Call(request, "add_export", new { filePath, objectName = "Extra", exportType = "RawExport", classIndex = -importIndex });
        var exportIndex = export.GetProperty("exportIndex").GetInt32();
        await Call(request, "edit_export_info", new { filePath, exportIndex, update = new { objectName = "RenamedExtra" } });
        var header = await Call(request, "get_export_data", new { filePath, exportIndex });
        Assert.Equal("RenamedPackage", header.GetProperty("className").GetString());
        await Call(request, "set_export_bytes", new { filePath, exportIndex, base64 = "AQID" });
        var bytes = await Call(request, "get_export_bytes", new { filePath, exportIndex, offset = 1, limit = 2 });
        Assert.Equal("AgM=", bytes.GetProperty("base64").GetString());
        await Call(request, "remove_export", new { filePath, exportIndex });
        await Call(request, "remove_import", new { filePath, importIndex });

        var guidString = Guid.NewGuid().ToString();
        await Call(request, "add_custom_version", new { filePath, guidString, version = 42 });
        var removed = await Call(request, "remove_custom_version", new { filePath, guidString });
        Assert.Equal(1, removed.GetProperty("removedCount").GetInt32());
        var close = await Call(request, CloseSession, new { filePath, discardChanges = true });
        Assert.True(close.GetProperty("closed").GetBoolean());
        Assert.False(File.Exists(filePath));
    }

    private static async Task AssertKismetWorkflowAsync(Func<string, object, Task<JsonElement>> request)
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var blueprint = Path.Combine(fixtures, "Boomerang.uasset");
        var mapping = Path.Combine(fixtures, "Clay.usmap");
        Assert.True(File.Exists(blueprint));
        Assert.True(File.Exists(Path.ChangeExtension(blueprint, ".uexp")));
        Assert.True(File.Exists(mapping));
        var opened = await Call(request, "open_asset", new { filePath = blueprint, options = new { engineVersion = "5.1", mappingsPath = mapping } });
        Assert.Equal("VER_UE5_1", opened.GetProperty("engineVersion").GetString());
        var context = await Call(request, "get_kismet_links", new { filePath = blueprint, exportIndex = 23, kind = "context", limit = 1 });
        Assert.Equal(86, context.GetProperty("total").GetInt32());
        Assert.True(context.GetProperty("hasMore").GetBoolean());
        var link = Assert.Single(context.GetProperty("links").EnumerateArray());
        Assert.Equal("Hit Box Front", link.GetProperty("receiver").GetString());
        Assert.Equal("SetGenerateOverlapEvents", link.GetProperty("member").GetString());
        Assert.Equal(4, link.GetProperty("expressionIndex").GetInt32());
        Assert.Equal(5, link.GetProperty("skipTargetIndex").GetInt32());
        var nextContext = await Call(request, "get_kismet_links", new { filePath = blueprint, exportIndex = 23, kind = "context", offset = context.GetProperty("nextOffset").GetInt32(), limit = 1 });
        Assert.Equal("Hit Box Bottom", nextContext.GetProperty("links")[0].GetProperty("receiver").GetString());
        var expression = await Call(request, "get_kismet_expressions", new { filePath = blueprint, exportIndex = 23, offset = 4, limit = 1, includeNative = false });
        Assert.Equal(4, expression.GetProperty("expressions")[0].GetProperty("index").GetInt32());
        Assert.False(expression.GetProperty("expressions")[0].TryGetProperty("native", out _));
        var search = await Call(request, "search_kismet_references", new { filePath = blueprint, query = "Hit Box Front", kind = "context", limit = 100 });
        Assert.True(search.GetProperty("total").GetInt32() > 0);
        Assert.Contains(search.GetProperty("links").EnumerateArray(), row => row.GetProperty("exportIndex").GetInt32() == 23 &&
            row.TryGetProperty("receiver", out var receiver) && receiver.GetString() == "Hit Box Front");
        await Call(request, CloseSession, new { filePath = blueprint });
    }

    private static async Task AssertArchiveWorkflowAsync(Func<string, object, Task<JsonElement>> request)
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var archive = await Call(request, "open_archive_session", new { directory = fixtures, game = "GAME_UE4_27" });
        var sessionId = archive.GetProperty("sessionId").GetString()!;
        var packages = await Call(request, "list_archive_package_names", new { sessionId, virtualPath = "/", query = "TestMaterial.uasset" });
        Assert.Equal("directory", packages.GetProperty("kind").GetString());
        var materialPath = Assert.Single(packages.GetProperty("packages").EnumerateArray()).GetString()!;
        Assert.EndsWith("TestMaterial.uasset", materialPath, StringComparison.OrdinalIgnoreCase);
        var objects = await Call(request, "list_archive_objects", new { sessionId, virtualPath = materialPath });
        Assert.Contains(objects.GetProperty("objects").EnumerateArray(), item => item.GetProperty("name").GetString() == MaterialName);
        var graph = await Call(request, "get_archive_material_expressions", new { sessionId, virtualPath = materialPath, objectName = MaterialName, kind = "nodes" });
        Assert.Equal("available", graph.GetProperty("graph").GetString());
        Assert.Equal(1, graph.GetProperty("graphNodeCount").GetInt32());
        var materialNode = Assert.Single(graph.GetProperty("page").GetProperty("nodes").EnumerateArray());
        Assert.Equal("MaterialExpressionConstant3Vector_0", materialNode.GetProperty("Name").GetString());
        Assert.Equal("Material'TestMaterial'", materialNode.GetProperty("Properties").GetProperty("Material").GetProperty("ObjectName").GetString());
        var matches = await Call(request, "search_archive_object", new { sessionId, virtualPath = materialPath, objectName = MaterialName, query = MaterialName, limit = 1 });
        Assert.True(matches.GetProperty("totalCount").GetInt32() >= 1);
        var pointer = matches.GetProperty("matches")[0].GetProperty("pointer").GetString();
        Assert.Equal("/Name", pointer);
        var focused = await Call(request, "read_archive_object", new { sessionId, virtualPath = materialPath, objectName = MaterialName, pointer });
        Assert.Equal("\"TestMaterial\"", focused.GetProperty("json").GetString());
        var closedArchive = await Call(request, CloseArchiveSession, new { sessionId });
        Assert.True(closedArchive.GetProperty("closed").GetBoolean());
    }

    private static JsonElement ReadPayload(JsonElement response, string name)
    {
        Assert.True(response.TryGetProperty("content", out var content) && content.GetArrayLength() > 0, $"{name} omitted content.");
        var text = content[0].GetProperty("text").GetString();
        Assert.False(string.IsNullOrWhiteSpace(text), $"{name} returned empty text.");
        using var payload = JsonDocument.Parse(text!);
        return payload.RootElement.Clone();
    }

    private static JsonNode? RequiredValue(JsonElement schema, string field, string missing, string name)
    {
        if (field == "version" && name == SetEngineVersion) return JsonValue.Create("auto");
        if (field == "engineVersion") return JsonValue.Create("5.4");
        if (field == "sessionId") return JsonValue.Create("nonexistent-session");
        if (schema.TryGetProperty("anyOf", out var options))
        {
            foreach (var option in options.EnumerateArray())
                if (option.TryGetProperty("type", out var optionType) && optionType.GetString() != "null")
                    return RequiredValue(option, field, missing, name);
        }
        if (schema.TryGetProperty("type", out var type))
        {
            return type.GetString() switch
            {
                "array" => new JsonArray(),
                "object" => new JsonObject(),
                "integer" => JsonValue.Create(0),
                "number" => JsonValue.Create(0),
                "boolean" => JsonValue.Create(false),
                "string" when field.Contains("Path", StringComparison.OrdinalIgnoreCase) || field.Equals("directory", StringComparison.OrdinalIgnoreCase) => JsonValue.Create(missing),
                _ => JsonValue.Create("invalid-test-value")
            };
        }
        return new JsonObject();
    }
}
