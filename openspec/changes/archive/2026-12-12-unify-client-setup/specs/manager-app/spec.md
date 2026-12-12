## MODIFIED Requirements

### Requirement: Client setup
The page "Clients" SHALL be titled "Connect MCP clients" and show the note that each client starts `dtrack-mcp.exe --stdio` itself and API keys stay in the user profile, the program path with the note that it stays the same after updates and "Copy path", and one card per tool: Claude (Claude Code, Claude Desktop), GitHub Copilot (Copilot CLI, VS Code) and OpenCode (OpenCode, OpenCode Desktop). It SHALL set up the server as "dependency-track". For Claude Code, Claude Desktop, Copilot CLI, VS Code and OpenCode the Manager SHALL detect whether a `dependency-track` entry pointing to `dtrack-mcp` exists and show "set up" or "not set up". Client configs MUST contain only the program path, never an API key or a server URL. Claude Code SHALL offer "Run", "Copy command" and "Remove".

#### Scenario: Detect existing entry
- **WHEN** `claude_desktop_config.json` contains a server entry `dependency-track` pointing to `dtrack-mcp.exe`
- **THEN** Claude Desktop shows "set up"

#### Scenario: Path shown
- **WHEN** the app runs from the installed location
- **THEN** the path `%LOCALAPPDATA%\DTrackMcp\current\dtrack-mcp.exe` is shown with a copy button

#### Scenario: Broken config
- **WHEN** `claude_desktop_config.json` contains invalid JSON
- **THEN** the side shows "File faulty", and "Write to config" reports "Not added" and the file is not changed

### Requirement: Overview
The Overview SHALL show the server status ("MCP server running" / "MCP server stopped") with "Stop"/"Resume" and "Restart", the active AI sessions, the figures from the log (calls today, assessments changed today, errors in 24 h, open approvals), one row per connection with version, key status pill and the key's rights ("read · write · policy", "?" when not tested), and the clients Claude Code, Claude Desktop, GitHub Copilot CLI, VS Code / Copilot and OpenCode with "active", "set up", "not set up" or "check".

#### Scenario: Stop from the Overview
- **WHEN** the user clicks "Stop"
- **THEN** every running server refuses calls until "Resume"

#### Scenario: Copilot CLI listed
- **WHEN** Copilot CLI is set up and not connected
- **THEN** the Overview shows "GitHub Copilot CLI" with "set up"

## ADDED Requirements

### Requirement: CLI and Desktop toggle
Each tool card SHALL have a toggle between its command-line and desktop side ("Claude Code | Claude Desktop", "Copilot CLI | VS Code", "OpenCode | OpenCode Desktop") with a status dot on each side. It SHALL start on the command-line side and show one side at a time.

#### Scenario: Toggle side
- **WHEN** the user clicks "Claude Desktop" on the Claude card
- **THEN** the card shows the Claude Desktop side with its status, entry and prompt

### Requirement: Content of a client side
A side SHALL show its name, "CLI" or "Desktop", the status, the location, the entry, the actions, the section "Setup prompt" with its target, "Show prompt"/"Hide prompt" and "Copy prompt", and the test question. The prompt text SHALL be folded by default; "Copy prompt" SHALL copy the full prompt in either state.

#### Scenario: Unfold prompt
- **WHEN** the user clicks "Show prompt"
- **THEN** the prompt text is shown and the button reads "Hide prompt"

#### Scenario: Copy prompt while folded
- **WHEN** the user clicks "Copy prompt" on the OpenCode side while the prompt is folded
- **THEN** the full OpenCode setup prompt is on the clipboard

### Requirement: File-based clients
For Claude Desktop (`%APPDATA%\Claude\claude_desktop_config.json`), Copilot CLI (`%USERPROFILE%\.copilot\mcp-config.json`), OpenCode (`%USERPROFILE%\.config\opencode\opencode.jsonc` or `opencode.json`) and VS Code (user `%APPDATA%\Code\User\mcp.json` or workspace `.vscode\mcp.json`) the Manager SHALL add or update only its own entry, keep all other content, back up an existing file first and refuse a file with invalid JSON without changing it.

#### Scenario: Keep other servers
- **WHEN** the Claude Desktop config already lists other MCP servers
- **THEN** after writing they are unchanged and `dependency-track` is added

#### Scenario: JSONC comments kept
- **WHEN** `opencode.jsonc` contains comments
- **THEN** the comments are still present after writing

### Requirement: Remove a client entry
"Remove" SHALL delete the `dependency-track` entry of Claude Code (with `claude mcp remove`), Claude Desktop, Copilot CLI, VS Code (user file) and OpenCode on Windows. For the file-based clients it SHALL ask first, back up the file and keep all other content; for OpenCode it SHALL remove the entry from both levels.

#### Scenario: Remove from OpenCode 2.x
- **WHEN** `opencode.json` holds `dependency-track` and `other` under `mcp` → `servers` and the user confirms "Remove"
- **THEN** `dependency-track` is gone, `other` is unchanged and a backup exists

