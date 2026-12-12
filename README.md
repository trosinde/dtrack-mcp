<div align="center">

# DTrack MCP Manager

**Dependency-Track for your AI assistant – you decide what it may do.**

<img src="docs/assets/hero.png" width="860" alt="Overview of DTrack MCP Manager: MCP server running, connections PROD and TEST with Dependency-Track version, key expiry, number of releases and key rights, clients Claude Code and Claude Desktop active">

</div>

You no longer want to click through projects, findings and analyses in OWASP Dependency-Track but simply ask – in
Claude Code, Claude Desktop, GitHub Copilot (CLI or VS Code) or OpenCode. DTrack MCP Manager connects your AI assistant to
**Dependency-Track 5.x**: it researches a CVE across all products and releases, reads what is open in a release and,
where you allow it, assesses findings. Your API key stays encrypted on your computer, and you decide on every product
and release what the assistant may read, write or only do after your approval. For Windows, without admin rights.

> **Status:** all three use cases of the [concept](docs/konzept/dtrack-mcp-konzept.md) (German) are done. Tested end
> to end against a Dependency-Track simulator and, where configured, nightly against a real Dependency-Track 5.x
> (read only). Releases ship a per-user setup with updates, a portable ZIP and the manual as PDF.

## Why DTrack MCP Manager

### Connected in a minute

You enter the server URL and an API key, the wizard finds all products the key can see and shows per tool group what
the AI may read and write there. You choose the products to set up and the mode per tool group; everything else stays
hidden.

<img src="docs/assets/feature-discovery.png" width="720" alt="Product discovery: the products found with the rights of the API key per tool group (Search, Findings, Policies, Triage read, Triage write) and the choice of which products to set up; Lab Secret is unticked and Nova is a placeholder the key cannot see">

### You decide what the AI may do

Reading is allowed, writing is blocked until you switch it on. Every tool group can be set to “Allowed”, “Ask” or
“Blocked” – globally, per connection and on every node and release of the product tree. With “Ask”, an approval
window appears with “Allow” and “Deny”. A mode can only restrict what the key may do in Dependency-Track, never
extend it.

<img src="docs/assets/feature-permissions.png" width="720" alt="Page Tools & permissions with the product tree of PROD and the modes Allowed, Ask and Blocked per tool group on every node and release; at the bottom right an approval window: Claude Code wants to read findings in Atlas / Beta / Beta 1.0">

### Assess once, copy safely

The assistant reads how a vulnerability was assessed in one release and copies the assessment to the other versions
of the product. An assessment is never overwritten silently: more than one finding needs a dry run with preview
first, the approval window shows every target with its state before and after, and a finding changed since it was
read is skipped. Every change carries the comment “Set by &lt;user&gt; via &lt;client&gt; (DTrack MCP)” in
Dependency-Track.

<img src="docs/assets/feature-triage.png" width="720" alt="Approval window of dtrack_copy_analysis: copy ‹not affected› from Alpha 3.1 to Alpha 3.2 with source, comment added, new assessment and the target with state before and after; Alpha 3.0 skipped">

### Your assistant sets itself up

The page “Clients” gives you a ready setup prompt for Claude Code, Claude Desktop, GitHub Copilot CLI, VS Code and
OpenCode (1.x and 2.x, also in WSL). Paste it into the assistant, and it adds the server to its own configuration –
with a backup of the file and without touching anything else. No API key and no server URL ever go into a client
configuration. If you prefer, add the server with one click or copy the command.

<img src="docs/assets/feature-clients.png" width="720" alt="Page Clients with the cards Claude and GitHub Copilot: toggle between command-line and desktop variant, setup status, command, buttons, setup prompt and test question">

### Every call in the log

Every tool call is in the activity log – client, tool, connection, project, number of findings, duration and result,
and for write jobs the result per finding. Metadata only, never your API key and never comment or details texts.

<img src="docs/assets/feature-log.png" width="720" alt="Activity log with tool calls of Claude Code and Claude Desktop on PROD and TEST: results OK, a timeout, denied by the user and blocked for a hidden release">

## Before and after

