# Proposal

## Why

AI agents need to research, read and assess vulnerabilities in Dependency-Track across all products – which
products and releases contain CVE-2024-1234, what is open in Alpha 3.2, and set or copy assessments – without
walking the project list themselves and without silently missing products because v5 pages its answers.
The server follows the stack, deployment and permission model of the other own MCP servers (AzDO, SonarQube,
Polarion): one self-contained `dtrack-mcp.exe` over stdio, API keys protected with DPAPI, permissions per tool
and per level of the product hierarchy.

## What Changes

- New .NET 10 solution `DTrackMcp.sln` with `src/DTrackMcp.Core`, `src/DTrackMcp.Server` (`dtrack-mcp.exe`) and `tests/DTrackMcp.Tests`.
- MCP server over stdio with a tool catalogue, filtered tool list and `notifications/tools/list_changed`.
- Dependency-Track connections in `connections.json` (no secrets), API keys DPAPI-encrypted under `secrets\`, CLI `dtrack-mcp connection …` to set them up until the Manager exists.
- Version detection per connection (5.x only), API v2 where available, v1 otherwise, deprecation warnings, paging to the end.
- Product hierarchy rebuilt from the projects the key can see, with placeholders for invisible parents and paths for every result.
- Permission model of AzDO/SonarQube MCP (Allowed / Ask / Blocked) on Group, Tool, Connection and every level of the hierarchy; effective rights of the API key; approval flow over a named pipe; audit log.
- System tools `dtrack_list_connections` and `ping`.

## Capabilities

### New Capabilities
- `mcp-adapter`: stdio protocol handling, tool listing, connection selection, error reporting.
- `dtrack-connection`: connections, API key storage, version detection, API versions, paging, key rights and expiry.
- `product-hierarchy`: nodes, leaves, placeholders, paths, project references.
- `tool-permissions`: modes, levels along the hierarchy, defaults, rights, visibility, filtered tool list.
- `approval-flow`: Ask mode, approval over the Manager pipe, pause.
- `audit-log`: per-call records, retention, export.

### Modified Capabilities
- none

## Impact

- New code: `src/DTrackMcp.Core`, `src/DTrackMcp.Server`, `tests/DTrackMcp.Tests`.
- Dependencies as in AzDO/SonarQube MCP: `ModelContextProtocol` (Server), `System.Security.Cryptography.ProtectedData` (Core), xUnit v3 (tests).
