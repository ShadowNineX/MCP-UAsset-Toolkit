# Browse an archive or export media

1. Choose the CUE4Parse game with `list_archive_games`. Use the game's specific entry when known. Otherwise confirm the engine version before choosing a generic entry. The loose-asset default does not configure archives.
2. Check `list_archive_sessions` for a matching session. For a new session, call `open_archive_session` with `directory`, `game`, and the matching `mappingsPath` when needed. Check mount results before treating an empty search as a missing asset.
3. Keep the returned `sessionId`. Find a virtual path with `list_archive_files`, then use `list_archive_objects` to identify the object. For a requested conversion, check `get_media_export_options` and send `export_archive_object` a new output directory.
4. To edit an extracted package, keep its companion files together and select its UAssetAPI engine version separately. Close the archive session when finished with it.
