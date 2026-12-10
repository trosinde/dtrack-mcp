# MCP clients

For your AI assistant to use the Dependency-Track tools, it must know the server. The page **Clients** in the Manager gives you a ready **setup prompt** for each client: you paste it into the assistant, and the assistant changes its own configuration. The page says: “Copy a setup prompt and paste it into the AI client – it changes its own configuration. Each client starts its own dtrack-mcp.exe --stdio; configs hold only the program path, never an API key.”

![Page Clients with one card each for Claude Code, OpenCode (WSL), Claude Desktop and VS Code / Copilot: setup prompt, where to paste it, the config entry and the status](images/clients.png)

Each card shows, from top to bottom: the **setup prompt**, where to paste it, the **config** entry the prompt adds, and the buttons. **Copy prompt** comes first.

The entry is the same for all clients:

| Item | Value |
|---|---|
| Server name | `dependency-track` |
| Program | `%LOCALAPPDATA%\DTrackMcp\current\dtrack-mcp.exe` (written out in the entry). For the portable version, the path in the extracted folder; OpenCode in WSL gets the same file as `/mnt/c/Users/<you>/AppData/Local/DTrackMcp/current/dtrack-mcp.exe`. |
| Argument | `--stdio` |

The entry contains no API key and no server URL. Keys stay encrypted in your user profile, never in a client configuration. At the bottom of the page, “Server program” shows the path with **Copy path** and the note “The path stays the same after updates.”

## Status per client

Each card shows its status:

| Status | Meaning |
|---|---|
| “active · …” | A server started by this client is connected right now |
| “set up” | The client's configuration has an entry for `dtrack-mcp` |
| “not set up” | No entry yet. OpenCode lives inside WSL; its file cannot be read from Windows, so its card never shows “set up”. |
| “check” (red) | The configuration file of the client is faulty, e.g. not valid JSON. The card shows the problem. The Manager then writes nothing into it. |

The **Overview** shows the same clients with “active”, “set up” or “not set up” and the button **Connect**.

## Setup prompt

**Copy prompt** copies the prompt of the card. Paste it where the card says:

| Client | Paste into | What the prompt asks the assistant to do |
|---|---|---|
| Claude Code | “Paste into Claude Code” | Run `claude mcp add --scope user dependency-track -- "<path>\dtrack-mcp.exe" --stdio` (removing an existing entry first with `claude mcp remove --scope user dependency-track`), then check with `claude mcp list` that “dependency-track” is connected |
| OpenCode (WSL) | “Paste into OpenCode” | Add or replace the entry directly under `mcp` in `~/.config/opencode/opencode.json` (or `opencode.jsonc`), with the Windows program called from WSL; then restart OpenCode |
| Claude Desktop | “Paste into Claude Code (Claude Desktop cannot edit its own config)” | Add or replace the entry under `mcpServers` in `%APPDATA%\Claude\claude_desktop_config.json`; then quit and restart Claude Desktop |
| VS Code / Copilot | “Paste into Copilot Chat in agent mode” | Add or replace the entry under `servers` in `%APPDATA%\Code\User\mcp.json`; then open “MCP: List Servers” and start “dependency-track” |

Every prompt that edits a file contains the rule “Make a backup copy of the file first, change nothing else (no tokens, headers or other servers either) and keep the JSON valid.” and the note that no tokens are to be added – DTrack MCP Manager manages them. The prompt holds only the program path: no API key, no server URL, no product names.

## Other ways

| Client | Button | What happens |
|---|---|---|
| Claude Code | **Copy command** | Copies `claude mcp add --scope user dependency-track -- "<path>\dtrack-mcp.exe" --stdio` to the clipboard. Run it in a terminal. |
| Claude Code | **Run** | Runs the same command directly if the Claude Code CLI is found. Otherwise it shows “Claude Code CLI (“claude”) not found. Copy the command and run it in a terminal.” |
| Claude Desktop | **Write to config** | “Or “Write to config”: adds the server to claude_desktop_config.json of this user. A backup is kept.” |
| VS Code / Copilot | **Write to config** | “Or “Write to config”: adds the server to the user mcp.json of VS Code. A backup is kept.” – so it applies to all workspaces |
| OpenCode, Claude Desktop, VS Code | **Copy JSON** | Copies the config entry to paste by hand |
| Claude Code, Claude Desktop, VS Code | **Remove** | Removes the `dependency-track` entry again (Claude Code with `claude mcp remove --scope user dependency-track`) |

**Write to config** changes the file in place: only the entry `dependency-track` is added or replaced, other entries and comments stay. An existing file is first copied to `<file>.dtrack-mcp-backup-<yyyyMMddHHmmss>`. The Manager then reports “Added to” with the path and the backup, and “Restart the client so it loads the server.” If the file cannot be changed, it reports “Not added” and “The file was not changed.”

Restart the client afterwards.

## Configuration by hand

**Claude Code**

```powershell
claude mcp add --scope user dependency-track -- "%LOCALAPPDATA%\DTrackMcp\current\dtrack-mcp.exe" --stdio
```

In the command the page copies, the path is written out instead of `%LOCALAPPDATA%`.

**Claude Desktop** (`%APPDATA%\Claude\claude_desktop_config.json`):

```json
{ "mcpServers": { "dependency-track": { "command": "C:\\Users\\<you>\\AppData\\Local\\DTrackMcp\\current\\dtrack-mcp.exe", "args": ["--stdio"] } } }
```

**OpenCode in WSL2** (`~/.config/opencode/opencode.json`):

```json
{ "mcp": { "dependency-track": { "type": "local", "command": ["/mnt/c/Users/<you>/AppData/Local/DTrackMcp/current/dtrack-mcp.exe", "--stdio"], "enabled": true } } }
```

**VS Code** (user `mcp.json`, `%APPDATA%\Code\User\mcp.json`):

```json
{ "servers": { "dependency-track": { "type": "stdio", "command": "C:\\Users\\<you>\\AppData\\Local\\DTrackMcp\\current\\dtrack-mcp.exe", "args": ["--stdio"] } } }
```

No API key appears in any client configuration: the server reads it from its own encrypted store.

## Test question

Under “Try it”, the page shows: “Ask your AI client something like:”

- “Which releases on DTRACK are affected by CVE-2021-44228?”
- “What is new in the latest release of Atlas compared to the one before?”
- “How was CVE-2021-44832 assessed in other releases? Copy it to the open ones as a dry run.”

The connection and product names come from your default connection and its product tree. A simple check is also: *“List the Dependency-Track connections.”* The answer names each connection with version, API key state and the key's rights.

If the assistant does not know the tools, restart the client; check the status of the card and the [Messages and troubleshooting](09-messages-and-troubleshooting.md).

## Several clients at once

Every client starts its own server, and several servers at the same time are normal. All of them use the same connections, permissions and log; the Manager shows each active session on the **Overview**.
