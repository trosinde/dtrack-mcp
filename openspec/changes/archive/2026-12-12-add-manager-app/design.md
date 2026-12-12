# Design

## Decisions

**Split.** All behaviour lives in `DTrackMcp.Manager.Core` view models and services behind small interfaces
(`IDialogs`, autostart, updates, clock) so it is tested on Linux; `DTrackMcp.Manager` only holds XAML, the tray icon
and the Windows glue.

**Single instance.** A per-user mutex; a second start asks the running Manager over the pipe to show its window.

**Pipe host.** `ManagerHost` accepts one connection per server process on "DTrackMcp-<SID>" (current user only),
keeps the list of sessions and the approval queue, and broadcasts pause, resume, reload and exit.

**Shared files.** The Manager edits `connections.json`, `permissions.json`, `hierarchy\<id>.json` and `config.json`
with the same stores as the server; servers notice changes and refresh their tool list. The API key goes straight
to DPAPI and is never shown again, only replaced.

**Product tree.** A connection test or "Rescan" reads the live tree (GET only) and remembers it; "Apply" writes it
as the applied tree. The first test of a new connection applies at once.

**Updates.** Velopack per-user install; updates from GitHub Releases unless `update.json` in the data root names
another source. A portable copy never offers updates.
