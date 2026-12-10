# DTrack MCP Manager

MCP server for OWASP Dependency-Track 5.x in .NET 10 plus a WPF tray app (DTrack MCP Manager) that manages
connections/API keys, the product hierarchy, tool permissions and approvals. Concept:
`docs/konzept/dtrack-mcp-konzept.md` (German); UI drafts: `docs/design/`. Template for structure, stack,
workflows and process: trosinde/AzDO-mcp and trosinde/SonarQube-mcp.

## Hard rules

- No admin rights, no UAC. Never write outside the user profile (`%LOCALAPPDATA%`, `%APPDATA%`, `%USERPROFILE%`, `HKCU`).
- User data lives in `%LOCALAPPDATA%\DTrackMcpData\` – never in the program folder
  (`%LOCALAPPDATA%\DTrackMcp\` is the installer root and is deleted on uninstall).
- API keys only DPAPI-encrypted (CurrentUser). Never in plain text on disk, in logs, in tool results, in
  client configs, in tests or in commits. Error texts go through `SecretScrubber`.
- No real API keys, server URLs, names or customer data in code, tests, docs or commits.
  Use placeholders: `https://dtrack.example.local`, "Max Muster". No real product or product-line names either:
  the sample portfolio is Atlas / Alpha / Beta, Nova / Gamma and "Lab Secret".
- The only write is the analysis (assessment) of a finding: `PUT /api/v1/analysis`, called only from the code of
  `dtrack_set_analysis` / `dtrack_copy_analysis`; `WriteGuardTests` checks this. Read tools call GET endpoints only.
- Dependency-Track 5.x only. Always page to the end (v5 returns 100 entries per page by default).
- No caching of findings or analyses in the server.
- No new NuGet packages in `DTrackMcp.Core`, `DTrackMcp.Server`, `DTrackMcp.Manager*` without asking the owner. Versions are
  pinned centrally in `Directory.Packages.props`. No GPL/AGPL dependency (`build/check-licenses.py`).
- stdout of `dtrack-mcp.exe` belongs to the MCP transport – diagnostics only to stderr.
- Audit log: metadata only (no comment or details texts, no keys). CVE IDs are allowed.
- If a rule here conflicts with a spec under `openspec/`: stop and ask.

## Layout

| Path | What |
|---|---|
| `src/DTrackMcp.Core` | connections, DPAPI keys, REST client (v1/v2), capabilities, product hierarchy, tools, permissions, audit log, pipe client (net10.0) |
| `src/DTrackMcp.Manager.Core` | Manager logic without WPF: view models, pipe host, project catalog, client setup (net10.0, tested on Linux) |
| `src/DTrackMcp.Manager` | WPF tray app `DTrackMcp.Manager.exe`: tray, approval windows, pages, themes (net10.0-windows) |
| `src/DTrackMcp.Server` | `dtrack-mcp.exe --stdio` and `connection` CLI, MCP SDK glue (net10.0) |
| `tests/DTrackMcp.Tests` | xUnit v3, runs as an executable; `FakeDTrack` (in-memory `IDTrackClient`), `fixtures/` (API response examples) |
| `tests/DTrackSimulator` | ASP.NET Minimal API simulating the Dependency-Track REST API (versions, keys, rights, paging, faults) |
| `tests/DTrackMcp.IntegrationTests` | the real `dtrack-mcp` process over stdio against the simulator; `RealServerTests` against a real Dependency-Track |
| `build/` | `Build-Release.ps1` (publish, sign, Velopack, zip, checksums), `Build-Manual.ps1` + `ManualBuilder` (manual PDF), `Test-ReleaseSignatures.ps1`, `Setup-Repository.ps1`, licence check |
| `tools/Screenshots` | renders the real Manager views with placeholder data for the manual (Windows) |
| `docs/manual/` | user manual (English): `index.md` and the chapters `NN-*.md` (PDF via `ManualBuilder`), pictures in `images/` |
| `openspec/` | specs and changes (spec-driven); read before changing behaviour |
| `docs/konzept/` | the concept (German) |
| `docs/development.md` | architecture, build, tests, manual, screenshots, release |

## Commands

```bash
dotnet build DTrackMcp.sln
dotnet run --project tests/DTrackMcp.Tests          # unit and contract tests (Linux and Windows)
dotnet run --project tests/DTrackMcp.IntegrationTests   # end to end against the simulator
npx @fission-ai/openspec@1.17.0 validate --all --strict
python3 build/check-licenses.py DTrackMcp.sln
```

Set `DTRACKMCP_DATA` to a temp folder for manual server runs so the real profile stays untouched.
Outside Windows API keys come from `DTRACKMCP_KEY_<CONNECTION>`.

## Conventions

- C# latest, nullable on, warnings are errors.
- Everything in English: user-facing strings, server messages, docs, code and commits (the concept stays German).
- Terms: connection = one Dependency-Track instance; project = one Dependency-Track project; node = a parent
  project; leaf = a project without children (holds SBOM and findings); path = "Atlas / Alpha / Alpha 3.2".
- Small thematic commits, English messages.
