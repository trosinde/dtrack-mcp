# Tools

The tools are building blocks for three use cases: find affected products, see what is open per product or
release, and assess findings. The AI combines them itself. Every answer starts with a one-line summary,
followed by compact JSON, and names the hierarchy path of each project, e.g. “Atlas / Alpha / Alpha 3.2”.

## Basics

Which tools the AI gets depends on the modes (see [Permissions and approvals](06-permissions-and-approvals.md)): a tool blocked everywhere is not offered at all. Every tool description the AI receives ends with its group, e.g. “[Findings]”.

Common parameters:

| Parameter | Meaning |
|---|---|
| `connection` | Connection name; default connection if omitted |
| `project`, `node`, `source`, `from`, `to` | A project of the product tree: path (`Atlas / Alpha / Alpha 3.2`), `name version` (`Alpha 3.2`), name (`Alpha`) or UUID. A node covers all leaves under it. An ambiguous name fails with the candidates' paths. |
| `severity` | `CRITICAL`, `HIGH`, `MEDIUM`, `LOW`, `INFO`, `UNASSIGNED` (several allowed) |
| `page` | Page of a long answer, starting at 1 (see `nextPage`) |

Lists are always read to the end (Dependency-Track 5 returns 100 entries per page). Nothing is cached:
every call reads the current state.

## Search

### dtrack_get_vulnerability

Details of one vulnerability by ID (`CVE-…`, `GHSA-…`, OSV or other IDs; `SOURCE:ID` names the source):
description, severity, CVSS v3/v4, EPSS, KEV, CWE, aliases, references, vulnerable and patched versions.

| Parameter | |
|---|---|
| `id` | required, e.g. `CVE-2021-44228` |

### dtrack_find_affected

All projects and releases that contain a vulnerability, across all products the key can see. Searches the
aliases too, because the same vulnerability is often listed as CVE in one place and GHSA in another. Per
hit: path, version, component with version, the ID it was found under, analysis state, suppressed.

| Parameter | |
|---|---|
| `id` | required |
| `includeAliases` | default `true` |
| `activeOnly` | only active projects, default `true` |

*Prompt:* “Which products and releases contain CVE-2021-44228?”

```text
CVE-2021-44228: 4 projects in 3 products, 4 findings, 2 not assessed (searched: CVE-2021-44228, GHSA-jfh8-c2jp-5v3q).
{"id":"CVE-2021-44228","severity":"CRITICAL","searched":["CVE-2021-44228","GHSA-jfh8-c2jp-5v3q"],
 "hits":[{"path":"Atlas / Alpha / Alpha 3.0","project":"Alpha","version":"3.0","component":"org.apache.logging.log4j:log4j-core@2.14.1",
 "foundAs":"CVE-2021-44228","state":"NOT_AFFECTED",…},…,{"path":"Nova / Gamma 2.0",…,"foundAs":"GHSA-jfh8-c2jp-5v3q","state":"NOT_SET"}],"connection":"DTRACK"}
```

### dtrack_find_component

Projects and versions that contain a component, for cases without a vulnerability ID. Exact match on name
(and group) or on the package URL – Dependency-Track 5 has no fuzzy search.

| Parameter | |
|---|---|
| `name` | exact, case-insensitive, e.g. `log4j-core` |
| `group` | exact, e.g. `org.apache.logging.log4j` |
| `purl` | e.g. `pkg:maven/org.apache.logging.log4j/log4j-core@2.14.1`; without version: all versions |
| `version` | only this component version |
| `activeOnly` | default `true` |

Give `name` (optionally with `group`) or `purl`.

*Prompt:* “Which projects contain log4j-core 2.14.1?”

## Findings

### dtrack_get_hierarchy

The product hierarchy as Dependency-Track holds it: nodes are parent projects, leaves hold the SBOM and the
findings. Per leaf: version, active, last SBOM import, findings per severity. Parents the key cannot see
appear as placeholders. The AI starts here to learn names and paths.

| Parameter | |
|---|---|
| `node` | start at this node; whole tree if omitted |
| `depth` | levels below the start; all if omitted |
| `name` | only nodes and leaves whose name contains this text (parents kept for the path) |
| `tag` | only leaves with this tag |
| `activeOnly` | default `false` |

### dtrack_get_project_versions

All versions of a product (projects with the same name) or all leaves under a node, newest first, with
active, latest flag, last SBOM import and findings per severity. Parameter: `project` (required).

### dtrack_get_findings

Findings (a vulnerability in a component) of a leaf or of all leaves under a node, sorted by severity and
EPSS. By default only key, vulnerability, component, severity and analysis state; more with `fields`, the
full analysis with `dtrack_get_analysis`. 200 findings per page.

