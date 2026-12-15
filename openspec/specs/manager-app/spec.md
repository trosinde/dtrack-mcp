# manager-app Specification

## Purpose
Describes DTrack MCP Manager, the tray app that manages connections, the product hierarchy, tool permissions, approvals, the activity log, MCP clients and updates without admin rights.

## Requirements

### Requirement: Tray app without admin rights
DTrack MCP Manager SHALL run as a single instance per user in the notification area without admin rights. The tray menu SHALL offer the pages, "Show open approval (<n>)" and "Stop all server instances" / "Resume all server instances". "Start with Windows" SHALL use the per-user Run key (HKCU).

#### Scenario: Second start
- **WHEN** the Manager is started while it already runs
- **THEN** the running instance shows its window and the second one exits

#### Scenario: Autostart
- **WHEN** the user ticks "Start with Windows"
- **THEN** a value is written under HKCU `…\Run` and nothing outside the user profile

### Requirement: Tray status
The tray icon MUST show the violet hexagon logo (`#6B3FD4`, not a square tile, so it is told apart from the SonarQube MCP Manager) while running, add a yellow dot when an approval waits or a key expires soon, add a red dot when a connection is not usable, and turn grey with pause bars when the server instances are stopped.

#### Scenario: Approval waiting
- **WHEN** a server asks for approval
- **THEN** the tray icon shows a yellow dot until the approval is answered or times out

### Requirement: Navigation and pages
The main window SHALL have the pages "Overview", "Connections", "Tools & permissions", "Activity log" and "Clients". Leaving a page with unsaved changes MUST ask whether to save, discard or stay. The footer SHALL show version, "User installation · no admin" or "Portable · no admin", and the update status.

#### Scenario: Unsaved permissions
- **WHEN** the user changes a mode and opens another page
- **THEN** the Manager asks "Save changed permissions?" before leaving

### Requirement: Overview
The Overview SHALL show the server status ("MCP server running" / "MCP server stopped") with "Stop"/"Resume" and "Restart", the active AI sessions, the figures from the log (calls today, assessments changed today, errors in 24 h, open approvals) and one row per connection with version, key status pill and the key's rights ("read · write · policy", "?" when not tested).

#### Scenario: Stop from the Overview
- **WHEN** the user clicks "Stop"
- **THEN** every running server refuses calls until "Resume"

### Requirement: Clients on the Overview
The Overview SHALL list the clients Claude Code, Claude Desktop, GitHub Copilot CLI, VS Code / Copilot and OpenCode with "active", "set up", "not set up" or "check".

#### Scenario: Copilot CLI listed
- **WHEN** Copilot CLI is set up and not connected
- **THEN** the Overview shows "GitHub Copilot CLI" with "set up"

### Requirement: Connections page
The Connections page SHALL edit name, URL, default, plain-HTTP confirmation, key expiry, reminder days and the audit comment toggle of a connection, replace the API key (a masked placeholder is shown, never the key) and run the connection test. The test MUST show version, key kind and each permission; a new key MUST be testable before it is saved. Changing the URL MUST forget the detected version, rights and tree. Removing a connection SHALL delete its key and its tree.

#### Scenario: Test a new key
- **WHEN** the user types a new key and clicks "Test"
- **THEN** the key is tested without being saved and the result lists version and rights

#### Scenario: First test applies the tree
- **WHEN** a connection is tested for the first time
- **THEN** the product tree is applied at once; a later test with a changed tree points to the review on "Tools & permissions" and keeps the applied tree

### Requirement: Setup wizard
On first start and for "+ Connection" a wizard "Set up a new connection" SHALL lead through the steps "Connection", "Products", one step per selected product and "Summary", shown as step pills; MCP clients are not part of it. "Next" MUST require a passed connection test. Duplicate names and a missing key MUST be refused before testing. Nothing MUST be saved before "Apply" on the summary.

