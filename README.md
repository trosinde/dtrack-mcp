# DTrack MCP Manager

Gives AI agents (Claude Code, Claude Desktop, OpenCode, VS Code / Copilot) the vulnerabilities in your
**OWASP Dependency-Track 5.x** portfolio – across all products, releases and the product hierarchy you keep
in Dependency-Track. The AI can research a CVE, read what is open in a release and, where you allow it,
assess findings:

1. **Which products are affected?** – `dtrack_find_affected` finds every project and release that contains
   a vulnerability, under its aliases too (CVE, GHSA, OSV …). `dtrack_find_component` does the same for a
   component without a vulnerability ID; `dtrack_get_vulnerability` shows the details (CVSS, EPSS, KEV, CWE).
2. **What is open in a product or release?** – `dtrack_get_hierarchy`, `dtrack_get_project_versions`,
   `dtrack_get_findings`, `dtrack_diff_findings` (what is new since the last release) and
   `dtrack_get_policy_violations`.
3. **Assess** – `dtrack_get_analysis` and `dtrack_find_related_analyses` read the assessment and the same
   vulnerability in the other versions; `dtrack_set_analysis` and `dtrack_copy_analysis` write the
   assessment back – only where you switched writing on, always with a dry run and preview first for more
   than one finding.

Plus `dtrack_list_connections` and `ping`. Every answer names the hierarchy path, e.g.
“Atlas / Alpha / Alpha 3.2”.

The tray app **DTrack MCP Manager** is where you set it up and stay in control: connections and API keys,
the product tree, permissions per product, approvals, MCP client setup and the activity log.

> **Status:** Phase 1 of the [concept](docs/konzept/dtrack-mcp-konzept.md) (German) – all three use cases.
> Tested end to end against a Dependency-Track simulator and, where configured, nightly against a real
> Dependency-Track 5.x (read only).
> Releases ship a per-user setup with updates, a portable zip and the manual as PDF.
>
> **[Manual](docs/manual/README.md)** – installation, connections, all tools, permissions, troubleshooting.

## What the Manager shows

| Page | What you do there |
|---|---|
| **Overview** | Server state, connections with version, key expiry and key rights, active AI sessions. |
| **Connections** | Server URL, API key (stored encrypted, never shown again), expiry reminder, connection test with the key's effective rights. |
| **Tools & permissions** | The product tree from Dependency-Track with **Allowed**, **Ask** or **Blocked** per tool group on every node and release; hide products from the AI; rescan and apply changes to the tree. |
| **Activity log** | Every tool call with client, project, number of findings, duration and result; write jobs with the result per finding. Metadata only. |
| **Clients** | Registers the server in Claude Code, Claude Desktop, VS Code and OpenCode (WSL). No API key ever goes into a client configuration. |

More in the [manual](docs/manual/manager.md).

## Supported Dependency-Track versions

Dependency-Track **5.x** only; 4.x is refused with a clear message. The server reads the version at every
connection test and offers only what the instance supports (service-account API keys from 5.2). It uses
API v2 where the instance offers the function, v1 otherwise, and always pages to the end. Details:
[versions](docs/manual/versions.md).

## Set up

1. Create an **API key** in Dependency-Track – a team key, or from 5.2 a service-account key – ideally one
   only for this server. It needs `VIEW_PORTFOLIO`, `VIEW_VULNERABILITY` and `VIEW_POLICY_VIOLATION`; for
   assessments also `VULNERABILITY_ANALYSIS_UPDATE`.
2. Download `DTrackMcp-win-Setup.exe` from the GitHub Releases and run it – no admin rights; it installs
   `DTrackMcp.Manager.exe` and `dtrack-mcp.exe` and keeps them up to date
   ([installation](docs/manual/installation.md)). Or use the portable zip, or build it yourself.
3. Add your connection – in **DTrack MCP Manager** (the setup wizard opens at the first start, see the
   [manual](docs/manual/manager.md)) or on the command line; the key is read from the input and stored
   encrypted for your Windows user (DPAPI):

   ```powershell
   dtrack-mcp.exe connection add DTRACK https://dtrack.example.local
   dtrack-mcp.exe connection test DTRACK
   ```

   `connection test` shows the version, the key's rights and how many projects the key can see, and
   applies the product tree. More: `dtrack-mcp.exe connection list | set-key | hide | unhide | write | remove`.

4. Register the server in your MCP client – the Manager's page **Clients** does this for Claude Code,
   Claude Desktop, VS Code and OpenCode (WSL) – or by hand, e.g. Claude Code:

   ```powershell
   claude mcp add --scope user dependency-track -- "C:\Path\To\dtrack-mcp.exe" --stdio
   ```

## Example prompts

- “Which products and releases contain CVE-2021-44228?”
- “What is open in Alpha 3.2?”
- “What is new in Alpha 3.2 compared to 3.1?”
- “Which projects contain log4j-core 2.14.1?”
- “Copy the assessment of CVE-2021-44832 from Alpha 3.1 to all versions of Alpha.”

## Safety

- Read only unless you switch writing on: the group **Triage write** starts as **Blocked**. Set it to
  **Ask** (or **Allowed**) per product in the Manager; it then holds for every release below. The only write
  is the analysis of a finding (`PUT /api/v1/analysis`); all other calls are GET.
- An assessment is never overwritten silently: more than one finding needs a dry run with preview first,
  a finding changed since it was read is skipped and reported, a job holds at most 100 findings
  (adjustable).
- Every change carries a comment “Set by &lt;user&gt; via &lt;client&gt; (DTrack MCP) · &lt;date time&gt;” in the finding's history,
  because a shared API key cannot tell Dependency-Track who decided (switchable per connection).
- The API key is never shown to the AI, never written to logs or client configurations.
- Every tool group can be **Allowed**, **Ask** or **Blocked** – globally, per connection and on every level
  of the product tree. A mode can only restrict what the key may do in Dependency-Track, never extend it.
  Products can be hidden from the AI completely.
- Every call is logged (metadata only: no API key, no comment or details text) under
  `%LOCALAPPDATA%\DTrackMcpData\logs`; write jobs under `jobs`.

Developers: [developer documentation](docs/developer.md). Structure and process follow the template
trosinde/SonarQube-mcp.

## Licence

[MIT](LICENSE)
