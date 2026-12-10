# Permissions and approvals

You decide what the AI may do. Every tool has one of three modes – on the tool group, the tool, the connection and every node and release of the product tree. On top of that, the API key's rights in Dependency-Track and the hidden projects can only restrict.

Without any setting the AI reads everywhere and writes nowhere.

## The three modes

| Mode | Effect |
|---|---|
| **Allowed** | Runs right away, also when the Manager is not running. Default for all read groups. |
| **Ask** | Every call needs your approval in DTrack MCP Manager; denied after 2 minutes without an answer, refused at once when the Manager is not running. |
| **Blocked** | Refused. A tool blocked everywhere is not even offered to the AI. Default for **Triage write**. |

## Tool groups

| Group | Tools | Default |
|---|---|---|
| System | `dtrack_list_connections`, `ping` | always Allowed, cannot be changed |
| Search | `dtrack_get_vulnerability`, `dtrack_find_affected`, `dtrack_find_component` | Allowed |
| Findings | `dtrack_get_hierarchy`, `dtrack_get_project_versions`, `dtrack_get_findings`, `dtrack_diff_findings` | Allowed |
| Policies | `dtrack_get_policy_violations` | Allowed |
| Triage read | `dtrack_get_analysis`, `dtrack_find_related_analyses` | Allowed |
| Triage write | `dtrack_set_analysis`, `dtrack_copy_analysis` | Blocked |

## Levels

A mode can be set on these levels, from general to specific:

1. **Group** – e.g. Findings for all connections
2. **Tool** – e.g. `dtrack_diff_findings` for all connections
3. **Connection** – per group or per tool for one connection
4. **Every node of the product tree** – per group or per tool; holds for everything below it
5. **Leaf** – per group or per tool for one release

The **deepest level that sets a mode wins**: a mode on “Atlas / Alpha” overrides the connection for all Alpha releases, a mode on “Atlas / Alpha / Alpha 3.2” overrides Alpha for that release. On each level a mode for a single tool comes before the mode of its group. Placeholders (parents the key cannot see) only pass settings down.

On top of that, the key's rights and visibility can only restrict: a hidden project is blocked (“no access”), a missing right in Dependency-Track blocks the groups that need it. A mode never grants more than Dependency-Track allows the key.

A call over several projects (a node, several releases) is checked per release; blocked releases drop out and are named in the answer's `notes`. In mode Ask all releases of one call are asked once.

## Tools & permissions

![Page Tools & permissions: the product tree of PROD with the modes per tool group, inherited modes faded, overrides on Atlas / Alpha and Atlas / Beta, a placeholder parent and a hidden release](images/permissions.png)

The page **Tools & permissions** shows per connection a matrix: rows are the defaults, the connection and the product tree (nodes, leaves, grey placeholders), columns the tool groups **Search**, **Findings**, **Policies**, **Triage read**, **Triage write** and the key's **Effective rights**.

