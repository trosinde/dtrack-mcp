# MCP clients

For your AI assistant to use the Dependency-Track tools, it must know the server. The page **Clients** in the Manager adds it with one click or provides a prompt with which the assistant sets itself up.

![Page Clients with the cards Claude and GitHub Copilot, each with a toggle between command-line and desktop variant; the card OpenCode follows below](images/clients.png)

The entry is the same for all clients:

| Item | Value |
|---|---|
| Server name | `dependency-track` |
| Program | `%LOCALAPPDATA%\DTrackMcp\current\dtrack-mcp.exe` (written out in the entry). For the portable version, the path in the extracted folder. For OpenCode in WSL, the same path as `/mnt/c/…`. |
| Argument | `--stdio` |

The entry contains no API key, no server URL and no product names. API keys stay encrypted in your user profile, never in a client configuration. At the top of the page, “Program” shows the path to the server with “Copy path” and the note “The path stays the same after updates. Every change makes a backup of the client file first.”

## One card per tool

The page has one card per tool. Each card has a toggle at the top right between the command-line and the desktop variant; it starts on the command-line side. A dot on each half of the toggle shows the status of that side, so you see both without switching.

| Tool | CLI | Desktop |
|---|---|---|
| Claude | Claude Code | Claude Desktop |
| GitHub Copilot | Copilot CLI | VS Code |
| OpenCode | OpenCode | OpenCode Desktop |

A side shows its name, “CLI” or “Desktop”, the status, where the entry is written, the entry itself, the buttons, the section “Setup prompt” and the test question.

## Status

| Status | Meaning |
|---|---|
| “set up” | The client has an entry for `dtrack-mcp.exe`. For OpenCode with the detected format: “set up · format 1.x” or “set up · format 2.x”. |
| “not set up” | No entry yet |
| “check” (yellow) | OpenCode only: the entry `dependency-track` is under `mcp` and under `mcp` → `servers`. The side shows ““dependency-track” is under “mcp” and under “mcp” → “servers” – keep one”. |
| “File faulty” (red) | The configuration file of the client is not valid JSON. The Manager then writes nothing into it. |
| “copy to set up” | OpenCode in WSL: the Manager cannot see or write the file in WSL; copy the entry or the prompt. |
| “uses OpenCode config” | OpenCode Desktop: green when OpenCode is set up. |

If the Copilot CLI is not on the PATH, the Copilot CLI side says “Copilot CLI (“copilot”) not found on PATH – copy the command or write the file.” Writing the file still works.

The **Overview** shows the clients at the bottom with “active”, “set up”, “not set up” or “check” (configuration file faulty) and the link “Connect”. OpenCode on Windows and in WSL share one row there.

## One-click setup

| Side | Button | What happens |
|---|---|---|
| Claude Code | “Run” | Runs `claude mcp add --scope user dependency-track -- "<path>\dtrack-mcp.exe" --stdio` if the Claude Code CLI is found. Otherwise it shows “Claude Code CLI (“claude”) not found. Copy the command and run it in a terminal.” |
| Claude Code | “Copy command” | Copies the same command to the clipboard. Run it in a terminal. |
| Claude Desktop | “Write to config” | Adds the server under `mcpServers` in `%APPDATA%\Claude\claude_desktop_config.json` |
| Copilot CLI | “Write to config” | Adds the server under `mcpServers` in `%USERPROFILE%\.copilot\mcp-config.json` |
| Copilot CLI | “Copy command” | Copies `copilot mcp add dependency-track -- "<path>\dtrack-mcp.exe" --stdio` to the clipboard |
| VS Code | “User mcp.json” | Adds the server under `servers` in `%APPDATA%\Code\User\mcp.json`, so it applies to all workspaces |
| VS Code | “Workspace .vscode/mcp.json …” | Asks for a workspace folder and adds the server to its `.vscode\mcp.json` |
| OpenCode (Windows) | “Write to config” | Adds the server to `%USERPROFILE%\.config\opencode\opencode.jsonc` (or `opencode.json`): directly under `mcp` for OpenCode 1.x, under `mcp` → `servers` for 2.x – the Manager takes the format the file already uses; a new file gets 1.x. Comments in the file are kept. |
| OpenCode (Windows, WSL) | “Copy JSON” | Copies the entry. With “OpenCode runs in: WSL” it uses the `/mnt/c/…` path. |
| Claude Code | “Remove” | Runs `claude mcp remove --scope user dependency-track` |
| Claude Desktop, Copilot CLI, VS Code, OpenCode (Windows) | “Remove” | Asks first, then removes the entry `dependency-track` from the file (VS Code: the user file; OpenCode: from both levels). Other servers stay. |
| OpenCode Desktop | “Copy config path” | OpenCode Desktop has no configuration of its own: it uses the configuration of the OpenCode server it connects to (Windows or WSL). |

When writing to a file:

