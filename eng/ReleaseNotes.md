## Breaking change for v1 users

**This release uses stdio only.** Remove the old HTTP URL from your MCP client. Extract the Windows x64 ZIP and set the client command to the full path of `MCP UAsset Toolkit.exe`. No separate server, port, or .NET installation is needed.

## Using the toolkit

- Change engine versions without restarting. Call `set_engine_version` with `version` for the default or add `filePath` to change one asset.
- Use `search_asset_document` and `compare_asset_documents` to find properties and compare edits. Save changes before closing the client.
- Browse archive objects and use `export_archive_object` for supported textures, models, audio, and other media.

The ZIP includes setup examples in `README.md`. The adjacent SHA-256 file covers the entire ZIP.
