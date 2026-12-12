# Proposal

## Why

The page "Clients" covers Claude Code, OpenCode in WSL, Claude Desktop and VS Code, but not GitHub Copilot CLI and not
OpenCode on Windows. It treats tools and their command-line and desktop variants as four unrelated cards of equal size,
and the setup prompts take most of the page.

The OpenCode prompt puts the entry directly under `mcp`. Since 2.x, OpenCode keeps servers under `mcp` → `servers`, so
the prompt is wrong for current OpenCode.

All MCP servers of the family (AzDO, SonarQube, Dependency-Track, Polarion, Intranet, Outlook) get the same client page.
AzDO MCP is the template (trosinde/AzDO-mcp, change `unify-client-setup`); texts, status and behaviour are the same,
only product, server name, program path, secrets and test questions differ.

## What changes

- **Three tool cards** – Claude, GitHub Copilot, OpenCode – each with a toggle between its command-line and desktop
  variant: "Claude Code | Claude Desktop", "Copilot CLI | VS Code", "OpenCode | OpenCode Desktop". The card shows one
  side at a time and starts on the command-line side; each side of the toggle carries a status dot.
- **GitHub Copilot CLI** (new): entry in `%USERPROFILE%\.copilot\mcp-config.json` under `mcpServers`, command
  `copilot mcp add dependency-track -- "<exe>" --stdio`, detection, setup prompt, "Remove".
- **OpenCode on Windows** (new) with a switch "Windows | WSL". The Manager writes into the level the existing file uses
  (1.x: `mcp`, 2.x: `mcp` → `servers`), shows the detected format and never moves other servers. "check" means the entry
  exists on both levels. For WSL it keeps showing the entry with the `/mnt/c/…` path; it does not write into WSL.
- **OpenCode Desktop**: no configuration of its own; the side explains that it uses the configuration of the OpenCode
  server it connects to and mirrors the status.
- **Setup prompt folded**: "Show prompt" / "Hide prompt" unfolds the text; "Copy prompt" works while folded.
- **VS Code**: "User mcp.json" and "Workspace .vscode/mcp.json …" as in the template.
- **Test question per side** replaces the card "Try it".
- "Remove" stays for Claude Code, Claude Desktop and VS Code and is added for Copilot CLI and OpenCode on Windows.
- The page status is "set up", "not set up", "check" or "File faulty" as in the template; "active" is shown on the
  Overview only. "Copy JSON" remains on the OpenCode side only.

## Capabilities

### Modified Capabilities
- `manager-app`: the requirement "Client setup" and new requirements for the layout, Copilot CLI, OpenCode and prompts;
  the Overview lists all clients.

## Impact

- `DTrackMcp.Manager.Core`: `ClientSetup.cs`, `ClientsViewModel.cs`, `OverviewViewModel.cs`.
- `DTrackMcp.Manager`: `Views/ClientsView.xaml`, `Views/OverviewView.xaml`.
- Tests, manual chapters 01, 02, 05, 09 and 11, README, screenshots.
- No new packages, no change to the server or the tools.

## Out of scope

- Running `copilot mcp add` from the Manager ("Run" for Copilot CLI): the command is copied or the file is written
  directly.
- Writing into the WSL file system.
- "Remove" for a workspace `.vscode\mcp.json`.
