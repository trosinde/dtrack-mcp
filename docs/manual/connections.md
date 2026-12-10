# Connections and API keys

A **connection** is one Dependency-Track instance (for example `DTRACK` and `TEST`). One connection is the
default; every tool takes an optional `connection` parameter for the others.

The easiest way is the Manager: the setup wizard at the first start, later the page **Connections**
([Manager](manager.md)). The command line below does the same.

## Which API key

Create an API key in Dependency-Track and use it only for this server:

- A **team API key** (*Administration → Access Management → Teams*), or from Dependency-Track 5.2 a
  **service-account key**. Dependency-Track shows the key only once.
- The key's team (or service account) needs these permissions:

| Permission | Needed for | Without it |
|---|---|---|
| `VIEW_PORTFOLIO` | projects, product tree, components | every tool of the connection is blocked |
| `VIEW_VULNERABILITY` | reading findings and assessments | Search, Findings and Triage read are blocked |
| `VIEW_POLICY_VIOLATION` | reading policy violations | Policies is blocked |
| `VULNERABILITY_ANALYSIS_UPDATE` | setting assessments | Triage write is blocked |

For writing, the fine-grained `VULNERABILITY_ANALYSIS_UPDATE` is enough. The coarse `VULNERABILITY_ANALYSIS`
counts too, but it may also manage VEX documents and is therefore not recommended.

With portfolio access control active, the key sees only the projects its team is assigned to; other
projects do not exist for the server. The Manager can narrow what the key sees, never widen it.

The key is shared by everyone who uses it, so Dependency-Track cannot tell which person changed an
assessment. The server therefore adds a comment “Set by &lt;Windows user&gt; via &lt;client&gt; (DTrack MCP) · &lt;date time&gt;” to every
change; you can switch this off per connection on the **Connections** page (**Audit trail**).

## Commands

The API key is read from the input (one line) and stored encrypted for your Windows user (DPAPI). It is
never printed and cannot be shown again, only replaced.

| Command | Effect |
|---|---|
| `dtrack-mcp connection add <name> <url> [--default] [--allow-http] [--expires yyyy-mm-dd]` | Adds a connection and asks for its API key. The first connection becomes the default. `http://` needs `--allow-http` (the key would travel unencrypted). |
| `dtrack-mcp connection set-key <name>` | Replaces the API key (after expiry or revocation). |
| `dtrack-mcp connection test <name>` | Checks URL and key; shows the version, the key's kind (team or service account) and rights, and the number of visible projects; reads the product tree and applies it. |
| `dtrack-mcp connection list` | All connections with detected version and whether a key is stored. |
| `dtrack-mcp connection hide <name> <project>` / `unhide` | Makes a node or leaf and everything below it invisible to the AI (or visible again). |
| `dtrack-mcp connection write <name> <project> allowed\|ask\|blocked` | Sets the group **Triage write** on that node or leaf (same as on **Tools & permissions**). Writing is Blocked until switched on. |
| `dtrack-mcp connection remove <name>` | Removes the connection, its API key and its product tree. |

`<url>` is the base URL of the Dependency-Track **API server** (not the frontend), e.g.
`https://dtrack.example.local`. `<project>` is a path (`"Balances / XPR"`), `"name version"` or a UUID; run
`connection test` first so the product tree is known.

Example:

```powershell
dtrack-mcp.exe connection add DTRACK https://dtrack.example.local --expires 2027-06-30
dtrack-mcp.exe connection test DTRACK
dtrack-mcp.exe connection write DTRACK "Balances / XPR" ask
```

```text
DTRACK: Dependency-Track 5.2.3
API key: team Security Team
  VIEW_PORTFOLIO                 yes
  VIEW_VULNERABILITY             yes
  VIEW_POLICY_VIOLATION          yes
  VULNERABILITY_ANALYSIS_UPDATE  yes
Projects visible: 9 (6 leaves)
Hierarchy applied: 9 new, 0 moved, 0 removed
```

## Product tree

Projects in Dependency-Track form a hierarchy: **nodes** are parent projects (e.g. product family →
product), **leaves** are the projects without children that hold the SBOM and the findings (e.g. a release).
The server reads every project the key can see and rebuilds this tree as it is; every answer names the
path, e.g. “Balances / XPR / XPR 3.2”.

- If the key sees a leaf but not its parent, the parent appears grey as a placeholder “(not visible)” so the
  path stays right. A placeholder has no rights of its own; it only passes settings down.
- The tree that permissions use is the **applied** tree, saved in `hierarchy\<id>.json`. `connection test`
  applies the current tree at once. In the Manager, **Rescan** on **Tools & permissions** reads the tree
  again and lists the differences (new, moved, removed) – **Apply** takes them over.
- A project moved in Dependency-Track keeps its applied path until the next Apply; its own exceptions stay.
  Projects not in the applied tree yet use their live parents and inherit their settings.

## Hidden projects

A hidden node or leaf, and everything below it, is filtered out of every answer; asking for it gives
“no access – … is marked not visible”. Use it for projects the AI should never see, independent of what the
key could read.

## Data folder

`%LOCALAPPDATA%\DTrackMcpData\` (override with `DTRACKMCP_DATA`, for example for a portable setup):

| File | Contents |
|---|---|
| `connections.json` | Connections, detected version, key expiry and rights, hidden projects – no secrets |
| `secrets\<id>.bin` | The API key, DPAPI-encrypted for your Windows user |
| `permissions.json` | Allowed / Ask / Blocked ([Permissions](permissions.md)) |
| `hierarchy\<id>.json` | The applied product tree of a connection |
| `config.json` | Optional limits (below) |
| `update.json` | Optional update source ([Installation](installation.md#updates)) |
| `logs\audit-YYYYMMDD.jsonl` | Audit log, 30 days |
| `jobs\<jobId>.json` | Write jobs, 30 days |

## config.json

All values are optional; the defaults:

```json
{
  "maxParallelRequests": 4,
  "timeoutSeconds": 30,
  "pageSize": 100,
  "maxListItems": 20000,
  "findingsPageSize": 200,
  "maxLeavesPerCall": 500,
  "maxWriteFindings": 100,
  "previewMinutes": 15
}
```

| Value | Meaning |
|---|---|
| `maxParallelRequests` | Requests in parallel per connection |
| `timeoutSeconds` | Timeout per request |
| `pageSize` | Page size when reading lists; every list is read to the end anyway |
| `maxListItems` | One list may return at most this many items; above it the call fails instead of cutting silently |
| `findingsPageSize` | Findings per answer page of `dtrack_get_findings` |
| `maxLeavesPerCall` | Leaves one call may cover |
| `maxWriteFindings` | Findings one write job may change (the Manager's “Max findings per write job”) |
| `previewMinutes` | How long a dry-run preview can be executed |

## Outside Windows

On Linux and macOS (tests, containers) API keys are not stored; the server reads them from the
environment variable `DTRACKMCP_KEY_<NAME>` (connection name in capitals, other characters as `_`).
