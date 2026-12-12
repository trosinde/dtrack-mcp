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
The Clients page SHALL set up the server as "dependency-track" for Claude Code (command, "Run", "Remove"), OpenCode in WSL (snippet with the `/mnt/c/…` path), Claude Desktop and VS Code ("Write to config", "Remove"). Client configs MUST contain only the program path, never an API key. Writing a config SHALL keep other entries, back up the file first and refuse a file with invalid JSON without changing it. A "Try it" prompt SHALL name the default connection and the first product.

#### Scenario: Broken config
- **WHEN** `claude_desktop_config.json` contains invalid JSON
- **THEN** the Manager reports "Not added" and the file is not changed

### Requirement: API key reminders
The Manager SHALL show a tray reminder at most once a day per connection whose key expires within its reminder days or has expired.

#### Scenario: Key expires in 3 days
- **WHEN** the Manager runs on two checks the same day
- **THEN** the reminder is shown only once that day

### Requirement: Updates
An installed Manager SHALL check for updates (GitHub Releases, or the source named in `update.json`) and install one only after the user confirmed; before applying it MUST ask running servers to exit and abort when servers are still running. A portable copy MUST never offer updates.

#### Scenario: Portable copy
- **WHEN** the Manager runs from the portable zip
- **THEN** no update is offered
