---
name: uasset-toolkit
description: Use MCP UAsset Toolkit to inspect or edit Unreal Engine .uasset and .umap files, choose engine versions and mappings, or browse and export content from .pak and IoStore archives.
---

# Choose the parser before reading a package

For a loose asset, check `get_engine_version` before the first read, search, validation, or edit. These tools can open files implicitly. Recheck when changing projects. A process default can belong to a different game.

1. Use the user's version or a matching project's `EngineAssociation` when available. Check `get_supported_engine_versions` if needed. Never assume the latest version or copy a version from an example.
2. For one new file, pass `options.engineVersion` to `open_asset`. For a group of files from one project, call `set_engine_version` with `version` before opening them. If mappings are needed, pass the matching `options.mappingsPath` or use `load_mappings` for the group.
3. If the file is already open, check `get_engine_version` with `filePath`. To switch just that file, call `set_engine_version` with both `filePath` and `version`. Protect unsaved edits. Changing the default leaves open files alone.
4. If the version is unknown, use `auto` for a versioned file. If detection fails or the package is unversioned, ask for the correct UE major.minor and any required mappings. Avoid trying random versions. An estimated version from `get_package_versions` is only a hint.

For edits, follow the [editing workflow](references/editing.md). For archive browsing and export, start with the [archive workflow](references/archives.md). Archive sessions require a separate CUE4Parse game selection.