#### Scenario: Passed test
- **WHEN** the test passes
- **THEN** the wizard shows "Connection test passed · Dependency-Track <version> · <n> releases visible" with the rights of the key and enables "Next"

### Requirement: Product discovery table
Step "Products" SHALL list the top-level products of the product tree with a header naming host, products, releases and the time the rights were checked, a filter "All products" / "New only" / "Already set up" with counts and "Select all". Per product it SHALL show the key's rights per tool group (yes / no / n/a) and the status "new" or "already set up". Parents the key cannot see SHALL be placeholders that cannot be selected.

#### Scenario: Header
- **WHEN** the key sees 3 products with 6 releases
- **THEN** the header reads "<host> · 3 products, 6 releases visible to this API key · rights checked <HH:mm>"

#### Scenario: Key without VIEW_POLICY_VIOLATION
- **WHEN** the key lacks VIEW_POLICY_VIOLATION
- **THEN** every product shows "no" under Policies

### Requirement: Modes per product in the wizard
Each product step SHALL offer Allowed / Ask / Blocked per tool group with the inherited mode pre-set, locked to Blocked with the reason when the key lacks the right, and "Skip the rest". "Apply" SHALL save connection, key, the unticked products as hidden, only the changed modes on the product node and the product tree.

#### Scenario: Unticked product and changed mode
- **WHEN** the user unticks "Nova", sets "Triage write" to Ask on "Atlas" and applies
- **THEN** the connection is saved with "Nova" hidden and `permissions.json` holds only Triage write = Ask on the node "Atlas"

### Requirement: Discover products
"Discover products" on the page Connections SHALL open the wizard "Discover products · <connection>" at step "Products", read the product tree with the stored key and mark products that are not hidden as "already set up".

#### Scenario: Existing connection
- **WHEN** the user clicks "Discover products" for PROD with "Lab Secret 1.0" hidden
- **THEN** "Atlas" and "Nova" show "already set up", "Lab Secret 1.0" shows "new" and can be ticked

### Requirement: Tools and permissions matrix
"Tools & permissions" SHALL show per connection a matrix with rows for the defaults, the connection and every project of the applied product tree (placeholders greyed) and columns per tool group; tool rows override their group. Clicking a cell SHALL cycle inherited → Allowed → Ask → Blocked → inherited; inherited modes are shown faded.

#### Scenario: Ask on a product
- **WHEN** the user sets "Triage write" to Ask on node "Alpha" and saves
- **THEN** `permissions.json` holds the mode for that node and every release below shows Ask as inherited

### Requirement: Effective result and page settings
Each cell SHALL show the effective result with the key's rights and visibility when it differs from the mode, e.g. "Blocked · no right" or "Blocked · not visible". The page SHALL also mark projects not visible and edit "Max findings per job" (`MaxWriteFindings` in `config.json`).

#### Scenario: Key without write right
- **WHEN** "Triage write" is Ask on a product and the key lacks `VULNERABILITY_ANALYSIS_UPDATE`
- **THEN** the cell shows "Blocked · no right"

### Requirement: Rescan and Apply
"Rescan" SHALL read the live product tree (GET only) and list new, moved and removed projects against the applied tree; "Apply" MUST store the scanned tree so permissions follow it. A scan not applied yet SHALL be remembered until applied or forgotten.

#### Scenario: Moved release
- **WHEN** a rescan finds a release moved to another node
- **THEN** it is listed as moved with old and new path, and permissions change only after "Apply"

### Requirement: Approval window
For each approval request the Manager SHALL show a window with the headline "<client> wants to …", tool, connection, project(s), why it asks (the level that set Ask), and a countdown "Denied in m:ss"; Deny and Allow answer the server. For writes it MUST show the new values, comment, details, source, preview and the targets with state before → after or "skipped · <reason>", and the Allow button "Allow <n> changes". Comment and details text MUST NOT be stored by the Manager.

#### Scenario: Copy approval
- **WHEN** a copy job asks for approval
- **THEN** the window shows the source release, the assessment and the skipped targets with reasons

