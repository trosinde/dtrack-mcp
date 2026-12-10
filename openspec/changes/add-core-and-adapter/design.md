# Design

## Context

Greenfield, modelled on SonarQube MCP (itself modelled on AzDO MCP v2); the infrastructure (stdio host, DPAPI
store, permission store, pipe, audit log, packaging) is taken over unchanged in shape, the domain layer is new.
Runtime is Windows; Core and Server stay testable on Linux (CI), so Windows-only APIs (DPAPI) sit behind
`ISecretProtector`.

## Decisions

**Process split.** Each AI session starts its own `dtrack-mcp.exe --stdio` that talks to Dependency-Track
directly. The Manager only answers approvals and edits the shared files. Read tools in mode Allowed work without
the Manager.

**Storage** under `%LOCALAPPDATA%\DTrackMcpData\` (override `DTRACKMCP_DATA`): `connections.json`
(connections, detected version, key rights, key expiry, hidden projects – no secrets), `secrets\<connection-id>.bin`
(DPAPI, CurrentUser, app entropy), `hierarchy\<connection-id>.json` (the applied product tree),
`permissions.json`, `config.json` (limits, optional), `logs\audit-YYYYMMDD.jsonl`. Writes are atomic
(temp + move) under named mutexes; readers re-read on mtime/size change.

**API keys outside Windows.** Where DPAPI does not exist, nothing is stored; the key comes from
`DTRACKMCP_KEY_<CONNECTION>` (integration tests in a container). On Windows the variable is only a fallback.

**Auth.** Header `X-Api-Key` on every request; team keys and service-account keys (5.2+) alike.

**Versions.** `GET /api/version` at first use per process and in `dtrack-mcp connection test`; stored in
`connections.json`, which makes running servers re-check their tool list. Major version below 5 is refused with a
clear message. Features that need a newer minor version are capability flags; a tool or field the instance lacks
is left out and named in the server instructions.

**v1 and v2.** Each client call picks v2 where the instance offers the function, else v1. An answer marked
`X-API-Deprecated: true` is logged to stderr and stored as `LastDeprecation` on the connection for the
Manager.

**Paging.** Every list call pages to the end (v1 `pageNumber`/`pageSize` with `X-Total-Count`, v2 cursor);
a hard cap per call (`MaxListItems`, default 20 000) turns a runaway into an error rather than a silent cut.

**Hierarchy.** The tree is rebuilt from the projects the key can see; v5 does not nest children in the list,
so the parent reference of each project builds the tree. A parent the key cannot see becomes a placeholder
"(not visible)" so paths stay complete. A placeholder has no rights of its own. The server uses the tree in
`hierarchy\<id>.json` when the project is in it (the applied state), otherwise the live parent chain – new projects
therefore inherit their parent's settings at once, moved ones keep their applied path until the next "Apply".

**Permissions along the hierarchy.** Settings are keyed by project UUID. For a project the chain project →
parents → root is walked; the first level with a value (per tool before per group) wins, then connection,
tool, group, default. The effective decision is the most restrictive of that mode, the key's rights and
visibility. Key rights are team-wide in Dependency-Track, so the connection test stores them once per
connection; portfolio access control decides which projects appear at all.

## Risks

- No Manager UI in this change: connections are set up with the CLI. Accepted until `add-manager-app`.
- The exact v5 endpoints are taken from the public OpenAPI; the simulator and `RealServerTests` guard them.
