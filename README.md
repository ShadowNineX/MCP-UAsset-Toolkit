# MCP UAsset Toolkit

[![Build](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/actions/workflows/build.yml/badge.svg)](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/actions/workflows/build.yml)
[![Release](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/actions/workflows/release.yml/badge.svg)](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/actions/workflows/release.yml)

> **Migrating from v1.0.0? This version uses stdio only.** Remove the old URL from your MCP client and configure the executable below. There is no standalone HTTP server, listening port, or `appsettings.json`. Your client starts and stops the process.

Give an AI assistant access to Unreal Engine assets through [MCP](https://modelcontextprotocol.io). Inspect a package, find a property, preview a batch of edits, validate it and save a copy. Browse archives and export media without launching the Unreal Editor.

## Connect a client

Download the Windows x64 ZIP from a [stdio release](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/releases) and extract it. Self-contained builds include the .NET runtime. For clients using `mcpServers`, replace the example path with the actual executable path.

```json
{
  "mcpServers": {
    "uasset": {
      "command": "C:\\Tools\\MCP UAsset Toolkit\\MCP UAsset Toolkit.exe",
      "args": []
    }
  }
}
```

For Codex, an equivalent registration command is

```powershell
codex mcp add uasset -- 'C:\Tools\MCP UAsset Toolkit\MCP UAsset Toolkit.exe'
```

The executable waits for MCP messages when run without arguments. Use `--help` or `--version` for terminal output. To preselect defaults, use arguments such as `["--engine-version", "5.4", "--mappings", "C:\\Mappings\\Game.usmap"]`. Both settings are optional.

## Switch engines while connected

Ask the assistant to “use UE 5.4 for new assets” or “switch this file to UE 4.27.” You can change versions without restarting.

| Goal | Tool and arguments |
| --- | --- |
| See the available versions | `get_supported_engine_versions` |
| Set the default for new files | `set_engine_version` with `{"version":"5.4"}` |
| Switch just one file | `set_engine_version` with `{"version":"4.27","filePath":"C:\\Assets\\Example.uasset"}` |
| Check the default or an open file | `get_engine_version` with an optional `filePath` |
| Restore automatic detection | `set_engine_version` with `{"version":"auto"}` |
| Select a game's property mappings | `load_mappings` with `mappingsFilePath`, or set `open_asset.options.mappingsPath` |

A version switch preserves other open sessions. Save dirty assets before changing their parsing version. Each client process has its own state. **Save before disconnecting** because edits live in memory.

## Workflows

- Use `open_asset`, `search_asset_document`, and `read_asset_document` to navigate nested properties. Compare two live sessions with `compare_asset_documents`.
- Preview guarded edits with `patch_asset_document_batch`. Use `validate_asset`, then `save_asset` with a separate output path for a copy.
- Inspect class ancestry, Kismet bytecode, DataTables, mapping defaults, and package dependencies.
- Use `list_archive_games` and `open_archive_session` to select an archive provider. Browse virtual files, package objects and localization. Use `export_archive_object` for media or JSON.
- Use `retoc_status` to check for optional [retoc](https://github.com/trumank/retoc/releases) on PATH. You can also supply `retocPath`. The toolkit never installs it automatically.

See the [120-tool catalog](docs/TOOLS.md), [examples and limits](docs/CAPABILITIES.md), and [coverage audit](docs/TOOL_AUDIT.md). Use trusted input files and grant the client only the filesystem access it needs. Package support depends on engine versions, game-specific mappings and codecs.

## Build and verify

Use Windows x64, PowerShell 7 and the .NET 11 SDK.

```powershell
git clone --recurse-submodules https://github.com/ShadowNineX/MCP-UAsset-Toolkit.git
cd MCP-UAsset-Toolkit
# In an existing checkout, run git submodule update --init --recursive
./eng/Verify.ps1 -Publish
./eng/Test-Stdio.ps1 -Executable './artifacts/publish/Release/MCP UAsset Toolkit.exe'
./eng/Invoke-Sonda.ps1
```

Verification runs Debug and Release tests sequentially. The [Sonda](https://github.com/lvaoliveira/sonda) script downloads a pinned scanner into ignored artifacts, verifies SHA-256, scans toolkit source and tests, and writes `artifacts/sonda.sarif`. Build and release CI enforce the same gate. See the [architecture guide](docs/ARCHITECTURE.md) for the transitive ImageSharp version pin.

## Release from a tag

Run `./eng/Release.ps1 -Tag v2.0.1` for a local rehearsal. It creates a ZIP and SHA-256 file in `artifacts/release` without creating or pushing a tag.

Once the workflow and changes are committed, tag the exact commit you want to ship. For example, to publish the next patch release, run

```powershell
git tag -a v2.0.1 -m "MCP UAsset Toolkit v2.0.1"
git push origin v2.0.1
```

The release workflow accepts `vMAJOR.MINOR.PATCH` and prerelease suffixes such as `-rc.1`. It checks Sonda, builds and tests Release, verifies the version over stdio, then publishes the Windows x64 ZIP, checksum, migration instructions and generated notes to the existing GitHub tag. Prerelease tags create prereleases. A branch push runs CI without publishing.

## Dependencies

[UAssetAPI](https://github.com/atenfyr/UAssetAPI) is pinned as a Git submodule. [CUE4Parse and CUE4Parse-Conversion](https://github.com/FabianFG/CUE4Parse) and the [MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk) come from NuGet. See [UAssetAPI’s license](UAssetAPI/LICENSE) and each upstream project for its terms.
