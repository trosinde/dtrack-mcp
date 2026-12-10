# MCP clients

For your AI assistant to use the Dependency-Track tools, it must know the server. The page **Clients** in the Manager adds it with one click or provides a prompt with which the assistant sets itself up: “Each client starts its own dtrack-mcp.exe --stdio. Client configs hold only the program path – never an API key.”

![Page Clients with one card each for Claude Code, OpenCode (WSL), Claude Desktop and VS Code / Copilot, their status and the server program path](images/clients.png)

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

## One-click setup

| Client | Button | What happens |
|---|---|---|
| Claude Code | **Copy command** | Copies `claude mcp add --scope user dependency-track -- "<path>\dtrack-mcp.exe" --stdio` to the clipboard. Run it in a terminal. |
| Claude Code | **Run** | Runs the same command directly if the Claude Code CLI is found. Otherwise it shows “Claude Code CLI (“claude”) not found. Copy the command and run it in a terminal.” |
| Claude Desktop | **Write to config** | “Adds the server to claude_desktop_config.json of this user. A backup is kept.” – under `mcpServers` in `%APPDATA%\Claude\claude_desktop_config.json` |
| VS Code / Copilot | **Write to config** | “Adds the server to the user mcp.json of VS Code. A backup is kept.” – under `servers` in `%APPDATA%\Code\User\mcp.json`, so it applies to all workspaces |
| OpenCode (WSL) | **Copy** | Copies the snippet for `~/.config/opencode/opencode.json` inside WSL, with the WSL path |
| Claude Desktop, VS Code | **Copy JSON** | Copies the entry to paste by hand |
| every card | **Copy setup prompt** | See [Setup prompt](#setup-prompt) |
| Claude Code, Claude Desktop, VS Code | **Remove** | Removes the `dependency-track` entry again (Claude Code with `claude mcp remove --scope user dependency-track`) |

**Write to config** changes the file in place: only the entry `dependency-track` is added or replaced, other entries and comments stay. An existing file is first copied to `<file>.dtrack-mcp-backup-<yyyyMMddHHmmss>`. The Manager then reports “Added to” with the path and the backup, and “Restart the client so it loads the server.” If the file cannot be changed, it reports “Not added” and “The file was not changed.”

Restart the client afterwards.

## Setup prompt

**Copy setup prompt** copies a prompt you paste into the assistant; the assistant then sets up the server itself. For Claude Code it asks the assistant to run the `claude mcp add` command; for the other clients it names the file and the exact entry, with the rule “Make a backup copy of the file first, change nothing else (no tokens, headers or other servers either) and keep the JSON valid.” and the note that no tokens are to be added – DTrack MCP Manager manages them.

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
