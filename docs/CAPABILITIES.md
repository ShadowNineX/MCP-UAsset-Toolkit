# Capabilities and compatibility

This map compares the toolkit with the data operations in [UAssetGUI](https://github.com/atenfyr/UAssetGUI), [UAssetAPI](https://github.com/atenfyr/UAssetAPI), [CUE4Parse](https://github.com/FabianFG/CUE4Parse), and the installed retoc CLI. It does not imply compatibility with every game or expose every low-level serializer method.

The [tool catalog](TOOLS.md) lists the available operations. The [tool audit](TOOL_AUDIT.md) records what was added and the remaining library/runtime boundaries.

## Capability map

| Workflow | MCP support |
| --- | --- |
| Read headers, names, imports, exports, registry tags, world tile data | Existing inspection and search tools |
| Load engine/game-specific cooked assets and unversioned mappings | `open_asset` with typed options; `get_asset_load_options` lists flags/overrides |
| Add/edit primitive properties; copy exports | Existing property/structure tools |
| Edit nested structs, arrays, maps, DataTables, complex properties and export JSON | `read_asset_document`, `patch_asset_document`, `get_asset_document_schema` |
| Query and edit named DataTable rows | `list_data_table_rows`, `get_data_table_row`, `copy_data_table_row`, `set_data_table_row_property`, `remove_data_table_row` |
| Resolved package dependencies and mapping enums | `get_asset_dependencies`, `list_mapping_enums`, `get_mapping_enum`, `get_mapping_diagnostics` |
| Read/edit dependencies, soft package references, package fields and custom versions | Resolved dependency reports plus JSON pointers into the corresponding document members |
| Atomic, guarded, and multi-asset edits | `patch_asset_document_batch`, `batch_patch_assets`, `batch_validate_assets`; `clone_asset_session` starts a new package from a loaded template |
| Raw export bytes, extra bytes, script bytecode | `get_export_bytes`, `set_export_bytes`; script writes require logical `scriptBytecodeSize` |
| Trace Blueprint calls, fields, delegates and jumps | `search_kismet_references`, `get_kismet_links`, `get_kismet_expressions` |
| Inspect material parameters and available expression nodes | `get_archive_material_expressions` |
| Replace names throughout references | `replace_name_references` preserves name-map positions |
| Verify serialization and original binary equality | `validate_asset` checks a copy; edited assets normally differ from disk |
| Missing-name repair on save | Bounded UAssetGUI-style retry using the missing name reported by UAssetAPI |
| Reload/discard/save-as | Session tools; explicit discard for dirty sessions; save-as keeps the source dirty |
| Inspect mappings and patch mapping version metadata | Schema listing/details, diagnostic JSON export, and version-patched `.usmap` copies |
| Browse/mount `.pak` and IoStore containers | CUE4Parse archive sessions; encrypted containers may need user-supplied AES keys and mappings |
| Inspect individual archive objects and provider options | `list_archive_objects`, `read_archive_object`, `get_archive_file_info`, `get_archive_read_options`, `configure_archive_read_options` |
| Extract and repack `.pak` | Extract to a staging directory, edit files, then `create_pak_from_directory` |
| Inspect/verify and convert IoStore | Optional retoc tools with explicit engine-version and override options |
| IoStore raw chunk, manifest, registry, and script-object workflows | Retoc unpack/pack/get, manifest, registry, and script-object tools |
| GUI tree controls, clipboard UI, visual previews, arbitrary scripts | Data equivalents are exposed where relevant; desktop UI and arbitrary code execution are outside this toolkit |
| Media conversion | `get_media_export_options`, `export_archive_object` via CUE4Parse-Conversion |

## Built-in guides

The executable includes three guides. When a client connects, the toolkit sends instructions to check the engine version before loading a loose asset, even when a search or validation tool loads it implicitly. Clients can request the same instructions through the following interfaces.

| Workflow | MCP prompt | Markdown resource | `get_workflow_guide` topic |
| --- | --- | --- | --- |
| Select an engine and mappings | `prepare_asset` | `uasset://guides/start` | `start` (default) |
| Preview, validate, and save edits | `edit_asset` | `uasset://guides/editing` | `editing` |
| Select an archive game and export media | `browse_archive` | `uasset://guides/archives` | `archives` |

Use the tool if your client does not show prompts or resources. It also reports the current engine default. The JSON resources `engine://version` and `engine://supported` provide the current default and the available versions. Reading a guide leaves the default and open assets unchanged.

The release ZIP also includes a portable [Codex skill](../skills/uasset-toolkit/SKILL.md). To enable skill discovery, copy the entire `skills/uasset-toolkit` folder, including `references`, into your Codex skills directory (normally `%USERPROFILE%\.codex\skills`). Start a new chat and mention `$uasset-toolkit` to request it explicitly. The embedded MCP guides work without installing this folder.

Guides are available starting with v2.1.0. If your client still lists only 120 tools, reconnect to the updated executable.

## Using stdio and switching engines

Follow the [quick start](../README.md#quick-start) to connect your client. The toolkit reads MCP requests from standard input and writes responses to standard output. Each process has its own defaults, cached mappings, and in-memory edits.

### Change settings while connected

You can select an engine version at any time. With no default set, UAssetAPI tries to detect the version from the file.

| Goal | Tool | Example arguments |
| --- | --- | --- |
| List supported versions | `get_supported_engine_versions` | `{}` |
| Set the default for files opened next | `set_engine_version` | `{"version":"5.4"}` |
| Switch one file and keep the default | `set_engine_version` | `{"version":"4.27","filePath":"C:\\Assets\\Example.uasset"}` |
| Check the default | `get_engine_version` | `{}` |
| Check an open file | `get_engine_version` | `{"filePath":"C:\\Assets\\Example.uasset"}` |
| Restore automatic detection for new sessions | `set_engine_version` | `{"version":"auto"}` |
| Load default property mappings | `load_mappings` | `{"mappingsFilePath":"C:\\Mappings\\Game.usmap"}` |

Changing a file’s version reloads that file and leaves other open assets alone. If the file has unsaved edits, save them first or explicitly discard them with `close_session` and `discardChanges` set to `true`. The current default is also available at `engine://version`. Use `get_package_versions` for package metadata and the library’s version estimate.

If a package omits its version and detection fails, the tool returns `engine_version_required` with a suggested next tool and guide. Confirm the engine version with the project or the user. Retry `open_asset` with `options.engineVersion` for one file, or set a project default and retry the original operation. Batch tools report the problem per file.

Archive sessions use a separate CUE4Parse game setting. Choose a value from `list_archive_games` and pass it as `game` to `open_archive_session`.

### Set startup defaults

You can set either or both defaults at launch. For example, to start with UE 5.4 and a specific mapping file, replace the empty `args` array in the JSON client configuration with the following array.

```json
["--engine-version", "5.4", "--mappings", "C:\\Mappings\\Game.usmap"]
```

For a single asset, use `open_asset.options.engineVersion` and `open_asset.options.mappingsPath` instead.

## Loading and editing an asset

To give one file its own engine version, mappings, and struct types, pass these options to `open_asset`.

```json
{
  "filePath": "C:\\Game\\Content\\Example.uasset",
  "options": {
    "engineVersion": "5.4",
    "mappingsPath": "C:\\Mappings\\Game.usmap",
    "mapStructTypes": { "MyMap": ["Guid", "Vector"] },
    "arrayStructTypes": { "MyArray": "Vector" }
  }
}
```

For selective parsing, set `options.skipExports` to 1-based indices to read as raw bytes. `forceReadExports` overrides individual skips. Supply empty arrays on a forced reload to clear selections. `loadUexp` defaults to true. Use `list_loaded_mappings`, `search_mapping_properties` and `clear_mappings` to inspect and manage the mapping cache.

Use `search_asset_document` to find JSON pointers, then `compare_asset_documents` to compare two sessions, including unsaved edits. Use [Blueprint inspection](#blueprint-inspection) for function references. Look up versions with `search_custom_versions` and `list_default_custom_versions`.

An existing session is reused unless `forceReload` is true. Reloading a dirty session also requires `discardChanges: true`. JSON imports with `saveToDisk: false` remain dirty and can be edited/saved before the target file exists.

To save a copy, call `validate_asset`, review the result, then call `save_asset` with a new `outputPath`.

```json
{
  "filePath": "C:\\Game\\Content\\Example.uasset",
  "outputPath": "C:\\Edited\\Example.uasset"
}
```

The original session still holds the edits after you save a copy. To continue editing the copy, open the new path. Omitting `outputPath` writes to the original file.

To change export metadata, supply `filePath`, a one-based `exportIndex`, and an `update` object to `edit_export_info`.

```json
{
  "filePath": "C:\\Game\\Content\\Example.uasset",
  "exportIndex": 1,
  "update": { "objectName": "NewName", "bIsAsset": true, "objectFlags": "RF_Public" }
}
```

## Blueprint inspection

1. For a loose asset, check `get_engine_version` and open it with the project's version and mappings. Use `search_kismet_references` with `filePath` and a symbol or token in `query` to search all parsed functions. To find an export by name, use `search_exports`.
2. With a one-based `exportIndex`, use `get_kismet_links` for one script. Filter by `kind` using `context`, `call`, `property`, `delegate`, `object`, `jump` or `all`. A context and its nested call are separate rows. Use `kind: "context"` for receiver and member pairs.
3. Use a link's zero-based `expressionIndex` as the `offset` in `get_kismet_expressions` with `limit: 1`. Set `includeNative: false` for compact summaries. Continue with the returned `nextOffset` while `hasMore` is true. A single-item request can use the full 32,768-character native budget. Multi-item pages allow 8,192 characters per expression. An omitted expression carries a reason and a `documentPointer` for `read_asset_document`.

An `EX_Context` reads its receiver from `ObjectExpression` and its operation from `ContextExpression`. Its optional `RValuePointer` tells the VM which result to clear on a null receiver. It can be empty for a valid call. `skipBytes` measures bytecode skipped from the nested expression. It cannot identify a C++ member offset.

Direct jump offsets use the VM's script layout. `offsetsVerified` means the visitor completed on a supported layout and its byte count matched the script header. Destination indices appear only for matching top-level expression boundaries. Computed jumps may remain dynamic. Check `parsed`, `incomplete`, `issue` and `targetResolution` before drawing conclusions. A resolved import identifies a name in this package, without loading external code.

## Nested JSON editing

Read the relevant subtree first. JSON pointers use **zero-based** array positions, unlike the dedicated import/export tools, which use **one-based** indices. Examples include `/Exports/0`, `/Exports/0/Data`, `/DependsMap`, `/SoftPackageReferenceList`, and `/FolderName`. JSON field names are case-sensitive; inspect the actual asset to learn its layout.

```json
{
  "filePath": "C:\\Game\\Content\\Example.uasset",
  "pointer": "/Exports/0/Data/0/Value",
  "operation": "replace",
  "valueJson": "42"
}
```

`replace`, `add`, and `remove` operate on objects or arrays. Use `/-` to append to an array. Escape `/` as `~1` and `~` as `~0` in member names. `valueJson` is a complete JSON value; a string value therefore includes JSON quotes. Omit it for `remove`.

Complex typed nodes can be copied from a document read. `get_asset_document_schema` lists exact allowed UAssetAPI property/export `$type` names for creating new nodes. Arbitrary .NET type metadata is rejected. File paths, parser options, mapping context, and split-file mode are protected. Invalid JSON, unknown fields ignored by the library, invalid pointers, or unserializable changes fail before the session is replaced.

Adding or deleting imports and exports can change package indices. The removal tools reject changes that would invalidate known header or dependency-map references. Opaque bytes, script references and arbitrary JSON patches can still contain indices that require manual review. Prefer append or copy where possible, inspect dependencies, validate, and test the result in the target game. Imports check JSON type metadata against the installed UAssetAPI types before loading or writing.

## Atomic and bulk edits

`patch_asset_document_batch` accepts 1-100 ordered operations. It supports `add`, `replace`, `remove`, `copy`, `move`, and `test`. `copy`/`move` take a `from` pointer; `add`/`replace`/`test` take `valueJson`. The complete batch is validated on a copy before committing. Invalid pointers, failed tests, protected metadata, serializer-dropped values, or serialization failures leave the original asset and dirty state intact.

```json
{
  "filePath": "C:\\Game\\Content\\Example.uasset",
  "operations": [
    { "pointer": "/FolderName", "operation": "test", "valueJson": "\"Original\"" },
    { "pointer": "/FolderName", "operation": "replace", "valueJson": "\"Edited\"" }
  ],
  "preview": true
}
```

`preview: true` validates without changing the session. `batch_patch_assets` applies the same transaction to 1-50 explicit asset paths and defaults to preview. Each asset succeeds or fails independently; inspect `succeededCount`, `failedCount`, and each result. `batch_validate_assets` checks serialization for the same bounded input shape. These tools never save automatically. Batch input is capped at one million characters; duplicate normalized paths are rejected.

`clone_asset_session` deep-copies a loaded template into a new dirty session, retaining engine/mapping/parser context. It refuses existing disk or session targets and does not write until `save_asset` is called. Names and package contents remain those of the template until explicitly edited.

## DataTables, dependencies, and mappings

DataTable tools use a 1-based export index and exact, case-sensitive row/property names. Row searches use case-insensitive substrings and pages of up to 1000 rows. Reads include typed row JSON with a configurable cap of up to one million characters. Copying a row preserves its schema and creates independent property data; existing names are refused. Property updates change existing primitive values while preserving enum representation, FText history, localization keys, and property metadata. Complex FText histories and nested values remain available through document editing. New properties are not inserted by the primitive row-update tool. All mutations validate a copy and require an explicit save.

`get_asset_dependencies` resolves signed import/export indices from headers, `DependsMap`, export serialization-order lists, and package references. Null and invalid indices are reported directly. This is an inspection report; it does not rewrite package indices or recursively load other assets.

Mapping enum tools provide deterministic name/value pagination. Diagnostics expose version information, changelist, case sensitivity, failed extensions, and schema/module/enum counts without changing the mapping file. Mapping JSON export remains diagnostic and lossy.

## Archive workflow

1. Call `open_archive_session` with the directory containing `.pak` or `.utoc/.ucas` files. For `game`, supply a known engine version such as `5.4` or a CUE4Parse profile from `list_archive_games`. There is no toolkit-specific list of game titles. Supply matching `mappingsPath` when unversioned assets require it.
2. Inspect the returned mounted/unmounted archives and required key GUIDs. Use `submit_archive_key` when a key is required. Responses do not include key values.
3. Use `list_archive_files` for mounted files or `list_archive_package_names` for packages. With a directory, the latter returns `kind: "directory"` and a filtered `packages` page. Use `/` for all packages and `/Game` for project content. A full package path returns `kind: "package"` and its zero-based `names` map. Use exact mounted paths for ambiguous aliases and a trailing slash to select a directory.
4. `read_package_exports` returns JSON with a character budget. If the page fills, continue at `nextOffset`. If `continuationBlocked` is true, the export at `offset` could not fit. Retry with a larger budget, extract it, or use `nextOffset` to skip that entry explicitly.
5. `extract_archive_file` writes beneath an explicit output directory and includes available package companions. It refuses existing targets unless `overwrite` is true, and rejects unsafe paths/reparse points.
6. Edit loose assets with UAssetAPI tools and save them. Use `create_pak_from_directory` to build a new `.pak` from the staging directory.

Use `list_archive_objects` for a package's object names/types and `read_archive_object` for one exact object name, avoiding a full JSON export response. `get_archive_file_info` reports virtual-file and available backing-container metadata. Object JSON has a configurable output cap; oversized objects return an actionable blocked response. `configure_archive_read_options` changes only the selected provider's script/shader/Nanite/reference/lazy-read flags; omitted nullable options preserve current values. Configure them before loading packages. `get_archive_read_options` reports their current state.

Use `search_archive_object` with a session, virtual path, exact object name and query to find bounded previews and JSON pointers. Pass an untruncated `pointer` to `read_archive_object` to retrieve that subtree. Focused queries support source objects up to 10 million JSON characters.

Extraction's byte limit is an output limit. CUE4Parse may allocate decompressed package/companion buffers before the final total can be checked. Large or malformed archives therefore still require appropriate process memory limits.

## Media and archive metadata

For materials, use `get_archive_material_expressions` with the session, package path, and exact object name. The default `kind` is `parameters`. Filter by name and follow `page.nextOffset` while `page.hasMore` is true. Scalar, vector and texture records distinguish cached defaults from local instance overrides. Check the alignment and omission flags before using values or GUIDs. Parent materials are separate packages and are not merged.

Use `kind: "nodes"` to inspect serialized expression exports directly owned by the material. `graph: "unavailable"` means no such exports were found. Cooked packages can retain parameter data while omitting the editor graph. The toolkit cannot reconstruct missing wires from parameter GUIDs.

Use `get_archive_package_details`, `list_archive_package_imports`, and `list_archive_package_names` on a mounted package. `resolve_archive_path` checks path normalization. `read_archive_file_bytes` returns base64 pages of up to 256 KiB for files up to 4 MiB. To read localized text, use `list_archive_languages`, `load_archive_localization`, `get_archive_localization_info`, and `get_archive_localized_string`.

For conversion, call `list_archive_objects` and choose an exact name. Check `get_media_export_options` for the installed formats. An example `export_archive_object` call is shown below.

```json
{
  "sessionId": "<archive session ID>",
  "virtualPath": "Game/Content/Props/Cube.uasset",
  "objectName": "Cube",
  "outputDirectory": "C:\\Exports\\Cube",
  "mode": "auto",
  "options": { "meshFormat": "Gltf2", "textureFormat": "Png" }
}
```

The target directory must be new. Modes include `auto`, `audio`, `embedded`, and `json`. Native exporters handle supported textures, meshes, animations, materials, audio, and scene objects. Support depends on the class, format, codec, and available companion files. The toolkit checks generated paths, stages up to 256 objects and 1,024 files, and checks `options.maxBytes` before publishing. The 512 MiB maximum applies to final output. Decoding and temporary files may use more space. Export referenced media separately if a model needs external resources.

## Optional retoc

For a large, unencrypted container, `search_iostore_entries` streams the output of `retoc list --path`. It filters lines with a case-insensitive `query` before paging. Follow `nextOffset` while `hasMore` is true. The page holds up to 100 lines within a 48 KiB character budget. `oversizedLineCount` reports lines longer than 4,096 characters that were excluded from the count. For encrypted inputs use `inspect_iostore` with `action: "list"`.

`retoc_status` checks `retoc.exe` on Windows `PATH`, or an explicit `retocPath`. No automatic download or installation occurs. Missing/unlaunchable retoc responses explain how to install it from [official retoc releases](https://github.com/trumank/retoc/releases). The integration was inspected against **retoc_cli 0.1.5**.

- `inspect_iostore`: `info`, `list`, or `verify` for a `.utoc`. List options include hashes, sizes, paths, package IDs, and store entries.
- `convert_to_legacy`: `.utoc` or Paks directory to a **new `.pak`**; optional filters, engine override, shader/asset skip flags, and dry run.
- `convert_to_zen`: legacy `.pak` or directory to new `.utoc`, `.ucas`, and `.pak` files; requires `engineVersion`, for example `UE5_4`.
- `extract_iostore_manifest`: runs retoc's fixed-filename manifest writer in an isolated temporary working directory and returns up to 64 KiB of manifest text. `truncated` reports an output cap.
- `inspect_asset_registry` and `print_script_objects`: bounded read-only metadata output.
- `unpack_iostore` and `unpack_iostore_raw`: write files or raw chunks to a new output directory.
- `pack_iostore_raw`: builds `.utoc`/`.ucas` from retoc's raw `manifest.json` plus `chunks/<24-hex-id>` format.
- `get_iostore_chunk`: writes one validated 24-hex-character chunk ID to a new file.
- `generate_script_objects`: builds a script-object container from a **trumank/jmap reflection dump**, distinct from UAssetAPI property mapping JSON, and an explicit engine version.

Conversion tools accept an `options` object for `retocPath`, AES key, supported container/header overrides, and timeout. They stage output beside the destination and refuse existing output files. Failed conversions retain staging files for diagnosis/recovery; canceled conversions attempt staging cleanup after stopping the process. The subprocess uses argument lists instead of shell command strings, drains output with a cap, and requests process-tree termination on timeout/cancellation. Termination failures are reported explicitly.

The same options and staging rules apply to new retoc workflows. Options specific to a different command are rejected before creating outputs. Multi-file publication rolls back earlier moves if a later target conflicts. New unpack directories must not exist; `pack_iostore_raw` refuses outputs inside its input tree. Retoc extraction is subprocess-driven: its timeout/output-text cap does not impose a decompressed disk-byte quota. Native archive compatibility and disk sizing remain properties of the selected container and retoc version.

Native IoStore/chunk compatibility is determined by retoc and the game. Game-specific AES values, mappings, Oodle prerequisites, and version overrides may still be needed. The tools report subprocess errors rather than treating an unsuccessful conversion as a completed file operation.

## Development and verification

See the [development guide](DEVELOPMENT.md) for build commands, test prerequisites, Sonda checks, and tag-based releases. The [architecture guide](ARCHITECTURE.md) describes the source layout and shared build settings.
