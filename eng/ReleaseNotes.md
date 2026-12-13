## Blueprint and archive inspection

Version 2.2.0 adds five tools for finding references and reading just the data you need.

- **Blueprints.** Find a symbol across functions with `search_kismet_references`. Use `get_kismet_links` to trace receivers, calls, fields, delegates and jumps in one export. An empty return pointer can still have a resolvable call. The toolkit reports dynamic and unresolved targets explicitly.
- **Materials.** Use `get_archive_material_expressions` to inspect cached parameters, local overrides and available expression nodes. Cooking can strip the editor graph, so parameter GUIDs alone cannot recover connections.
- **Archive objects.** Use `search_archive_object` to find properties by name or value. Pass a match's JSON pointer to `read_archive_object` to retrieve that subtree.
- **IoStore.** Use `search_iostore_entries` to filter and page large unencrypted listings. This tool requires the optional retoc executable.

## Fixes and workflow improvements

- `list_archive_package_names` now lists packages for directories such as `/` and `/Game` and reads the name map for an individual package.
- Use `includeNative=false` for compact Blueprint expression pages. To read one omitted expression, retry at its index with `limit=1`.
- The built-in guides and portable skill now cover engine selection, mappings, pagination, targeted searches and safe edits. The stdio test suite exercises all 126 tools.

## Install or update

Save pending edits and disconnect the toolkit. Extract the Windows x64 ZIP, then point your MCP client at `MCP UAsset Toolkit.exe`. Existing v2 users can keep the same command when replacing the executable in place.

If you installed the optional skill, refresh the entire `skills/uasset-toolkit` folder, including `references`, under `%USERPROFILE%\.codex\skills` or `%USERPROFILE%\.config\opencode\skills`. Reconnect the client to discover the new tools.

**Upgrading from v1?** Replace the old HTTP URL with the executable command. The toolkit uses stdio only. Your client manages the process, and the .NET runtime is included.

See `README.md` in the ZIP for setup examples. The adjacent SHA-256 file covers the entire ZIP.