- Click a cell to cycle Allowed → Ask → Blocked → inherited; right-click to set (“faded = inherited from the level above · click cycles, right-click sets”).
- A faded mode is inherited from the level above; **↺** removes an override.
- **hide** makes a project invisible to the AI (see [Hidden projects](04-connections-and-products.md#hidden-projects)).
- Cells show “Blocked · no right” or “Blocked · not visible” where the key or the visibility restricts the mode.
- **Rescan** reads the tree and rights again, **Apply** takes over the listed changes (new, moved, removed), see [Rescan and apply](04-connections-and-products.md#rescan-and-apply).
- Below: exceptions for single tools and **Max findings per write job** (default 100).
- **Save** stores the changes. Running servers pick them up without restart.

### Edit permissions without the Manager

Without the Manager, edit `permissions.json` in the data folder:

```json
{
  "groups": { "Policies": "Ask" },
  "tools": { "dtrack_find_component": "Blocked" },
  "connections": { "<connection id>": { "groups": { "Findings": "Allowed" } } },
  "projects": {
    "<connection id>/<project uuid>": { "groups": { "TriageWrite": "Ask" }, "label": "Atlas / Alpha" }
  }
}
```

The connection ID is in `connections.json`, the project UUID in Dependency-Track or in `hierarchy\<id>.json`. Group names: `Search`, `Findings`, `Policies`, `TriageRead`, `TriageWrite`. The server picks up changes without restart.

## Writing

Writing is off until you switch it on. **Triage write** starts as **Blocked**; set it to **Ask** (approval window for every write) or **Allowed** (write without asking) on a product node – it then holds for every release below. Use **Tools & permissions** or:

```powershell
dtrack-mcp.exe connection write DTRACK "Atlas / Alpha" ask
```

While Triage write is Blocked everywhere, the write tools are not offered at all; a release that is not switched on answers “Blocked for Atlas / Alpha / Alpha 3.2 (Triage write not switched on)”. There is no other write switch.

How a write runs – dry run, preview, execute – is described in [Tools](07-tools.md#dry-run-preview-and-execute).

## Effective rights

The connection test reads the permissions of the API key from Dependency-Track. Dependency-Track grants them per team (or service account), so they hold for every project the key can see.

| Right in Dependency-Track | Needed for | When missing |
|---|---|---|
| `VIEW_PORTFOLIO` | projects, product tree, components | every tool of the connection is blocked (“no access”) |
| `VIEW_VULNERABILITY` | reading findings and assessments | Search, Findings, Triage read are blocked |
| `VIEW_POLICY_VIOLATION` | reading policy violations | Policies is blocked |
| `VULNERABILITY_ANALYSIS_UPDATE` | setting assessments | Triage write is blocked |

The coarse `VULNERABILITY_ANALYSIS` also counts for writing. A right shows `?` until the first connection test; then Dependency-Track decides at the call. More rights never switch writing on by themselves; fewer rights block at once.

## Give an approval

In mode **Ask** the server asks DTrack MCP Manager over a named pipe of your Windows user (no network port). A window “DTrack MCP – Approval” appears.

![Tray menu of DTrack MCP Manager beside the approval window: Claude Code wants to read findings in Atlas / Beta / Beta 1.0](images/tray.png)

### Read

![Approval window of a read: Claude Code wants to read findings in Atlas / Beta / Beta 1.0, with tool, connection, projects and the data sent](images/approval-read.png)

The window names the client, tool, connection, projects, the data sent and why it asks, e.g. “Claude Code wants to read findings in Atlas / Alpha / Alpha 3.2”. **Allow** runs the call, **Deny** refuses it (“Denied by the user”). Without an answer the call is denied after 2 minutes; the window counts down (“Denied in 1:24”). Several requests stack; a call over several projects is asked once.

### Write

![Approval window of dtrack_copy_analysis: copy ‹not affected› for a vulnerability from Alpha 3.1 to Alpha 3.2, with source, comment added, new assessment and the target with state before and after; Alpha 3.0 skipped](images/approval-copy.png)

A write is asked when it is executed, not at the dry run. The window names the action (“Claude Code wants to set ‹not affected› for CVE-2021-44832 in 3 versions of Alpha”), the number of changes and skipped targets, the preview and how many findings changed since it, the source of a copy, the comment that will be added, the new assessment (state, justification, response, suppressed, details) and the targets with version, component and state before → after. The button says how many: **Allow 3 changes**. Comment and details text appear only in this window, never in the log and never stored by the server.

### When nobody answers

| Situation | Result |
|---|---|
| The Manager is not running | refused at once: “DTrack MCP Manager not running – approval not possible” |
| No answer within 2 minutes | “No answer – denied” |
| **Deny** | “Denied by the user” |

**Show open approval (N)** in the tray menu brings a waiting approval to the front; on the page **Activity log** a waiting call opens its approval window.

### Approvals in the log

![Activity log with tool calls of Claude Code and Claude Desktop, results OK, error, denied, blocked and waiting](images/log.png)

Every request and its result are in the activity log (see [Log and data](08-log-and-data.md)).

## Stop all servers

**Stop all server instances** in the tray menu, or **Stop** on the **Overview**, pauses every running server: every tool call is rejected with “Paused by the user – resume in DTrack MCP Manager”, and the tray icon turns grey with pause bars. **Resume all server instances** or **Resume** lifts it.

**Restart** on the **Overview** lets all running servers reload connections and permissions.
