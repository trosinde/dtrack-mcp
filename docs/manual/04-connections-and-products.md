# Connections and products

A **connection** is one Dependency-Track instance (for example `DTRACK` and `TEST`) with exactly one API key. One connection is the default; every tool takes an optional `connection` parameter for the others.

The easiest way is the Manager: the setup wizard at the first start, later the page **Connections**. The command line does the same (see [Set up on the command line](#set-up-on-the-command-line)).

Which API key to create and which permissions it needs is described in [Requirements](02-requirements.md#api-key-and-its-permissions).

## Set up a new connection

Without a connection the Manager opens the setup wizard “Set up a new connection” by itself; later **+ Connection** on the pages **Overview** or **Connections** opens it. The pills below the title show the steps: **Connection**, **Products**, one step per selected product and **Summary**. **Back** keeps what you entered, **Cancel** (or “← Connections”) leaves without saving: nothing is saved before **Apply**.

### Step Connection

![Setup wizard, step Connection: server URL, API key, key expiry, reminder and name of the connection QA, on the right the passed connection test with the rights of the key](images/wizard-1-connection.png)

| Field | Content |
|---|---|
| “Server URL” | Base URL of the Dependency-Track API server, e.g. `https://dtrack.example.local` |
| “API key” | The key from Dependency-Track: one API key for the whole server. Use the key of a team (or, from 5.2, a service account) with VIEW_PORTFOLIO, VIEW_VULNERABILITY and VIEW_POLICY_VIOLATION; for assessments also VULNERABILITY_ANALYSIS_UPDATE. It is encrypted with Windows DPAPI. |
| “Key expires (optional)” | Expiry date for the reminder; team keys have no expiry |
| “Remind me (days before)” | 3, 7, 14 or 30 days before the expiry |
| “Connection name” | Name of the connection, suggested from the URL; letters, digits, “-” and “_” only |
| “Allow plain HTTP (test servers only)” | Appears for an `http://` address; the key would travel unencrypted |

**Test connection** on the right shows the version and the number of visible releases, e.g. “Connection test passed · Dependency-Track 5.2.3 · 6 releases visible”, and the rights of the key (yes or no per permission). **Next** is possible only after a passed test.

### Step Products

![Setup wizard, step Products: the top-level products Atlas, Lab Secret 1.0 and the placeholder (Nova) with the rights of the key per tool group and the status; Lab Secret is unticked](images/wizard-2-products.png)

The wizard lists the top-level products of the product tree the key can see, with the line “&lt;server&gt; · 3 products, 6 releases visible to this API key · rights checked 09:14”. Per product:

| Column | Content |
|---|---|
| “Selection” | Ticked products are set up; unticked ones and everything below them are hidden from the AI (“no access”) |
| “Product” | Name and number of releases. A parent the key cannot see is shown as a placeholder, e.g. “(Nova) not visible · placeholder”; it cannot be selected and the releases below it the key can see stay visible. |
| “Search”, “Findings”, “Policies”, “Triage read”, “Triage write” | The rights of the API key for the tool group: yes (green), no (red, the tools of this group are blocked) or n/a (placeholder). Search, Findings and Triage read need VIEW_VULNERABILITY, Policies VIEW_POLICY_VIOLATION, Triage write VULNERABILITY_ANALYSIS_UPDATE. Dependency-Track sets them per team or service account, so they are the same for every product of the key. |
| “Status” | “new”, or “already set up” for a product that is not hidden in an existing connection |

The dropdown filters “All products”, “New only” and “Already set up”; **Select all** ticks every new product. Below the table: “Default for new products: read = Allowed · Triage write = Blocked.” You can change visibility later on **Tools & permissions** (see [Hidden projects](#hidden-projects)).

### Step Product (one per selected product)

![Setup wizard, step Product 1 of 1 · Atlas: the mode per tool group with Triage write set to Ask, on the right the rights of the key](images/wizard-3-product.png)

For each selected product you choose the mode per tool group – **Allowed**, **Ask** or **Blocked** – for Search, Findings, Policies, Triage read and Triage write. Pre-set is what the product inherits (by default read = Allowed, Triage write = Blocked). A group the key has no right for is locked to Blocked with the reason, e.g. “key lacks VULNERABILITY_ANALYSIS_UPDATE”. Only modes you change are stored, on the product node in `permissions.json`; everything below the product follows them. Finer settings, per tool or per release, are on **Tools & permissions**. **Skip the rest** keeps the defaults for the remaining products and goes to the summary.

### Step Summary

![Setup wizard, step Summary: connection QA, the products set up with their rights and changed modes, the hidden product Lab Secret 1.0](images/wizard-4-summary.png)

The summary shows the connection, the products set up with their changed modes, the hidden products and the number of changed modes. **Apply** saves the connection (the API key once, encrypted), hides the unticked products, stores the changed modes and applies the product tree; running servers reload. Then set up your AI clients on the page **Clients** (see [MCP clients](05-mcp-clients.md)).

## Discover products

**Discover products** on the page **Connections** opens the same wizard for the selected connection, starting at the step **Products** (“Discover products · PROD”). It reads the product tree with the stored key; products that are not hidden show “already set up”, hidden and new ones “new”. Tick the ones to set up and go on as above.

## Edit a connection

![Page Connections with the connection PROD after a connection test: version 5.2.3, key expiry, portfolio access, visible releases, the effective rights of the key and the audit trail](images/connections.png)

On the page **Connections** you select a connection on the left and edit it on the right:

| Item | Content |
|---|---|
| “Name”, “Server URL” | Name and base URL of the API server |
| “Default connection” | The connection used when the AI names none |
| “Allow http:// (not recommended)” | `http://` permission |
| “API key (stored encrypted, cannot be shown again)” | A stored key shows “stored · ••••”. **Replace** enters a new key (after expiry or revocation). |
| “Key expires”, “Remind me (days before)” | Expiry date and reminder: 3, 7, 14 or 30 days before |
| “Audit trail” | “Add a comment to every assessment change”: the comment “Set by &lt;user&gt; via &lt;client&gt; (DTrack MCP)” on every assessment change (on by default). “The key is shared by the whole area, so Dependency-Track cannot tell who changed what. This comment can.” |

**Test connection** shows version, key expiry, portfolio access (full or limited), visible releases, deprecated API calls and the **effective rights of this key** – one line per permission with “Granted” (yes, no, ?) and what it unlocks. “Read from Dependency-Track at every connection test. A mode in “Tools & permissions” can only restrict these rights, never extend them.” If the product tree changed since it was applied, the test adds the line “Product tree” with “review”.

**Save** stores the changes. **Discover products** opens the setup wizard for this connection (see [Discover products](#discover-products)). **Product tree …** opens the tree on **Tools & permissions**. **Remove** asks “Remove &lt;name&gt; and its stored API key?” and deletes the key and the product tree too; permissions set for it are kept.

### Key reminders

When an API key expires within its reminder days, the connection turns yellow and a notification appears. An expired or rejected key turns red; replace it on the page **Connections**.

## Product tree

Projects in Dependency-Track form a hierarchy: **nodes** are parent projects (e.g. product family → product), **leaves** are the projects without children that hold the SBOM and the findings (e.g. a release). The server reads every project the key can see and rebuilds this tree as it is; every answer names the path, e.g. “Atlas / Alpha / Alpha 3.2”.

- If the key sees a leaf but not its parent, the parent appears grey as a placeholder “(not visible)” so the path stays right. A placeholder has no rights of its own; it only passes settings down.
- The tree that permissions use is the **applied** tree, saved in `hierarchy\<id>.json`. `connection test` on the command line applies the current tree at once.
- A project moved in Dependency-Track keeps its applied path until the next **Apply**; its own exceptions stay. Projects not in the applied tree yet use their live parents and inherit their settings.

## Rescan and apply

On **Tools & permissions**, **Rescan** reads the tree and the key's rights again and lists the differences: new, moved and removed projects. **Apply** takes them over into the applied tree. Until then permissions keep working on the applied tree.

![Page Tools & permissions with the product tree of PROD: nodes, releases, a grey placeholder and a hidden release](images/permissions.png)

## Hidden projects

A hidden node or leaf, and everything below it, is filtered out of every answer; asking for it gives “no access – … is marked not visible”. Use it for projects the AI should never see, independent of what the key could read.

Hide or show a project with **hide** in its row on **Tools & permissions**, in the step **Products** of the setup wizard, or on the command line with `dtrack-mcp connection hide` / `unhide`.

## Set up on the command line

The command `dtrack-mcp.exe connection …` sets up connections without the Manager, e.g. for scripts. The API key is read from the input (one line) and stored encrypted for your Windows user (DPAPI). It is never printed and cannot be shown again, only replaced.

| Command | Effect |
|---|---|
| `dtrack-mcp connection add <name> <url> [--default] [--allow-http] [--expires yyyy-mm-dd]` | Adds a connection and asks for its API key. The first connection becomes the default. `http://` needs `--allow-http` (the key would travel unencrypted). |
| `dtrack-mcp connection set-key <name>` | Replaces the API key (after expiry or revocation). |
| `dtrack-mcp connection test <name>` | Checks URL and key; shows the version, the key's kind (team or service account) and rights, and the number of visible projects; reads the product tree and applies it. |
| `dtrack-mcp connection list` | All connections with detected version and whether a key is stored. |
| `dtrack-mcp connection hide <name> <project>` / `unhide` | Makes a node or leaf and everything below it invisible to the AI (or visible again). |
| `dtrack-mcp connection write <name> <project> allowed\|ask\|blocked` | Sets the group **Triage write** on that node or leaf (same as on **Tools & permissions**). Writing is Blocked until switched on. |
| `dtrack-mcp connection remove <name>` | Removes the connection, its API key and its product tree. |

`<url>` is the base URL of the Dependency-Track **API server** (not the frontend), e.g. `https://dtrack.example.local`. `<project>` is a path (`"Atlas / Alpha"`), `"name version"` or a UUID; run `connection test` first so the product tree is known.

Example:

```powershell
dtrack-mcp.exe connection add DTRACK https://dtrack.example.local --expires 2027-06-30
dtrack-mcp.exe connection test DTRACK
dtrack-mcp.exe connection write DTRACK "Atlas / Alpha" ask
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

Exit codes and all messages are in [Reference](11-reference.md#server-command-line).
