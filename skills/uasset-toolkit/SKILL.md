---
name: uasset-toolkit
description: Use MCP UAsset Toolkit to inspect or edit Unreal Engine assets, analyze Blueprint bytecode, or browse and export content from .pak and IoStore archives.
---

# Unreal asset workflow

For a loose asset, check `get_engine_version` before the first read, search, validation, or edit. Many tools open files implicitly, and the process default may belong to another project.

1. Use the user's engine version or a matching project's `EngineAssociation`. Check `get_supported_engine_versions` when needed. For one file, pass `options.engineVersion` to `open_asset`. For multiple files from the same project, use `set_engine_version` with `version`. Provide matching mappings through `options.mappingsPath` or `load_mappings` if required.
2. Before switching versions on an open asset, check `get_engine_version` with `filePath`. Use `set_engine_version` with both `filePath` and `version` to change that session. Protect unsaved edits. Changing the process default leaves existing sessions alone.
3. If the version is unknown, try `auto` for a versioned file. If detection fails or the package is unversioned, obtain the correct UE major.minor and any needed mappings. A `get_package_versions` estimate is a hint, not confirmation.

Archive sessions use CUE4Parse and have their own game selection, separate from the loose-asset engine setting. For mounting, discovery, extraction, material inspection, and media export, read [archives](references/archives.md). For loose-asset searches, Blueprint bytecode, safe edits, and saving, read [inspection and editing](references/editing.md).

Keep responses efficient. Search for the asset, export, or symbol first and inspect a small page. Follow `hasMore` and the returned continuation when available. Otherwise advance `offset` by the returned count. If a page cannot advance, inspect its continuation or error rather than repeating the same request. Check truncation and omission indicators before drawing conclusions. Request complete raw data only when the task needs it.
