# Reference

## Server command line

Path (installed version): `%LOCALAPPDATA%\DTrackMcp\current\dtrack-mcp.exe`. For the portable version, the file is in the extracted folder.

```text
dtrack-mcp.exe --stdio
dtrack-mcp.exe connection list
dtrack-mcp.exe connection add <name> <url> [--default] [--allow-http] [--expires yyyy-mm-dd]
dtrack-mcp.exe connection set-key <name>
dtrack-mcp.exe connection test <name>
dtrack-mcp.exe connection hide <name> <project>
dtrack-mcp.exe connection unhide <name> <project>
dtrack-mcp.exe connection write <name> <project> allowed|ask|blocked
dtrack-mcp.exe connection remove <name>
dtrack-mcp.exe --version
```

General:

- All commands run without admin rights and only for the signed-in Windows user, because they read that user's encrypted API keys.
- With `--stdio`, the standard output belongs to the MCP protocol; messages go to the error output (stderr).
- Without a command, the program shows a short help (“MCP server for Dependency-Track”, “Usage:  dtrack-mcp --stdio”) on stderr and exits with exit code 2. `dtrack-mcp connection` without a known verb shows the usage of the `connection` commands, also with exit code 2.

Exit codes:

| Code | Meaning |
|---|---|
| 0 | Success (with `--stdio`: server exited normally) |
| 1 | `connection`: connection unknown, project unknown or ambiguous, no API key entered, connection test failed, configuration invalid or API key not readable |
| 2 | Called without `--stdio` and without a known command, or `connection` with a wrong verb or missing arguments |

### `--stdio`

Starts the MCP server. The Manager enters this call into the clients on the page **Clients**; the client starts the server itself and talks to it over standard input and output. You do not start it by hand.

At start, the server creates the data folder, deletes log files and write jobs older than 30 days and connects to the Manager (for approvals and stop/resume). If the Manager is not running, the server works anyway; tools in mode **Ask** are then refused. In the background it detects the version of every connection. Several servers at the same time (one per AI session) are normal. Changes to connections and permissions are picked up without restart; the client gets the new tool list.

### `connection`