| Parameter | |
|---|---|
| `project` | required, leaf or node |
| `severity` | filter |
| `state` | `open` (= `NOT_SET` and `IN_TRIAGE`) or analysis states, several allowed |
| `includeSuppressed` | default `false` |
| `fields` | extra fields: `title`, `cvss`, `epss`, `kev`, `cwes`, `aliases`, `details`, `suppressed`, `purl`, `uuids` |
| `page` | |

*Prompt:* “What is open in Alpha 3.2?”

```text
Atlas / Alpha / Alpha 3.2: 3 findings (1 critical, 1 high, 1 medium).
{"path":"Atlas / Alpha / Alpha 3.2","findings":[{"key":"…","vulnerability":"CVE-2021-44832","component":"org.apache.logging.log4j:log4j-core@2.17.0",
 "severity":"MEDIUM","state":"NOT_SET"},…],"total":3,"connection":"DTRACK"}
```

### dtrack_diff_findings

Compares the findings of two leaves, e.g. release 3.1 and 3.2: new, gone and unchanged (same vulnerability
in the same component, any component version); for unchanged ones whether analysis state and suppression
match.

| Parameter | |
|---|---|
| `from` | required, the older leaf |
| `to` | required, the newer leaf |
| `includeSuppressed` | default `true` |

*Prompt:* “What is new in Alpha 3.2 compared to 3.1?”

## Policies

### dtrack_get_policy_violations

Policy violations of a leaf or of all leaves under a node: component, policy and condition, type, level and
the existing analysis. Read only – the server never sets an analysis of a violation.

| Parameter | |
|---|---|
| `project` | required |
| `type` | `LICENSE`, `SECURITY`, `OPERATIONAL` |
| `level` | `INFO`, `WARN`, `FAIL` |
| `includeSuppressed` | default `false` |
| `page` | |

## Triage read

### dtrack_get_analysis

The full analysis of a vulnerability in one release: state, justification, response, details, suppressed,
the complete comment history with time and author, and `stamp` – a read mark the write tools use as
overwrite protection. Several components with the same vulnerability are listed one by one.

| Parameter | |
|---|---|
| `project` | required, the leaf (release) |
| `vulnerability` | required, ID or the finding `key` from `dtrack_get_findings` |
| `component` | only this component (name, `group:name`, purl or UUID) |

### dtrack_find_related_analyses

The same vulnerability in all versions of a product (projects with the same name) or in all leaves under a
node: per version the component and the current analysis. The AI uses it before copying an assessment.
Parameters: `vulnerability` and `project` (both required).

## Triage write

