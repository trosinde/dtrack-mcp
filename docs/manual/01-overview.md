# Overview

## Purpose

DTrack MCP Manager connects AI assistants such as Claude Code, Claude Desktop, GitHub Copilot (CLI or VS Code) or OpenCode to OWASP Dependency-Track 5.x. The assistant can then research vulnerabilities across all products, read what is open in a release and – where you allow it – assess findings. Instead of clicking through Dependency-Track, you ask a question:

> “Which products and releases contain CVE-2021-44228?” · “What is open in Alpha 3.2?” · “Copy the assessment of CVE-2021-44832 from Alpha 3.1 to all versions of Alpha.”

The tools are building blocks for three use cases, and the assistant combines them itself:

1. **Which products are affected?** – find every project and release that contains a vulnerability, under its aliases too (CVE, GHSA, OSV …), or that contains a component.
2. **What is open in a product or release?** – the product tree, the versions of a product, the findings of a release, what is new since the last release, policy violations.
3. **Assess** – read the assessment of a finding and the same vulnerability in the other versions, and write the assessment back – only where you switched writing on, with a dry run and preview first for more than one finding.

Every answer names the hierarchy path of a project, e.g. “Atlas / Alpha / Alpha 3.2”.

The following applies:

- **You decide what the AI may do.** For every tool group and tool, on the connection and on every node and release of the product tree, you set whether the assistant runs a tool right away (**Allowed**), needs your approval first (**Ask**) or does not get it at all (**Blocked**). Without any setting the AI reads everywhere and writes nowhere.
- **Never more than the API key.** A mode can only restrict what the API key may do in Dependency-Track, never extend it. Products can be hidden from the AI completely.
- **Your API key stays with you.** The key is encrypted with Windows DPAPI for your Windows user. It is never shown to the AI, never written to a log, a tool result or a client configuration.
- **No admin rights.** Installation and operation run without admin rights and without a UAC prompt, only in the profile of the signed-in user.
- **Everything stays local.** The programs only talk to your Dependency-Track (and to the update source). Server and Manager communicate over a named pipe that only your Windows user can open; no network port is opened.

What DTrack MCP Manager does not do:

- The only write is the analysis (assessment) of a finding (`PUT /api/v1/analysis`). It uploads no SBOM, creates or deletes no project, changes no policy and never sets the analysis of a policy violation.
- It never overwrites an assessment silently: more than one finding needs a dry run with preview first, and a finding changed since it was read is skipped.
- It caches no findings or analyses: every call reads the current state.
- It supports Dependency-Track 5.x only; 4.x is refused with a clear message (see [Requirements](02-requirements.md)).

## How it works

```text
 AI assistant               dtrack-mcp.exe                        Dependency-Track 5.x
 (Claude Code, ...)  stdio  (MCP server)       HTTPS GET          (API server)
      |  ------------------>  checks project,  --------------------->
      |  <------------------  permission, mode  <---------------------
                                    |          (+ PUT /api/v1/analysis
                                    |           for assessments only)
                                    | named pipe (this Windows user only)
                                    v
                          DTrackMcp.Manager.exe (tray)
                          connections, product tree, permissions, approvals, log
```