Sets up connections and API keys without the Manager. The commands and an example are in [Connections and products](04-connections-and-products.md#set-up-on-the-command-line).

- `add` and `set-key` read the API key from stdin (one line). It is never printed. On Linux and macOS keys are not stored: “API keys can only be stored on Windows (DPAPI). Here, set DTRACKMCP_KEY_&lt;NAME&gt; in the environment.”
- `test` reads the version, the key's permissions and the product tree and applies the tree.
- `<project>` is a path (`"Atlas / Alpha"`), `"name version"` or a UUID from the applied tree; run `test` first.

Messages:

| Message (stdout or stderr) | Meaning |
|---|---|
| “Connection DTRACK saved.” | `add`: the connection is stored; then the key is asked for |
| “API key for DTRACK stored encrypted. Check with: dtrack-mcp connection test DTRACK” | The key is stored |
| “No API key entered – set it later with: dtrack-mcp connection set-key DTRACK” | Empty input; exit code 1 |
| “No connection configured.” | `list` without connections |
| “Unknown connection “…”. Configured: …” | Name misspelled |
| “No product tree for DTRACK yet – run: dtrack-mcp connection test DTRACK” | `hide`, `unhide` or `write` before the first test |
| “No project “…” on DTRACK.” / ““…” is ambiguous: … Give the path or the UUID.” | The project reference does not match exactly one project |
| “Atlas / Alpha and everything below it is now not visible on DTRACK.” / “Atlas / Alpha is visible again on DTRACK.” | `hide` / `unhide` done |
| “Triage write on Atlas / Alpha (DTRACK) is Ask – every write below it needs approval in DTrack MCP Manager.” | `write … ask` done (likewise Allowed and Blocked) |
| “Note: the API key lacks VULNERABILITY_ANALYSIS_UPDATE – writing stays blocked until the key has it.” | `write` with Ask or Allowed, but the key cannot write |
| “Note: writing works through VULNERABILITY_ANALYSIS, which may also manage VEX documents; VULNERABILITY_ANALYSIS_UPDATE is enough.” | `test`: the key writes only through the coarse right |
| “Connection DTRACK and its API key removed.” | `remove` done |

Errors from Dependency-Track during `test` are described in [Messages and troubleshooting](09-messages-and-troubleshooting.md).

### `--version`

Prints name and version of the server (`dtrack-mcp <version>`) on stderr, exit code 0.

## Manager command line

| Call | Effect |
|---|---|
| `DTrackMcp.Manager.exe` | Starts the Manager and opens the window (without a connection: the setup wizard). If it is already running, a second start only brings the window to the front. |
| `DTrackMcp.Manager.exe --minimized` | Starts the Manager as a tray icon only. This is how “Start with Windows” and the restart after an update start it. |

## Paths

| Path | Content |
|---|---|
| `%LOCALAPPDATA%\DTrackMcp\` | Program folder of the installed version; deleted on uninstall |
| `%LOCALAPPDATA%\DTrackMcp\current\dtrack-mcp.exe` | MCP server; the path stays the same on updates |
| `%LOCALAPPDATA%\DTrackMcp\current\DTrackMcp.Manager.exe` | DTrack MCP Manager |
| `%LOCALAPPDATA%\DTrackMcp\current\DTrackMcp-Manual.pdf` | This manual |
| `%LOCALAPPDATA%\DTrackMcpData\` | User data; kept on update and uninstall |
| `%LOCALAPPDATA%\DTrackMcpData\logs\` | Activity log, one file per day; **Open folder** on the page **Activity log** |
| `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value `DTrackMcpManager` | “Start with Windows” (only when on) |
| Start menu “DTrack MCP Manager” | Shortcut of the installed version |
| Named pipe `DTrackMcp-<SID>` | Local channel between server and Manager, current Windows user only |

## Files in the data folder

| File | Content | Change by hand? |
|---|---|---|
| `connections.json` | Connections, detected version, key expiry and rights, hidden projects – no secrets | No, use the Manager or `dtrack-mcp connection` |
| `secrets\<id>.bin` | API key per connection, DPAPI-encrypted | No |
| `permissions.json` | Modes under **Tools & permissions** | Possible, see [Permissions and approvals](06-permissions-and-approvals.md#edit-permissions-without-the-manager) |
| `hierarchy\<id>.json` | The applied product tree of a connection | No, use **Rescan** / **Apply** or `connection test` |
| `config.json` | Optional limits | Yes, see below |
| `update.json` | Update source (`source`, optional `checkOnStart`) | Yes, see [Update and uninstall](10-update-and-uninstall.md) |
| `reminders.json` | Last display of the key reminder per connection | No |
| `logs\audit-YYYYMMDD.jsonl` | Activity log (metadata only), 30 days | No |
| `jobs\<jobId>.json` | Write jobs (finding keys, results, analysis before), 30 days | No |

Details: [Log and data](08-log-and-data.md).

## Limits (config file)

`config.json` in the data folder is optional, and so is every value in it. The defaults:

```json
{
  "maxParallelRequests": 4,
  "timeoutSeconds": 30,
  "pageSize": 100,
  "maxListItems": 20000,
  "findingsPageSize": 200,
  "maxLeavesPerCall": 500,
  "maxWriteFindings": 100,
  "previewMinutes": 15
}
```

| Value | Meaning |
|---|---|
| `maxParallelRequests` | Requests in parallel per connection |
| `timeoutSeconds` | Timeout per request |
| `pageSize` | Page size when reading lists; every list is read to the end anyway |
| `maxListItems` | One list may return at most this many items; above it the call fails instead of cutting silently |
| `findingsPageSize` | Findings per answer page of `dtrack_get_findings` |
| `maxLeavesPerCall` | Leaves one call may cover |
| `maxWriteFindings` | Findings one write job may change (the Manager's “Max findings per write job”, which writes this value) |
| `previewMinutes` | How long a dry-run preview can be executed |

If the file is not valid JSON, the server writes “Warning: config.json is invalid: … – using defaults.” to stderr and uses the defaults.

## Configuration files of the MCP clients

The Manager adds the server under the name `dependency-track` and first makes a backup `<file>.dtrack-mcp-backup-<yyyyMMddHHmmss>`.

| Client | File | Section |
|---|---|---|
| Claude Code | `%USERPROFILE%\.claude.json` (entry via `claude mcp add --scope user`) | `mcpServers` |
| Claude Desktop | `%APPDATA%\Claude\claude_desktop_config.json` | `mcpServers` |
| GitHub Copilot CLI | `%USERPROFILE%\.copilot\mcp-config.json` | `mcpServers` |
| VS Code / GitHub Copilot | `%APPDATA%\Code\User\mcp.json`, for a workspace `.vscode\mcp.json` | `servers` |
| OpenCode | `%USERPROFILE%\.config\opencode\opencode.jsonc` or `opencode.json`; in WSL `~/.config/opencode/opencode.json` (copied by hand) | `mcp` (1.x) or `mcp` → `servers` (2.x) |

No entry contains an API key or a server URL – only the path to `dtrack-mcp.exe` and `--stdio`.

## Environment variables

| Variable | Effect |
|---|---|
| `DTRACKMCP_DATA` | Another data folder instead of `%LOCALAPPDATA%\DTrackMcpData\`, e.g. for tests or a portable setup. Manager and server must see the same value. |
| `DTRACKMCP_KEY_<NAME>` | API key of the connection `<NAME>` (name in capitals, other characters than letters and digits as `_`). Used when no key is stored, e.g. on Linux and macOS (tests, containers). |
| `DTRACKMCP_PIPE` | Another name of the named pipe between server and Manager, for tests and side-by-side installations. Manager and server must see the same value. |

## Tool groups and modes

| Tool group | Needs | Default |
|---|---|---|
| Search | `VIEW_PORTFOLIO`, `VIEW_VULNERABILITY` | Allowed |
| Findings | `VIEW_PORTFOLIO`, `VIEW_VULNERABILITY` | Allowed |
| Policies | `VIEW_PORTFOLIO`, `VIEW_POLICY_VIOLATION` | Allowed |
| Triage read | `VIEW_PORTFOLIO`, `VIEW_VULNERABILITY` | Allowed |
| Triage write | `VIEW_PORTFOLIO`, `VULNERABILITY_ANALYSIS_UPDATE` | Blocked |
| System | – | always Allowed |

Modes per group, tool, connection, node and release: **Allowed** (the AI runs it right away), **Ask** (approval window, denied after 2 min without an answer), **Blocked** (the tool is not offered when blocked everywhere). The single tools are in the chapter [Tools](07-tools.md), the rules in the chapter [Permissions and approvals](06-permissions-and-approvals.md).
