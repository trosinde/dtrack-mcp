# mcp-adapter Specification

## Purpose
Defines the MCP side of `dtrack-mcp.exe`: the stdio server, the filtered tool list and its refresh, the choice of the connection, error results and the system tools.

## Requirements

### Requirement: Stdio server with clean stdout
`dtrack-mcp.exe --stdio` SHALL speak MCP over stdin/stdout as server `dtrack-mcp` with the tools capability `listChanged`. Stdout MUST carry only MCP messages; diagnostics, warnings and notes MUST go to stderr. Without `--stdio` and without the verb `connection` the program SHALL print its usage to stderr and exit with code 2.

#### Scenario: Initialize and list tools
- **WHEN** a client sends `initialize` and then `tools/list`
- **THEN** the server answers with server name `dtrack-mcp`, the server instructions and the visible tools, and writes nothing but JSON-RPC to stdout

#### Scenario: Started without arguments
- **WHEN** `dtrack-mcp` is started without `--stdio`
- **THEN** it prints "Usage:  dtrack-mcp --stdio" to stderr and exits with code 2

### Requirement: Tool errors are tool results
A failing tool call SHALL return a `CallToolResult` with `isError` true and an English message that says what to do; it MUST NOT become a JSON-RPC protocol error. Every message MUST pass through `SecretScrubber` before it leaves the server.

#### Scenario: Unknown tool
- **WHEN** a client calls a tool name that is not in the catalogue
- **THEN** the result is an error with the text "Unknown tool “<name>”."

#### Scenario: Dependency-Track error
- **WHEN** Dependency-Track answers 401 for a call
- **THEN** the result is an error "API key for connection <name> rejected (401) – expired, revoked or its owner suspended; replace it in DTrack MCP Manager (or: dtrack-mcp connection set-key <name>)." and the key never appears in it

### Requirement: Client name from the handshake
The server SHALL map the MCP `clientInfo.name` to a display name ("Claude Code", "Claude Desktop", "OpenCode", "VS Code / Copilot", otherwise the reported name, or "unknown") and use it in audit records, approval requests and the attribution comment.

#### Scenario: Claude Code calls a tool
- **WHEN** the client reported `claude-code` in `initialize` and calls a tool
- **THEN** the audit record and any approval request name the client "Claude Code"

### Requirement: Connection selection
Every tool that talks to Dependency-Track SHALL accept an optional `connection` parameter. Without it the server MUST use the default connection, or the only connection when exactly one exists. Names MUST match case-insensitively.

#### Scenario: Unknown connection
- **WHEN** a tool is called with `connection` "TEST" and only "PROD" and "QA" exist
- **THEN** the result is an error "Unknown connection “TEST”. Configured: PROD, QA."

#### Scenario: No connection configured
- **WHEN** a tool is called and no connection exists
- **THEN** the result is an error "No Dependency-Track connection configured – add one in DTrack MCP Manager (or: dtrack-mcp connection add NAME URL)."

#### Scenario: Several connections without a default
- **WHEN** two connections exist, none is default, and `connection` is omitted
- **THEN** the result is an error "No default connection set. Give “connection”: <names>."

### Requirement: Filtered tool list with connection names
`tools/list` SHALL leave out a tool that is blocked on every connection and every project. The `connection` parameter schema MUST list the configured connection names as `enum` and name the default. A tool blocked on some connections MUST say so in its description ("Not available on connection(s): …"). Write tools SHALL be annotated destructive, read tools read-only.

#### Scenario: Default settings
- **WHEN** a connection exists and no permission is set
- **THEN** the read tools are listed with the connection names in the schema and `dtrack_set_analysis` and `dtrack_copy_analysis` are not listed

#### Scenario: Triage write switched on for one product
- **WHEN** "Triage write" is set to Ask on one product node
- **THEN** `dtrack_set_analysis` and `dtrack_copy_analysis` appear in the tool list

### Requirement: Tool list follows configuration changes
The server SHALL watch the data folder for changed `*.json` files and the Manager's "reload" message and MUST send `notifications/tools/list_changed` when the visible tool set (names, descriptions, schemas) changed.

#### Scenario: Permissions edited while the server runs
- **WHEN** the Manager saves `permissions.json` and a tool becomes blocked everywhere
- **THEN** the server sends `notifications/tools/list_changed` and the next `tools/list` no longer contains the tool

### Requirement: System tools
`ping` and `dtrack_list_connections` SHALL always be allowed and MUST work without contacting Dependency-Track. `dtrack_list_connections` SHALL list per connection name, URL, default flag, detected version, API key status ("missing", "rejected (401)", "expired", "expires <date>", "ok"), the key's relevant permissions and the number of hidden projects – never the key.

#### Scenario: Ping without Dependency-Track
- **WHEN** `ping` is called while no Dependency-Track is reachable
- **THEN** the answer starts with "pong" and names the server `dtrack-mcp`

### Requirement: Server instructions
The server SHALL send instructions that explain the hierarchy and paths, which tool answers which question, the dry-run rule for writes, the analysis rules, and per connection its name, default flag, Dependency-Track version and missing features or the reason it is unsupported.

#### Scenario: Instance older than 5.2
- **WHEN** a connection runs Dependency-Track 5.1
- **THEN** the instructions list it "without service-account API keys (5.2+)"
