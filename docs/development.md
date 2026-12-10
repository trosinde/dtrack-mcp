# Development

## Architecture

Each AI session starts its own `dtrack-mcp.exe --stdio`. It reads the shared configuration under
`%LOCALAPPDATA%\DTrackMcpData\`, talks to Dependency-Track directly and asks the Manager (named pipe
`DTrackMcp-<SID>`, current user only) only for approvals in mode “Ask” and for stop/resume. Tools in mode
“Allowed” run without the Manager.

```
MCP client ──stdio──▶ dtrack-mcp.exe ──HTTPS GET (+ PUT /api/v1/analysis)──▶ Dependency-Track 5.x
                          │  ▲
              pipe (Ask)  ▼  │ files (connections, permissions, hierarchy, logs, jobs)
                     DTrack MCP Manager (tray, WPF)
```

| Layer | Where | What |
|---|---|---|
| Tools | `Core/Tools` | `ToolCatalog`, one class per tool group (`SystemTools`, `SearchTools`, `FindingTools`, `PolicyTools`, `TriageReadTools`, `TriageWriteTools`), `Targets` (project references → leaves, permissions per project), `ToolExecutor` (connection, permissions, approval, errors, audit) |
| Sessions | `Core/DTrack/DTrackSession.cs` | one per connection and process: client, writer, product tree per call – no caching of findings or analyses |
| Client | `Core/DTrack/DTrackClient.cs` | typed REST access, v2 where the instance offers it, v1 otherwise; pages every list to the end |
| Writer | `Core/DTrack/DTrackWriter.cs`, `Core/Writes` | the only write, `PUT /api/v1/analysis`; previews, write engine (stamp check, one write per finding, never repeated), job store |
| HTTP | `Core/DTrack/DTrackHttp.cs` | `X-Api-Key`, 4 parallel, 30 s timeout, one retry on 429/503, deprecation warnings |
| Capabilities | `Core/DTrack/ServerCapabilities.cs` | version → 5.x check, service-account keys (5.2+), v2 projects (5.3+) |
| Hierarchy | `Core/Hierarchy` | `ProductTree` (nodes, leaves, placeholders “(not visible)”, paths), `HierarchyStore` (applied snapshot, diff new/moved/removed) |
| Connections | `Core/Connections` | DPAPI key store, `ConnectionTester` (CLI `connection test` and Manager), key rights, `SecretScrubber` |
| Permissions | `Core/Permissions` | `permissions.json`, `PermissionEvaluator` (deepest level wins, then key rights and visibility restrict) |
| Manager logic | `Manager.Core` (net10.0) | view models, pipe host (`ManagerHost`), hierarchy catalog, client setup, updates – unit tested on Linux |
| Manager UI | `Manager` (WPF, net10.0-windows) | tray icon and menu, approval windows, pages, light/dark colours; no logic beyond binding |

The WPF project builds on Linux (`EnableWindowsTargeting`) but runs only on Windows. Bindings are not
checked at build time, so keep logic in `Manager.Core` and test it there. API keys never pass through a
binding: the `PasswordBox` hands them to the view model in code-behind.

`WriteGuardTests` checks that `PUT /api/v1/analysis` is only reachable from `dtrack_set_analysis` and
`dtrack_copy_analysis` and that every read tool calls GET endpoints only.

## Data root

`%LOCALAPPDATA%\DTrackMcpData\` (override with `DTRACKMCP_DATA`). The install root
`%LOCALAPPDATA%\DTrackMcp\` holds only the programs and is deleted on uninstall.

| File | Content |
|---|---|
| `connections.json` | connections, detected version, key expiry and rights, hidden projects, attribution comment on/off – no secrets |
| `secrets\<id>.bin` | DPAPI-encrypted API key (CurrentUser) |
| `permissions.json` | modes per group, tool, connection and project of the product tree |
| `hierarchy\<id>.json` | the applied product tree of a connection |
| `config.json` | optional limits: `maxParallelRequests`, `timeoutSeconds`, `pageSize`, `maxListItems`, `findingsPageSize`, `maxLeavesPerCall`, `maxWriteFindings`, `previewMinutes` |
| `update.json` | optional update source (Manager) |
| `logs\audit-YYYYMMDD.jsonl` | one line per tool call, kept 30 days |
| `jobs\<jobId>.json` | one file per write job (finding keys, results, analysis before – no comment or details text), kept 30 days |

## Build and test

```bash
dotnet build DTrackMcp.sln
dotnet run --project tests/DTrackMcp.Tests              # unit and contract tests
dotnet run --project tests/DTrackMcp.IntegrationTests   # dtrack-mcp over stdio against the simulator
python3 build/check-licenses.py DTrackMcp.sln            # no GPL/AGPL dependency
```

The tests run on Linux and Windows. Test stages (see concept):

1. **Unit** – `FakeDTrack` in memory behind `IDTrackClient`: hierarchy, paging, permissions, write previews,
   Manager view models.
2. **Contract** – `DTrackClientContractTests` read the API response examples in
   `tests/DTrackMcp.Tests/fixtures/`; add anonymised answers from the acceptance test there.
3. **End to end** – `tests/DTrackMcp.IntegrationTests` starts the real `dtrack-mcp` process (CLI and
   `--stdio`) like an MCP client and drives every tool, the writes included, against `tests/DTrackSimulator`.
   Runs in `ci.yml` on Windows and Linux.
4. **Real** – `RealServerTests` run the same path read-only against a real Dependency-Track 5.x when
   `DTRACKMCP_REAL_URL` and `DTRACKMCP_REAL_KEY` are set; `DTRACKMCP_REAL_VULN` (default `CVE-2021-44228`)
   names a vulnerability to look up. `integration.yml` runs them nightly from the repository secrets of the
   same names; without them the job is skipped. Write tools are never called there.

```bash
export DTRACKMCP_REAL_URL=https://dtrack.example.local DTRACKMCP_REAL_KEY=<key>
dotnet run --project tests/DTrackMcp.IntegrationTests -- -class DTrackMcp.IntegrationTests.RealServerTests -failSkips
```

### Simulator

`tests/DTrackSimulator` is an ASP.NET Minimal API that answers the REST endpoints the server uses, with a
sample portfolio: Atlas / Alpha (3.0, 3.1, 3.2), Atlas / Beta 1.0, Nova / Gamma 2.0 and
Lab Secret 1.0. Log4Shell is listed as CVE-2021-44228 in some releases and only as GHSA-jfh8-c2jp-5v3q in
Gamma 2.0, to test alias search. Variants via `SimulatorOptions`: version (5.x, or 4.x to test the
refusal), API keys (team with all rights, read only, service account with portfolio access control,
expired), server page cap, generated bulk projects, a deprecated endpoint, latency. Faults on demand
(`Faults.Enqueue` in process, or `POST /_sim/faults`): 401, 403, 404, 429 with Retry-After, 503, slow
answers, aborted connections.

```bash
dotnet run --project tests/DTrackSimulator -- --port 8081 --version 5.2.3 [--bulk 0] [--latency-ms 0] [--deprecate-findings]
```

The simulator prints its fake API keys at start (only valid there).

## Manual run

```bash
export DTRACKMCP_DATA=/tmp/dtrackmcp-data
export DTRACKMCP_KEY_TEST=<key>          # outside Windows: API keys come from DTRACKMCP_KEY_<CONNECTION>
dotnet run --project src/DTrackMcp.Server -- connection add TEST https://dtrack.example.local
dotnet run --project src/DTrackMcp.Server -- connection test TEST
dotnet run --project src/DTrackMcp.Server -- --stdio
```

stdout belongs to the MCP transport; the server writes diagnostics only to stderr.

## Release

`release.yml` runs on a tag `v*.*.*` (or by hand with an existing tag) on a Windows runner and calls
`build/Build-Release.ps1`, the same script you can run locally on Windows:

1. restore, build, unit tests
2. `dotnet publish` of `dtrack-mcp.exe` and `DTrackMcp.Manager.exe` self-contained (win-x64) into one folder
3. the manual as PDF (`build/Build-Manual.ps1`: `build/ManualBuilder` joins `docs/manual/index.md` (title page, up to
   “## Contents”) and the chapters `docs/manual/NN-*.md` in number order into one HTML, headless Edge prints it)
4. signing with signtool (certificate from the secrets `SIGNING_PFX_BASE64` / `SIGNING_PFX_PASSWORD`, imported
   for the build only), then the portable zip and `vpk pack` (per-user setup, update files)
5. `build/Test-ReleaseSignatures.ps1` checks the setup and every EXE in the full package and the zip
6. `SHA256SUMS.txt`, then the GitHub release with all files

A regular release without certificate fails; a prerelease (`v1.0.0-rc.1`) may be unsigned.
`signing-test.yml` checks the signing path on every PR that touches it, with a throwaway certificate and
tampered copies that must fail. `build/Setup-Repository.ps1` creates the self-signed certificate
`CN=DTrack MCP Manager` once and writes its public part to `build/signing/DTrackMcp.cer` (thumbprint in
`SECURITY.md`). Velopack's packer `vpk` is a local tool (`dotnet-tools.json`).

```powershell
./build/Build-Release.ps1 -Version 1.0.0-rc.1                  # unsigned, local test
./build/Build-Manual.ps1 -SkipPdf                               # manual as HTML (any OS)
```

### Screenshots

`tools/Screenshots` renders the real WPF views with placeholder data (`Fixture.cs`) to
`docs/manual/images/*.png` for the manual and `docs/assets/*.png` for the README (`hero.png` and the `feature-*.png`
pictures: copies of manual pictures, and Tools & permissions with the approval window in front). The list of files is
at the top of `tools/Screenshots/Program.cs`; [docs/manual/images/README.md](manual/images/README.md) describes the
pictures. `screenshots.yml` runs it on a Windows runner for every PR that touches the Manager and uploads the pictures
as artifact; commit them from there when the UI changed.

## Manual

The user manual is in `docs/manual/`: `index.md` (title page and contents) and the chapters `01-overview.md` …
`11-reference.md`. `build/ManualBuilder` picks up every `NN-name.md` in number order, so a new chapter needs a
number and a line in the contents of `index.md`. Links between chapters (`07-tools.md#limits`) become anchors in
the PDF; avoid linking to headings with a dot in them, because GitHub and the PDF build different anchors for those.

## Specs

Behaviour is described in `openspec/specs/`. Changes go through `openspec/changes/<name>/` (proposal,
design, tasks, spec deltas) and are archived when done:

```bash
npx @fission-ai/openspec@1.17.0 validate --all --strict
npx @fission-ai/openspec@1.17.0 archive <change> --yes
```
