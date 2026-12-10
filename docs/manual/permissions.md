# Permissions and approval

Every tool has one of three modes:

| Mode | Effect |
|---|---|
| **Allowed** | Runs immediately, also when the Manager is not running. Default for all read groups. |
| **Ask** | Every call needs your approval in DTrack MCP Manager; denied after 2 minutes without an answer, refused at once when the Manager is not running. |
| **Blocked** | Refused. A tool blocked everywhere is not even offered to the AI. Default for **Triage write**. |

Without any setting the AI reads everywhere and writes nowhere.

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

The **deepest level that sets a mode wins**: a mode on “Atlas / Alpha” overrides the connection for all Alpha
releases, a mode on “Atlas / Alpha / Alpha 3.2” overrides Alpha for that release. On each level a mode for a
single tool comes before the mode of its group. Placeholders (parents the key cannot see) only pass
settings down.

On top of that, the key's rights and visibility can only restrict: a hidden project is blocked (“no
access”), a missing right in Dependency-Track blocks the groups that need it. A mode never grants more than
Dependency-Track allows the key.

A call over several projects (a node, several releases) is checked per release; blocked releases drop out
and are named in the answer's `notes`. In Ask mode all releases of one call are asked once.

The Manager edits these settings on the page **Tools & permissions** ([Manager](manager.md)): a faded mode
is inherited, ↺ removes an override.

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

The connection ID is in `connections.json`, the project UUID in Dependency-Track or in `hierarchy\<id>.json`.
Group names: `Search`, `Findings`, `Policies`, `TriageRead`, `TriageWrite`. The server picks up changes
without restart.

## Writing

Writing is off until you switch it on. **Triage write** starts as **Blocked**; set it to **Ask** (approval
window for every write) or **Allowed** (write without asking) on a product node – it then holds for every
release below. Use **Tools & permissions** or:

```powershell
dtrack-mcp.exe connection write DTRACK "Atlas / Alpha" ask
```

While Triage write is Blocked everywhere, the write tools are not offered at all; a release that is not
switched on answers “Blocked for Atlas / Alpha / Alpha 3.2 (Triage write not switched on)”. There is no
other write switch.

## Effective rights

The connection test reads the permissions of the API key from Dependency-Track. Dependency-Track grants them
per team (or service account), so they hold for every project the key can see.

| Right in Dependency-Track | Needed for | When missing |
|---|---|---|
| `VIEW_PORTFOLIO` | projects, product tree, components | every tool of the connection is blocked (“no access”) |
| `VIEW_VULNERABILITY` | reading findings and assessments | Search, Findings, Triage read are blocked |
| `VIEW_POLICY_VIOLATION` | reading policy violations | Policies is blocked |
| `VULNERABILITY_ANALYSIS_UPDATE` | setting assessments | Triage write is blocked |

The coarse `VULNERABILITY_ANALYSIS` also counts for writing. A right shows `?` until the first connection
test; then Dependency-Track decides at the call. More rights never switch writing on by themselves; fewer
rights block at once.

## Approval

In Ask mode the server asks DTrack MCP Manager over a named pipe of your Windows user (no network port). If
the Manager is not running, the call is refused with “DTrack MCP Manager not running – approval not
possible”. No answer within 2 minutes counts as denied (“No answer – denied”). The window names the client,
tool, connection, projects and the data that would be sent. For a write it shows the action, the count, the
preview and how many findings changed since, the comment, the new values and the targets with state before →
after; the button names the count (“Allow 3 changes”). A dry run never asks. Comment and details text are
shown only there and never stored by the server.

## Audit log

Every call is written to `logs\audit-YYYYMMDD.jsonl` (kept 30 days): time, client, tool, connection,
projects, number of findings, result and duration; for writes also the step (dry run, execute), preview ID,
job ID and the numbers done, skipped and failed. **Metadata only** – no API keys, no comment or details
texts; vulnerability IDs are logged. Each write job is also recorded in `jobs\<jobId>.json`. Dependency-Track
itself keeps every assessment change in the finding's comment history.

The Manager's page **Activity log** shows and filters it and exports it as CSV.
