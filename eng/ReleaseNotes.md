## Engine selection and built-in guides

The toolkit now reminds assistants to check the Unreal Engine version before opening a file. If an unversioned package cannot be read, the response explains how to select a version and retry. Automatic detection remains available.

- Call `get_workflow_guide` for the current engine default and a guide to engine selection, editing, or archive export.
- Clients with MCP prompt support can use `prepare_asset`, `edit_asset`, and `browse_archive`. The same guides are available as Markdown resources alongside `engine://version` and `engine://supported`.
- Codex users can optionally copy the entire `skills/uasset-toolkit` folder into `%USERPROFILE%\.codex\skills`. The executable includes the guides even without this step.

## Install or update

Save any pending asset edits before disconnecting. Extract the Windows x64 ZIP and point your MCP client at `MCP UAsset Toolkit.exe`. If you already use v2.0.0, you can keep your existing command when installing to the same path.

**Upgrading from v1?** Replace the old HTTP URL with the executable command. The toolkit uses stdio only. Your client manages the process, and the .NET runtime is included.

See `README.md` in the ZIP for setup examples. The adjacent SHA-256 file covers the entire ZIP.