1. The AI client starts `dtrack-mcp.exe --stdio` itself as soon as it needs tools. The page **Clients** of the Manager adds the entry for this (see [MCP clients](05-mcp-clients.md)). Each AI session starts its own server.
2. The server reads the shared configuration in `%LOCALAPPDATA%\DTrackMcpData\` and tells the assistant which connections exist and what each Dependency-Track instance offers.
3. When the assistant calls a tool, the server resolves the project reference against the product tree and checks per release whether the project is visible, whether the API key has the right and which mode applies (see [Permissions and approvals](06-permissions-and-approvals.md)).
4. With **Ask**, the server asks the Manager. The Manager shows an approval window with **Allow** and **Deny**. Without an answer, the call is denied after 2 minutes.
5. Only then does the server send the requests with the API key of the connection to Dependency-Track and return the result to the assistant.
6. Every call is in the activity log, with metadata only (time, client, tool, connection, projects, number of findings, duration, result), without API keys and without comment or details texts.

## Components

| Component | File | Task |
|---|---|---|
| MCP server | `dtrack-mcp.exe` | Started by the AI client (`dtrack-mcp.exe --stdio`), provides the Dependency-Track tools. Each client starts its own instance. The command `dtrack-mcp.exe connection …` sets up connections and API keys without the Manager (see [Reference](11-reference.md)). |
| Manager | `DTrackMcp.Manager.exe` | Tray app “DTrack MCP Manager”: connections and API keys, the product tree and which products the AI sees, tool permissions, approvals, MCP client setup and the activity log. Starts with Windows and runs in the notification area of the taskbar. |
| Manual | `DTrackMcp-Manual.pdf` | This manual. It is in the program folder, in the portable ZIP and attached to every release as `DTrackMcp-Manual-<version>.pdf`. |
| User data | `%LOCALAPPDATA%\DTrackMcpData\` | Connections, encrypted API keys, permissions, product trees, log and write jobs. Separate from the program folder; kept on updates and uninstall (see [Log and data](08-log-and-data.md)). |

Both programs bring their own .NET runtime. After installation they are in `%LOCALAPPDATA%\DTrackMcp\current\`; this path stays the same after updates.

The Manager does not need to run for the assistant to use tools in mode **Allowed**. For approvals (**Ask**) it must run.

## The main window

![Overview page of DTrack MCP Manager with server state, figures, the connections PROD and TEST with version, key expiry and key rights, and the clients](images/overview.png)

Open the main window “DTrack MCP Manager” with a double-click on the tray icon or with **Open manager** in the tray menu. The pages are on the left:

| Page | Content |
|---|---|
| **Overview** | Server state with **Restart** (all running servers reload connections and permissions) and **Stop** / **Resume**; the figures “Connections”, “Tool calls today”, “Errors (24 h)” and “Open approvals”; the connections with version, key expiry, number of releases, key rights and status; active AI sessions and clients. |
| **Connections** | Add and edit connections, replace the API key, key expiry and reminder, audit trail, connection test with the effective rights of the key (see [Connections and products](04-connections-and-products.md)) |
| **Tools & permissions** | The product tree with **Allowed**, **Ask** or **Blocked** per tool group on every node and release, hide products, **Rescan** and **Apply** (see [Permissions and approvals](06-permissions-and-approvals.md)) |
| **Activity log** | Every tool call of the last 30 days and the write jobs with their result per finding (see [Log and data](08-log-and-data.md)) |
| **Clients** | Add the server to the AI clients (see [MCP clients](05-mcp-clients.md)) |

At the bottom left, the footer shows the installation type (“User installation · no admin” or “Portable · no admin”) and the version with the update status (see [Update and uninstall](10-update-and-uninstall.md)). The Manager follows the Windows app theme (light or dark) when it starts.

When you close the window, the Manager keeps running in the notification area. It only exits with **Exit** in the tray menu.

### Tray icon

| Icon | Meaning |
|---|---|
| Violet hexagon with three dots | All connections OK |
| Yellow dot | An approval is waiting or an API key expires soon |
| Red dot | A connection is unreachable or its API key was rejected |
| Grey hexagon with pause bars | All server instances stopped – every tool call is rejected |

A click opens the menu, a double-click opens the Manager. The menu shows the connections with their state, **Open manager**, **Show open approval (N)**, **Stop all server instances** / **Resume all server instances**, **Start with Windows** and **Exit**. “Start with Windows” writes only your user's `Run` key and starts the Manager minimised to the tray. The setup turns it on; uninstalling removes it.

## Terms

| Term | Meaning |
|---|---|
| **MCP** | Model Context Protocol: the standard through which AI clients use local programs as tools |
| **MCP client** | The AI assistant that starts the server and calls its tools, e.g. Claude Code |
| **Tool** | A function of the server, e.g. `dtrack_find_affected` or `dtrack_copy_analysis`. All tools are listed in [Tools](07-tools.md). |
| **Tool group** | The tools of one area: Search, Findings, Policies, Triage read, Triage write (and System). Modes can be set per group. |
| **Connection** | One Dependency-Track instance with exactly one API key, e.g. `DTRACK` at `https://dtrack.example.local`. One connection is the default. |
| **Project** | One Dependency-Track project |
| **Node** | A parent project, e.g. a product family “Atlas” or a product “Atlas / Alpha” |
| **Leaf** | A project without children; it holds the SBOM and the findings, e.g. the release “Atlas / Alpha / Alpha 3.2” |
| **Path** | The position of a project in the product tree, e.g. “Atlas / Alpha / Alpha 3.2” |
| **Placeholder** | A parent the API key cannot see, shown grey as “(not visible)” so the path stays right |
| **Product tree** | The hierarchy of nodes and leaves as Dependency-Track holds it; permissions use the applied tree |
| **Finding** | A vulnerability in a component of a release |
| **Analysis / assessment** | The state, justification, response, details and suppression of a finding as set in Dependency-Track |
| **API key** | The access key of a team or, from Dependency-Track 5.2, of a service account |
| **Effective rights** | The permissions of the API key in Dependency-Track, read at every connection test |
| **Mode** | **Allowed**, **Ask** or **Blocked** |
| **Approval** | Your consent to a single tool call in mode **Ask** |
| **Dry run / preview** | The first call of a write over several findings: it changes nothing and returns a preview with a `previewId` |
| **Write job** | One executed write with its result per finding |