**Before:** a new CVE is published. Search it in Dependency-Track, check the GHSA alias too, open every affected
project, note product, release and analysis state, and type up a list.

**After:** one question to the assistant:

```text
Which products and releases contain CVE-2021-44228?
```

More questions: “What is open in Alpha 3.2?” · “What is new in Alpha 3.2 compared to 3.1?” · “Which projects contain
log4j-core 2.14.1?” · “Copy the assessment of CVE-2021-44832 from Alpha 3.1 to all versions of Alpha.”

## Get started

1. **Create an API key** in Dependency-Track – a team key, or from 5.2 a service-account key – ideally one only for
   this server. It needs `VIEW_PORTFOLIO`, `VIEW_VULNERABILITY` and `VIEW_POLICY_VIOLATION`; for assessments also
   `VULNERABILITY_ANALYSIS_UPDATE`.
2. **Download and install** – download `DTrackMcp-win-Setup.exe` from the
   [newest release](https://github.com/trosinde/dtrack-mcp/releases/latest) and start it with a double-click. No admin
   prompt appears; the Manager then starts in the notification area of the taskbar and opens the setup wizard.
3. **Add a connection** – enter the server URL of the Dependency-Track API server (e.g.
   `https://dtrack.example.local`) and the API key, test the connection and choose the products the AI may see and
   the mode per tool group.
4. **Connect your assistant** – on the page “Clients”, add the server to your assistant with one
   click and restart it.
5. **Test** – ask your assistant: “List the Dependency-Track connections.”

It also works without installing: extract `DTrackMcp-<version>-portable.zip` into a folder of its own and start
`DTrackMcp.Manager.exe` (without automatic updates). Connections can also be set up on the command line:

```powershell
dtrack-mcp.exe connection add DTRACK https://dtrack.example.local
dtrack-mcp.exe connection test DTRACK
```

Windows shows “Windows protected your PC”, or a company policy blocks the program? The chapter
[Installation](docs/manual/03-installation.md) of the manual describes what to do.

## Learn more

- **Manual** – as PDF `DTrackMcp-Manual-<version>.pdf` in the
  [newest release](https://github.com/trosinde/dtrack-mcp/releases/latest) and in the program folder;
  source in [docs/manual](docs/manual/index.md)
- **Tools** – all tools with parameters, example prompts and answers: [manual, chapter Tools](docs/manual/07-tools.md)
- **Dependency-Track versions** – 5.x only, API v1 and v2: [Requirements](docs/manual/02-requirements.md#dependency-track)
- **Security and data** – [Permissions and approvals](docs/manual/06-permissions-and-approvals.md) ·
  [Log and data](docs/manual/08-log-and-data.md)
- **Development** – architecture, build, tests and release: [docs/development.md](docs/development.md)

## Roadmap

Done:

- **MCP server** – server for Dependency-Track 5.x, API v1 and v2, paging to the end, API keys encrypted (DPAPI)
- **Search** – affected products and releases per vulnerability, aliases included, and per component
- **Findings** – product tree, versions, findings per release, differences between releases, policy violations
- **Triage** – read assessments and write them back with dry run, preview, approval and attribution comment
- **Tool permissions** – “Allowed”, “Ask”, “Blocked” per group and tool on every level of the product tree, with
  approval window and hidden projects
- **Tray manager** – connections, API keys, product tree, permissions, approvals, clients and activity log without JSON
- **Unified client page** – one card per tool (Claude, GitHub Copilot, OpenCode), GitHub Copilot CLI, OpenCode 1.x/2.x
  on Windows and in WSL
- **Windows packages** – per-user setup with updates without admin rights, portable ZIP, signed releases with
  checksums, manual as PDF

Every change is first described in [`openspec/changes/`](openspec/changes) and then implemented – see
[Development](docs/development.md#specs).

## Project

Privacy: everything stays on your computer – API key encrypted, no telemetry, the Manager only talks to your
Dependency-Track and to the update source.
· [Contributing](CONTRIBUTING.md) · [Report a vulnerability](SECURITY.md) · License: [MIT](LICENSE)