- The Manager only changes its own entry `dependency-track`. Other servers and settings stay unchanged and are never moved.
- It first makes a backup next to the file: `<file>.dtrack-mcp-backup-<YYYYMMDDhhmmss>`.
- It then reports “Added” with the path of the file and of the backup. If it cannot write, it reports “Not added” and “The file was not changed.” with the reason.

Then restart the client so it loads the server.

## Setup prompt

Each side with an entry has the section “Setup prompt”. The text is folded; “Show prompt” unfolds it, “Hide prompt” folds it again. “Copy prompt” copies the full text in both states. Paste it into the assistant; the assistant then sets up the server itself. This helps if you want to follow the entry or if a file was edited by hand.

| Side | Where to paste | What the prompt asks for |
|---|---|---|
| Claude Code | “Paste into Claude Code” | Run the command `claude mcp add …`, remove an existing entry first, check the result with `claude mcp list` |
| Claude Desktop | “for an assistant with file access (e.g. Claude Code)” | Edit `claude_desktop_config.json`, add or replace the entry under `mcpServers`, then restart Claude Desktop |
| Copilot CLI | “Paste into Copilot CLI” | Run `copilot mcp add …`, replace an existing entry in `~/.copilot/mcp-config.json`, check the result with `copilot mcp list` |
| VS Code | “Paste into Copilot Chat in agent mode” | Add or replace the entry under `servers` in the user file `mcp.json`, then open “MCP: List Servers” in VS Code and start `dependency-track` |
| OpenCode | “Paste into OpenCode” | Run `opencode --version` first, then add or replace the entry directly under `mcp` (1.x) or under `mcp` → `servers` (2.x), move no other servers, then restart OpenCode. With WSL the prompt names `~/.config/opencode/opencode.json` and the `/mnt/c/…` path. |

All prompts ask the assistant to back up the file first, change nothing else (no tokens, headers or other servers either) and write valid JSON. They contain no API key, no server URL and no product name, so you can pass them on safely.

The prompt for Claude Desktop asks for editing a file. Paste it into an assistant with file access, e.g. Claude Code.

## Configuration by hand

If you prefer to edit the files yourself, use these entries. In the entries the page copies, your user name is already filled in.

**Claude Code**

```powershell
claude mcp add --scope user dependency-track -- "%LOCALAPPDATA%\DTrackMcp\current\dtrack-mcp.exe" --stdio
```

**Claude Desktop** (`%APPDATA%\Claude\claude_desktop_config.json`):

```json
{ "mcpServers": { "dependency-track": { "command": "C:\\Users\\<you>\\AppData\\Local\\DTrackMcp\\current\\dtrack-mcp.exe", "args": ["--stdio"] } } }
```

**GitHub Copilot CLI** (`%USERPROFILE%\.copilot\mcp-config.json`):

```json
{ "mcpServers": { "dependency-track": { "type": "local", "command": "C:\\Users\\<you>\\AppData\\Local\\DTrackMcp\\current\\dtrack-mcp.exe", "args": ["--stdio"], "tools": ["*"] } } }
```

**VS Code** (user `mcp.json`, `%APPDATA%\Code\User\mcp.json`):

```json
{ "servers": { "dependency-track": { "type": "stdio", "command": "C:\\Users\\<you>\\AppData\\Local\\DTrackMcp\\current\\dtrack-mcp.exe", "args": ["--stdio"] } } }
```

**OpenCode 1.x in WSL** (`~/.config/opencode/opencode.json`):

```json
{ "mcp": { "dependency-track": { "type": "local", "command": ["/mnt/c/Users/<you>/AppData/Local/DTrackMcp/current/dtrack-mcp.exe", "--stdio"], "enabled": true } } }
```

**OpenCode 2.x** has one more level: `{ "mcp": { "servers": { "dependency-track": { … } } } }`. On Windows use the path `C:\\Users\\<you>\\…` as above.

## Test question

After restarting the client, check the setup with the test question shown on each side:

> Which releases are affected by CVE-2021-44228?

The assistant should name the affected releases with their path, e.g. “Atlas / Alpha / Alpha 3.1”, or say that none is affected. When the product tree of your default connection is applied, the side also suggests a second question with its first visible product, e.g.:

> What is new in the latest release of Atlas compared to the one before?

A simple check is also: *“List the Dependency-Track connections.”* The answer names each connection with version, API key state and the key's rights.

If there is no answer or the assistant does not know the tools:

- Was the client really restarted? Many clients load their servers only at start.
- Does the side show “set up”? If not, add it again.
- Is a connection configured (see [Connections and products](04-connections-and-products.md))? Without one, the server tells the assistant that no connection is configured yet.
- Does the call appear in the **Activity log**? More causes are in [Messages and troubleshooting](09-messages-and-troubleshooting.md).

## Several clients at once

Each client starts its own instance of `dtrack-mcp.exe`. All instances use the same connections and permissions. The Manager shows active clients on the **Overview**.

If you change connections or permissions in the Manager, running servers reload them by themselves; restarting the client is not needed. **Restart** on the **Overview** makes all running servers reload connections and permissions immediately.
