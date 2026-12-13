# MCP UAsset Toolkit

[![Build](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/actions/workflows/build.yml/badge.svg)](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/actions/workflows/build.yml)
[![Release](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/actions/workflows/release.yml/badge.svg)](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/actions/workflows/release.yml)

Inspect and edit Unreal Engine assets from an AI assistant that supports the [Model Context Protocol (MCP)](https://modelcontextprotocol.io). You can search properties in `.uasset` files, preview DataTable edits, browse game archives, and export textures, meshes, and audio without opening Unreal Editor.

**[Download for Windows x64](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/releases/latest)** · [Workflow examples](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/blob/main/docs/CAPABILITIES.md) · [Tool catalog](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/blob/main/docs/TOOLS.md)

> [!IMPORTANT]
> **Upgrading from v1?** Version 2 uses **stdio only**. Replace the old HTTP URL in your MCP client with the executable path below. Your client starts and stops the toolkit directly. There is no standalone server or listening port.

## Quick start

1. Download the ZIP ending in `-win-x64.zip` from the [latest release](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/releases/latest). The ZIP includes the .NET runtime.
2. Extract it to a permanent folder, such as `C:\Tools\MCP UAsset Toolkit`.
3. Choose **one** setup method below. Adjust the path if you extracted the ZIP elsewhere.

### Codex CLI

Run this command in PowerShell.

```powershell
codex mcp add uasset -- 'C:\Tools\MCP UAsset Toolkit\MCP UAsset Toolkit.exe'
```

### Clients that use JSON configuration

If your client uses `mcpServers`, add the `uasset` entry alongside your existing connections.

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

## Check the connection

Start a new chat in your MCP client and try this read-only request.

> Use the UAsset toolkit to list the supported Unreal Engine versions and tell me which version is currently selected.

With the configuration above, the assistant should list the supported versions and report automatic detection as the default.

If you run the executable directly, it waits for MCP messages. Use `--version` or `--help` for terminal output.

## Working with assets

You can switch Unreal Engine versions **without restarting**. Set a default for files you open next, or choose a version for a single file. Other open assets keep their settings.

The [built-in guides](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/blob/main/docs/CAPABILITIES.md#built-in-guides) remind assistants to check the engine version before reading a package. To try the workflow, ask “Use `get_workflow_guide` to check the engine settings before opening my asset.” Unversioned packages may need a specific engine version and matching mappings.

| Task | Example request |
| --- | --- |
| Inspect an asset | Open `C:\Assets\Items.uasset` and list its exports and dependencies. |
| Set a default | Use UE 5.4 for assets I open from now on. |
| Change one file | Reopen `C:\Assets\Items.uasset` with UE 4.27 and keep my default. |
| Preview a change | Find the `Price` field in the `Potion` row. Show me what would change if I set it to 50. |
| Trace a Blueprint call | Find every function that calls `RefreshDisplay` and show its receiver and expression index. |
| Inspect a material | List the stored scalar defaults and local overrides. Check whether the package includes graph nodes. |
| Export a texture | Find `T_Grass` in `C:\Game\Content\Paks` and export it as a PNG to a new folder. |

**Save before disconnecting.** Asset edits stay in memory until you save them. To preserve the original, ask the assistant to validate the edits and save a copy to a new path. Calling `save_asset` without `outputPath` overwrites the original.

Use trusted files and give your client access only to the folders you need. Some games require matching property mappings, archive settings, or codecs.

## Documentation

- [Set engine versions and load property mappings](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/blob/main/docs/CAPABILITIES.md#using-stdio-and-switching-engines)
- [Edit assets, preview changes, and save a copy](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/blob/main/docs/CAPABILITIES.md#loading-and-editing-an-asset)
- [Browse archives and export media](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/blob/main/docs/CAPABILITIES.md#archive-workflow)
- [Use retoc for IoStore operations](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/blob/main/docs/CAPABILITIES.md#optional-retoc)
- [Check compatibility and known limitations](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/blob/main/docs/TOOL_AUDIT.md#boundaries)
- [Build, test, and release the toolkit](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/blob/main/docs/DEVELOPMENT.md)