These two tools change Dependency-Track. They are **Blocked** until you switch **Triage write** on for a
product with **Ask** or **Allowed** (see [Permissions and approvals](06-permissions-and-approvals.md#writing)), and the key needs
`VULNERABILITY_ANALYSIS_UPDATE`. The AI uses them only when you ask for it.

Allowed values, checked before anything is sent:

| Field | Values |
|---|---|
| `state` | `NOT_SET`, `IN_TRIAGE`, `EXPLOITABLE`, `FALSE_POSITIVE`, `NOT_AFFECTED`, `RESOLVED` |
| `justification` | `CODE_NOT_PRESENT`, `CODE_NOT_REACHABLE`, `REQUIRES_CONFIGURATION`, `REQUIRES_DEPENDENCY`, `REQUIRES_ENVIRONMENT`, `PROTECTED_BY_COMPILER`, `PROTECTED_AT_RUNTIME`, `PROTECTED_AT_PERIMETER`, `PROTECTED_BY_MITIGATING_CONTROL` |
| `response` | `CAN_NOT_FIX`, `WILL_NOT_FIX`, `UPDATE`, `ROLLBACK`, `WORKAROUND_AVAILABLE` |

Rules: a justification is only allowed with `NOT_AFFECTED`. `NOT_AFFECTED` and `FALSE_POSITIVE` need
`details`, so the decision can be followed later.

### dtrack_set_analysis

Sets the analysis of one or more findings (the same new values for all).

| Parameter | |
|---|---|
| `findings` | list of `{project, vulnerability, component?, stamp?}`; `stamp` from `dtrack_get_analysis` |
| `state`, `justification`, `response` | new values |
| `details` | why the decision was made |
| `comment` | added to the finding's history |
| `suppressed` | `true` or `false` |
| `dryRun` | default `true` for more than one finding |
| `previewId` | execute this preview; give nothing else |

A single finding is written directly unless `dryRun=true`.

### dtrack_copy_analysis

Copies the assessment of a vulnerability from one release to others: named leaves or all leaves under a
node, aliases included. The copied record gets the comment “Copied from &lt;source&gt; via MCP”.

| Parameter | |
|---|---|
| `vulnerability` | required |
| `source` | required, the release whose assessment is copied |
| `component` | the component in the source when the vulnerability affects several |
| `targets` | target leaves, **or** |
| `node` | all leaves under this node (the source is left out) |
| `overwrite` | also overwrite targets that are already assessed; default `false` (only `NOT_SET` and `IN_TRIAGE` are changed) |
| `allowComponentChange` | also copy where the affected component has another version than in the source; default `false` |
| `dryRun` | default `true` |
| `previewId` | execute this preview; give nothing else |

The component hurdle is deliberate: “not affected, code not reachable” may no longer hold for another
version of the component.

### Dry run, preview and execute

An assessment is never overwritten silently. For more than one finding the first call writes nothing: it
returns a preview with a `previewId`, the changes per target (field before → after), the skipped targets
with their reason and the mode (Allowed or Ask).

*Prompt:* “Copy the assessment of CVE-2021-44832 from Alpha 3.1 to all versions of Alpha.”

```text
Preview p-7f3a91c2 · nothing changed. Would copy ‹not affected› for CVE-2021-44832 from Alpha 3.1 to 2 versions of Alpha (2 findings, 1 skipped).
{"dryRun":true,"previewId":"p-7f3a91c2","validUntil":"…","connection":"DTRACK","count":2,
 "changes":[{"path":"Atlas / Alpha / Alpha 3.0","component":"org.apache.logging.log4j:log4j-core@2.17.0","vulnerability":"CVE-2021-44832",
 "change":"state NOT_SET → NOT_AFFECTED, justification – → CODE_NOT_REACHABLE, details added"},…],
 "skipped":[{"path":"Atlas / Alpha / Alpha 3.2","reason":"component differs","state":"NOT_SET"}],
 "mode":"Ask","next":"To write, call dtrack_copy_analysis with previewId=\"p-7f3a91c2\" and nothing else – the user is asked to approve."}
```

**Execute.** A second call with `previewId` only writes exactly the findings of the preview. In mode Ask the
Manager shows the approval window first. The answer reports every target as done, skipped or failed:

```text
copy ‹not affected› for CVE-2021-44832 from Alpha 3.1 to 2 versions of Alpha: 2 done, 1 skipped, 0 failed (job j-0419c3d2).
```

Reasons for “skipped”:

| Reason | Meaning |
|---|---|
| `already assessed` | the target has an analysis other than `NOT_SET` or `IN_TRIAGE` and `overwrite` is not set |
| `changed since read` | the analysis changed since it was read (stamp) or since the preview |
| `not present` | the vulnerability is not in this version, or the version is no longer in Dependency-Track |
| `component differs` | the affected component has another version than in the source; copy only with `allowComponentChange` |
| `blocked` | Triage write is Blocked for the target |
| `no change` | the target already has these values |

Rules:

- A preview lives in the server process that made it, is valid for 15 minutes (`previewMinutes` in
  `config.json`) and runs at most once.
- At most 100 findings per job (**Max findings per write job** in the Manager, `maxWriteFindings`); a larger
  request fails and asks to narrow it.
- Each finding is written on its own (`PUT /api/v1/analysis`) and never repeated.
- Unless switched off per connection, every change carries the comment
  “Set by &lt;Windows user&gt; via &lt;client&gt; (DTrack MCP) · &lt;date time&gt;”.
- Each job is recorded in `jobs\<jobId>.json` (finding keys, results, analysis before – not the comment or
  details text).

## System

`dtrack_list_connections` lists the connections with version, API key state, the key's rights and the
number of hidden projects (never the key). `ping` checks that the MCP server runs; it does not contact
Dependency-Track. Both are always allowed.

## Limits

- One call covers at most 500 leaves (`maxLeavesPerCall`); narrow to a node further down.
- One list may return at most 20,000 items (`maxListItems`); above it the call fails instead of cutting.
- Only `dtrack_set_analysis` and `dtrack_copy_analysis` write to Dependency-Track; dry runs and all other
  tools read only.
- At most 4 requests run in parallel per connection; one retry on 429/503.

The limits can be changed in `config.json` (see [Reference](11-reference.md#limits-config-file)).

## Example questions

| Use case | Question |
|---|---|
| Affected products | “Which products and releases contain CVE-2021-44228?” |
| Affected products | “Which projects contain log4j-core 2.14.1?” |
| Open in a release | “What is open in Alpha 3.2?” |
| Compare releases | “What is new in Alpha 3.2 compared to 3.1?” |
| Assess | “How was CVE-2021-44832 assessed in other releases? Copy it to the open ones as a dry run.” |
| Assess | “Copy the assessment of CVE-2021-44832 from Alpha 3.1 to all versions of Alpha.” |
