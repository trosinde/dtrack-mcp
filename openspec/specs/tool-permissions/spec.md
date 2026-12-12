# tool-permissions Specification

## Purpose
Decides for every tool call whether it is allowed, asked or blocked, along the product hierarchy and limited by the rights of the API key and hidden projects.

## Requirements

### Requirement: Modes and defaults
Each tool SHALL run in one of three modes: Allowed (runs immediately, also without the Manager), Ask (needs approval per call) and Blocked (refused). Read groups (Search, Findings, Policies, Triage read) MUST default to Allowed and "Triage write" MUST default to Blocked; the group System (`ping`, `dtrack_list_connections`) is always Allowed and cannot be set.

#### Scenario: Fresh installation
- **WHEN** `permissions.json` does not exist
- **THEN** read tools run, write tools are blocked and system tools run

### Requirement: Levels along the hierarchy
Modes SHALL be settable on group, tool, connection and every project of the product tree (nodes and leaves), on connection and project per group or per tool, keyed by project UUID (case-insensitive). For a project the chain project → parents → root MUST be walked; the first level with a value wins, per tool before per group on the same level; then connection (tool, then group), tool, group, default.

#### Scenario: Node setting applies below
- **WHEN** "Triage write" is Ask on node "Atlas / Alpha"
- **THEN** every leaf under it runs the write tools with Ask

#### Scenario: Deeper level wins
- **WHEN** a node sets Findings to Blocked and a leaf below it sets Findings to Allowed
- **THEN** the leaf's findings can be read and its siblings' cannot

#### Scenario: Per tool before per group
- **WHEN** a project sets group Findings to Blocked and tool `dtrack_get_findings` to Allowed
- **THEN** `dtrack_get_findings` runs there and `dtrack_diff_findings` does not

### Requirement: Effective mode with rights and visibility
The effective mode SHALL be the most restrictive of the level mode, the key's rights and visibility (Blocked before Ask before Allowed); a mode MUST only restrict Dependency-Track's own rights. A missing `VIEW_PORTFOLIO` blocks every tool; `VIEW_VULNERABILITY` is needed by Search, Findings and Triage read, `VIEW_POLICY_VIOLATION` by Policies and `VULNERABILITY_ANALYSIS_UPDATE` (or `VULNERABILITY_ANALYSIS`) by Triage write. Rights not checked yet MUST NOT restrict.

#### Scenario: Missing right
- **WHEN** the key lacks `VULNERABILITY_ANALYSIS_UPDATE` and "Triage write" is Allowed on a product
- **THEN** the write tools are refused with "Blocked for <path> (the API key lacks VULNERABILITY_ANALYSIS_UPDATE)" and not listed

### Requirement: Hidden projects
A project marked not visible on a connection SHALL refuse every tool for itself and everything below it with "no access – <path> is marked not visible". The Manager and CLI MUST only narrow what the key sees, never widen it.

#### Scenario: Hidden parent
- **WHEN** node "Atlas / Alpha" is hidden
- **THEN** a call for "Alpha 3.2" is refused with "no access – Atlas / Alpha / Alpha 3.2 is marked not visible"

### Requirement: Per-project filtering in multi-project calls
A call that covers several projects SHALL drop blocked or hidden projects, run on the rest and name the dropped ones in its notes; when no project is left the call MUST be refused. A tool blocked for a node SHALL name the node in its description ("Not available for: …").

#### Scenario: One leaf blocked under a node
- **WHEN** findings of a node are read and one leaf below is blocked
- **THEN** the answer covers the other leaves and its notes name the blocked leaf

### Requirement: Fail closed
An unreadable `permissions.json` MUST never grant rights: every call SHALL be refused with "Permissions not readable – open DTrack MCP Manager. …".

#### Scenario: Broken file
- **WHEN** `permissions.json` contains invalid JSON
- **THEN** every tool call is refused and audited as blocked