### Requirement: Activity log page
The Activity log SHALL list the tool calls of today, 7 days or 30 days, newest first, with filters for client, connection and result ("Errors", "Denied / blocked", "Waiting", "Write jobs and previews"), a summary line, and the note "Every tool call, kept 30 days. No API keys, no comment or details texts." Selecting a write job SHALL show its preview, approval and result per finding; a waiting row SHALL open its approval. The filtered rows SHALL be exportable as CSV.

#### Scenario: Write job details
- **WHEN** the user selects an executed write job
- **THEN** the details show job ID, user and client, connection, preview, approval and "<done> done, <skipped> skipped, <failed> failed"

### Requirement: Client setup
The page "Clients" SHALL be titled "Connect MCP clients" and show the note that each client starts `dtrack-mcp.exe --stdio` itself and API keys stay in the user profile, the program path with "Copy path", and one card per tool: Claude, GitHub Copilot and OpenCode. It SHALL set up the server as "dependency-track". Client configs MUST contain only the program path, never an API key or a server URL.

#### Scenario: Path shown
- **WHEN** the app runs from the installed location
- **THEN** the path `%LOCALAPPDATA%\DTrackMcp\current\dtrack-mcp.exe` is shown with a copy button and the note that it stays the same after updates

#### Scenario: Broken config
- **WHEN** `claude_desktop_config.json` contains invalid JSON
- **THEN** the side shows "File faulty", and "Write to config" reports "Not added" and the file is not changed

### Requirement: Detect configured clients
For Claude Code, Claude Desktop, Copilot CLI, VS Code and OpenCode the Manager SHALL detect whether a `dependency-track` entry pointing to `dtrack-mcp` exists and show "set up" or "not set up".

#### Scenario: Detect existing entry
- **WHEN** `claude_desktop_config.json` contains a server entry `dependency-track` pointing to `dtrack-mcp.exe`
- **THEN** Claude Desktop shows "set up"

### Requirement: Claude Code command
Claude Code SHALL offer "Run", which runs `claude mcp add --scope user dependency-track -- "<exe>" --stdio`, "Copy command" and "Remove".

#### Scenario: Claude CLI missing
- **WHEN** `claude` is not on PATH and the user clicks "Run"
- **THEN** the Manager says that the CLI was not found and to copy the command

### Requirement: API key reminders
The Manager SHALL show a tray reminder at most once a day per connection whose key expires within its reminder days or has expired.

#### Scenario: Key expires in 3 days
- **WHEN** the Manager runs on two checks the same day
- **THEN** the reminder is shown only once that day

### Requirement: Updates
An installed Manager SHALL check for updates (GitHub Releases, or the source named in `update.json`) and install one
only after the user confirmed; before applying it MUST ask running servers to exit and abort when servers are still
running. A portable copy MUST never offer updates. The installed Manager SHALL check silently at start unless
`update.json` turns the check off.

#### Scenario: Update needs confirmation
- **WHEN** an update is available and the user declines the confirmation
- **THEN** nothing is downloaded or installed

#### Scenario: Server still running
- **WHEN** a server does not exit within 5 seconds
- **THEN** the update is aborted and the Manager says that MCP servers are still running

#### Scenario: Portable copy
- **WHEN** the Manager runs from the portable zip
- **THEN** no update is offered

### Requirement: Update schedule and channel
The installed Manager SHALL check silently at start and every six hours while it runs, unless the update settings turn
the check off. A prerelease installation (version with `-`) SHALL also consider prereleases; a regular installation
SHALL NOT.

#### Scenario: Release while the Manager runs
- **WHEN** the Manager has been running for a day and a newer release appears
- **THEN** within six hours the footer shows that an update is available, and nothing is installed until the user confirms

#### Scenario: Release candidate follows release candidates
- **WHEN** 1.3.0-rc.1 is installed and 1.3.0-rc.2 is released
- **THEN** 1.3.0-rc.2 is offered; with 1.2.0 installed it is not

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