### Requirement: GitHub Copilot CLI
For Copilot CLI the Manager SHALL offer "Write to config", which writes `{"type":"local","command":"<exe>","args":["--stdio"],"tools":["*"]}` under `mcpServers` → `dependency-track` in `%USERPROFILE%\.copilot\mcp-config.json`, and "Copy command" (`copilot mcp add dependency-track -- "<exe>" --stdio`). When `copilot` is not on PATH the side SHALL say so; writing the file SHALL still work.

#### Scenario: Copilot CLI detected
- **WHEN** `%USERPROFILE%\.copilot\mcp-config.json` contains `mcpServers` → `dependency-track` pointing to `dtrack-mcp.exe`
- **THEN** Copilot CLI shows "set up"

#### Scenario: Write without the CLI
- **WHEN** `copilot` is not on PATH and "Write to config" is clicked
- **THEN** the entry is written and the hint “Copilot CLI (“copilot”) not found on PATH – copy the command or write the file.” is shown

### Requirement: OpenCode configuration format
The Manager SHALL detect the OpenCode format from the existing file (2.x when `mcp` holds an object `servers`, otherwise 1.x), write the entry on that level (1.x: `mcp` → `dependency-track`, 2.x: `mcp` → `servers` → `dependency-track`), never move other servers, and show "set up · format 1.x" or "set up · format 2.x".

#### Scenario: New file
- **WHEN** no OpenCode config exists and the entry is written
- **THEN** `dependency-track` is directly under `mcp` and the status is "set up · format 1.x"

#### Scenario: 2.x file
- **WHEN** `opencode.json` contains `"mcp": { "servers": { "other": { … } } }` and the entry is written
- **THEN** `dependency-track` is added under `mcp` → `servers`, `other` is unchanged and the status is "set up · format 2.x"

### Requirement: OpenCode entry on both levels
When the `dependency-track` entry exists both under `mcp` and under `mcp` → `servers`, the OpenCode side SHALL show "check" (yellow) with the hint ““dependency-track” is under “mcp” and under “mcp” → “servers” – keep one”. A `servers` key alone MUST NOT be reported.

#### Scenario: Entry on both levels
- **WHEN** `dependency-track` is under `mcp` and under `mcp` → `servers`
- **THEN** the OpenCode side shows "check" and the hint

### Requirement: OpenCode in WSL
The OpenCode side SHALL offer a switch "Windows | WSL". For WSL it SHALL show the entry with the program path as `/mnt/<drive>/…`, the location `~/.config/opencode/opencode.json (in WSL)`, the status "copy to set up", only the action "Copy JSON", and a WSL setup prompt; the Manager SHALL NOT write into WSL.

#### Scenario: WSL path
- **WHEN** the program path is `C:\Users\max.muster\AppData\Local\DTrackMcp\current\dtrack-mcp.exe` and WSL is chosen
- **THEN** the entry uses `/mnt/c/Users/max.muster/AppData/Local/DTrackMcp/current/dtrack-mcp.exe`

### Requirement: OpenCode Desktop
The OpenCode Desktop side SHALL show no entry and no prompt, but the text “No config of its own: uses the configuration of the OpenCode server it connects to (Windows or WSL).” and the status of the OpenCode side.

#### Scenario: Desktop mirrors the CLI status
- **WHEN** OpenCode is set up
- **THEN** OpenCode Desktop shows "uses OpenCode config" in green

### Requirement: Setup prompt per client
For Claude Code, Claude Desktop, Copilot CLI, VS Code and OpenCode (Windows and WSL) the Manager SHALL provide a setup prompt in English that a user can paste into an AI assistant. It SHALL name the server name `dependency-track`, the program path, the client's config location and the exact entry, and SHALL tell the assistant to back up an edited file first, keep all other content and write valid JSON. It MUST NOT contain an API key, a server URL or a product name.

#### Scenario: Claude Code prompt
- **WHEN** the Claude Code prompt is shown
- **THEN** it asks to run `claude mcp add --scope user dependency-track -- "<exe>" --stdio` and to check the result with `claude mcp list`

#### Scenario: Copilot CLI prompt
- **WHEN** the Copilot CLI prompt is shown
- **THEN** it asks to run `copilot mcp add dependency-track -- "<exe>" --stdio`, to replace an existing entry in `~/.copilot/mcp-config.json` and to check the result with `copilot mcp list`

#### Scenario: OpenCode prompt checks the version
- **WHEN** the OpenCode prompt is shown
- **THEN** it asks to run `opencode --version` first, names the entry `"dependency-track": {"type":"local","command":["<exe>","--stdio"],"enabled":true}`, puts it directly under “mcp” for OpenCode 1.x and under “mcp” → “servers” for 2.x, and tells the assistant not to move other servers between the two levels

#### Scenario: Claude Desktop prompt for an assistant with file access
- **WHEN** the Claude Desktop prompt is shown
- **THEN** it is marked "for an assistant with file access (e.g. Claude Code)" and names `claude_desktop_config.json` with the `mcpServers` entry

### Requirement: Test question
Each side with a setup prompt SHALL show a test question for after the client restart: “Which releases are affected by CVE-2021-44228?” and, when the default connection has an applied product tree, “What is new in the latest release of <project> compared to the one before?” with its first visible product.

#### Scenario: Test question with product
- **WHEN** the first visible product of the default connection is "Atlas"
- **THEN** the test question includes “What is new in the latest release of Atlas compared to the one before?”
