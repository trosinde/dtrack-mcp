# Proposal

## Why

Until now connections are set up with the CLI and approvals for mode Ask are always denied because nothing answers
the pipe. Users need one place – a tray app like in the AzDO and SonarQube MCP servers – to add connections and
API keys, see and apply the product tree, set modes per product, answer approvals, read the activity log and
register the server with their MCP clients, all without admin rights.

## What Changes

- WPF tray app `DTrackMcp.Manager.exe` ("DTrack MCP Manager") with logic in `DTrackMcp.Manager.Core` (net10.0, tested on Linux).
- Pages Overview, Connections, Tools & permissions, Activity log, Clients; setup wizard on first start and for "+ Connection".
- Pipe host for the servers: registration, approvals with countdown, Stop/Resume, Restart (reload), exit before updates.
- Product tree per connection: rescan, changes (new, moved, removed), Apply; hidden products; max findings per job.
- Client setup for Claude Code, OpenCode (WSL), Claude Desktop and VS Code – program path only, never a key.
- Tray status, API key reminders, start at sign-in (HKCU Run key), Velopack updates.

## Capabilities

### New Capabilities
- `manager-app`: tray, pages, setup wizard, approval window, product tree rescan/apply, client setup, updates.

### Modified Capabilities
- none

## Impact

- New code: `src/DTrackMcp.Manager.Core` (view models, services, clients, pipe host), `src/DTrackMcp.Manager` (WPF), `tests/DTrackMcp.Tests/ManagerTests.cs`, `tests/DTrackMcp.Tests/UpdaterStatusTests.cs`.
- UI follows the drafts in `docs/design/`.
