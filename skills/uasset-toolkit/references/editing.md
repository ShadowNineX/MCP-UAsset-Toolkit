# Inspect and edit loose assets

Check the engine version and mappings first. Inspect `list_active_sessions` and reuse an existing session to preserve unsaved changes. Search for an export or property before requesting its full content. Import and export indices are 1-based. Name-map and JSON array indices are 0-based.

Use `search_asset_document` to locate JSON paths and `read_asset_document` for a focused subtree. Page search results and check omission and truncation flags before assuming data is absent. If a response budget prevents an item from fitting, use the tool's continuation guidance or request a narrower item.

## Blueprint bytecode

Start with `search_kismet_references` and a symbol in `query` to find matching functions. If you already have the one-based `exportIndex`, use `get_kismet_links`. Choose `kind="context"` for receiver and member pairs, `call` for calls, `property` for fields or `jump` for control flow. A context and its nested call can both match. Follow `nextOffset` while `hasMore` is true. Check `parsed` and `incomplete` before treating an empty page as absence.

Inspect a match with `get_kismet_expressions` using the same `filePath` and `exportIndex`, the row's zero-based `expressionIndex` as `offset`, and `limit=1`. Use `includeNative=false` for compact summaries. Only use `targetIndex` or `skipTargetIndex` when present. A computed jump may remain dynamic.

If a native expression was omitted, retry at its `index` with `limit=1` for the larger single-item budget. Use `read_asset_document` with the returned `documentPointer` to inspect a larger expression or one of its children.

An `EX_Context`'s receiver and nested expression identify the access or call. An empty `RValuePointer` can be legitimate and does not by itself mean that the nested target is unresolved. The context `Offset` is a bytecode skip distance for null handling, not a C++ member offset. Direct jump targets are script bytecode offsets. Preserve unresolved or dynamic references as such rather than guessing names or layout offsets.

## Edits and saving

For an ordered change, use `patch_asset_document_batch` with a `test` of the old value and `preview` set to true. A preview leaves the session unchanged. Inspect `get_asset_dependencies` before structural edits. Deleting table entries can shift indices referenced by scripts and opaque data. Apply only the requested edits, then run `validate_asset` and review the differences.

Save only when requested. Use a new `outputPath` with `save_asset` for a copy. Omitting it overwrites the original. Saving a copy leaves the original session dirty. Do not discard changes merely to make a reload succeed.
