# Design

Design artboard: `docs/design/ClientsTools.dc.html` (template: https://claude.ai/artifact/BD5muYNthi2RCYJVHckm5G,
"AzDO MCP Manager – MCP clients"). Where the artboard and the code of the template differ, the code wins.

## D1 Tool cards instead of client cards

`ClientsViewModel.Tools` holds three `ToolCard`s. A `ToolCard` has a `Cli` and a `Desktop` side (`ClientCard`) and
`IsDesktop`; `Active` is the shown side. `ShowCliCommand` / `ShowDesktopCommand` switch. `ClientsViewModel.Cards`
stays as the flat list of the five configurable sides (Claude Code, Claude Desktop, Copilot CLI, VS Code, OpenCode).
OpenCode Desktop is a `ClientCard` without `Kind` and without prompt (`IsInfoOnly`); its status mirrors the OpenCode
side. The navigation entry stays "Clients"; the page title is "Connect MCP clients".

## D2 Copilot CLI

Copilot CLI reads user-level servers from `~/.copilot/mcp-config.json`, key `mcpServers`, local entry
`{"type":"local","command":…,"args":[…],"tools":["*"]}`. `ClientKind.CopilotCli`, `CopilotCliConfig`,
`CopilotCliEntry()`, `WriteCopilotCli()`, `CopilotCliCommand`. When `copilot` is not on PATH the side shows the hint
"Copilot CLI (“copilot”) not found on PATH – copy the command or write the file." Writing the file works without the CLI.

## D3 OpenCode format

`OpenCodeFormat` = `V1` (servers directly under `mcp`) or `V2` (under `mcp` → `servers`). Detected from the existing
file: `mcp.servers` is an object → `V2`, else `V1`; no file → `V1`. `WriteOpenCode` writes into the detected level and
never moves other servers. Detection finds the entry on either level; on both levels the status is "check" with the hint
"“dependency-track” is under “mcp” and under “mcp” → “servers” – keep one". The status text shows the format:
"set up · format 1.x" / "set up · format 2.x".

## D4 OpenCode on Windows and in WSL

`ClientKind.OpenCode` (Windows) is new next to `ClientKind.OpenCodeWsl`. The page has one OpenCode side with `IsWsl`;
with WSL the snippet, location (`~/.config/opencode/opencode.json (in WSL)`) and prompt switch, the only action is
"Copy JSON" and the status is "copy to set up" (the Manager cannot see the WSL file). `ToWslPath` turns
`C:\Users\…\dtrack-mcp.exe` into `/mnt/c/Users/…/dtrack-mcp.exe`. OpenCode reports the same name in the handshake on
Windows and in WSL, so the Overview has one OpenCode row for both.

## D5 Folded prompt

`ClientCard.IsPromptOpen`, `TogglePromptCommand`, `PromptToggleText` ("Show prompt" / "Hide prompt"). Folded by default.
`CopyPromptCommand` copies the full prompt in either state.

## D6 Test question

“Which releases are affected by CVE-2021-44228?”, and when the default connection has an applied product tree also “What
is new in the latest release of <project> compared to the one before?”. This server has no setting for a default project:
`<project>` is the first visible product of the default connection, as "Try it" used it. The question is refreshed with
the page, because the tree may be applied after the Manager started.

## D7 Remove

Not in the template, kept here. `RemoveEntry` deletes only the own entry after a backup and reports when there was none.
For OpenCode it deletes the entry from both levels, so "Remove" also resolves "check". WSL has no "Remove".
