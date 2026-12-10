# DTrack MCP Manager

The Manager is the tray app for everything around the server: connections and API keys, the product tree
and which products the AI sees, tool permissions, approvals, MCP client setup and the activity log. It runs
for your Windows user only and needs no admin rights. The server (`dtrack-mcp.exe`) works without it; only
tools in mode **Ask** need the Manager running.

## Tray icon

| Icon | Meaning |
|---|---|
| Accent-coloured (indigo) tile | All connections OK |
| Yellow dot | An approval is waiting or an API key expires soon |
| Red dot | A connection is unreachable or its API key was rejected |
| Grey tile with pause bars | All server instances stopped – every tool call is rejected |

A click opens the menu, a double-click opens the Manager. The menu shows the connections with their state,
**Open manager**, **Show open approval (N)**, **Stop all server instances** / **Resume all server
instances**, **Start with Windows** and **Exit**. “Start with Windows” writes only your user's `Run` key and
starts the Manager minimised to the tray. The setup turns it on; uninstalling removes it.

## First start: setup wizard

Without a connection the Manager opens the wizard (later: **+ Connection**):

1. **Connection** – server URL of the Dependency-Track API server (e.g. `https://dtrack.example.local`), a
   name (suggested from the URL), the API key and optionally its expiry date (team keys have none).
   **Test connection** shows the version, the number of visible releases and the key's rights. `http://`
   needs an extra tick. Nothing is saved until the test has passed.
2. **Products** – tick the top-level products the AI may see. Unticked products and everything below them
   are hidden: every tool answers “no access” for them.
3. **MCP clients** – set up your AI clients (see **Clients** below), or skip.
4. **Done** – restart the AI client and try a prompt, e.g. “Which releases on DTRACK are affected by
   CVE-2021-44228?”

## Pages

| Page | What you do there |
|---|---|
| **Overview** | Server state with **Restart** (all running servers reload connections and permissions) and **Stop** / **Resume**; figures for connections, tool calls today, errors (24 h) and open approvals; the connections with version, key expiry, number of releases, key rights and status; active AI sessions and clients. |
| **Connections** | Edit name, server URL, default connection, `http://` permission, key expiry and reminder (3, 7, 14 or 30 days before). **Replace** enters a new API key; a stored key is never shown again (“stored · ••••”). **Audit trail**: add the comment “Set by &lt;user&gt; via &lt;client&gt; (DTrack MCP)” to every assessment change (on by default). **Test connection** shows version, key expiry, portfolio access (full or limited), visible releases, deprecated API calls and the **effective rights of this key**. **Product tree …** opens it on **Tools & permissions**; **Remove** deletes the key and the product tree too. |
| **Tools & permissions** | Per connection a matrix: rows are the defaults, the connection and the product tree (nodes, leaves, grey placeholders), columns the tool groups **Search**, **Findings**, **Policies**, **Triage read**, **Triage write** and the key's **effective rights**. Click a cell to cycle Allowed → Ask → Blocked → inherited; right-click to set. A faded mode is inherited from the level above, **↺** removes an override, **hide** makes a project invisible to the AI. Cells show “Blocked · no right” or “Blocked · not visible” where the key or visibility restricts the mode. **Rescan** reads the tree and rights again, **Apply** takes over the listed changes (new, moved, removed). Below: exceptions for single tools and **Max findings per write job** (default 100). See [Permissions and approval](permissions.md). |
| **Activity log** | Every tool call of the last 30 days – metadata only, no API keys, no comment or details texts. Filters for period (today, 7 days, 30 days), client, connection and result (errors, denied / blocked, waiting, **Write jobs and previews**); **Export** (CSV) and **Open folder**. A waiting call opens its approval window. Selecting a write job shows who ran it via which client, the preview, the approval and the result per finding (done, skipped, failed, with the reason and the state before → after). |
| **Clients** | Claude Code (**Run** or **Copy command**: `claude mcp add --scope user dependency-track …`), Claude Desktop and VS Code (**Write to config**: the file is changed in place, other entries and comments stay, a backup is kept), OpenCode in WSL (a snippet with the WSL path). Each card also offers **Copy setup prompt** and **Remove**. No configuration contains an API key. |

## Approvals

For a tool in mode **Ask** a window appears: “Claude Code wants to read findings in Atlas / Alpha / Alpha 3.2”,
with tool, connection, projects, the data sent and why it asks. **Allow** runs the call, **Deny** refuses it
(“Denied by the user”). Without an answer the call is denied after 2 minutes (“Denied in 1:24”). Several
requests stack; a call over several projects is asked once.

A write is asked when it is executed, not at the dry run. The window names the action (“Claude Code wants
to set ‹not affected› for CVE-2021-44832 in 3 versions of Alpha”), the number of changes and skipped targets,
the preview and how many findings changed since it, the source of a copy, the comment that will be added,
the new assessment (state, justification, response, suppressed, details) and the targets with version,
component and state before → after. The button says how many: **Allow 3 changes**. Comment and details text
appear only in this window, never in the log.

## Key reminders

When an API key expires within its reminder days, the connection turns yellow and a notification appears.
An expired or rejected key turns red; replace it on the **Connections** page.

## Appearance

The Manager follows the Windows app theme (light or dark) when it starts.

## Updates

The footer shows the version, the install type and the update state; see
[Installation](installation.md#updates).
