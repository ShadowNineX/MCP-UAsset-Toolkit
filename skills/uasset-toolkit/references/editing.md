# Edit a loose asset

1. Check the file's engine version and mappings before editing. Inspect `list_active_sessions` for pending work. Reuse an existing session to preserve unsaved changes.
2. Locate the target with `search_asset_document` and inspect it with `read_asset_document`. Import and export tool indices start at 1. JSON array and name-map indices start at 0.
3. For an ordered change, use `patch_asset_document_batch` with a `test` of the old value and `preview` set to true. A preview leaves the session unchanged. Apply only the requested edits, then run `validate_asset` and review any differences.
4. Save only when requested. Use a new `outputPath` with `save_asset` for a copy. Omitting it overwrites the original. Saving a copy leaves the original session dirty. Never discard changes to make a reload succeed.
