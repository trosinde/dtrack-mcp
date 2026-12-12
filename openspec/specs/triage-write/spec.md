# triage-write Specification

## Purpose
Lets AI clients assess findings, singly or copied to other releases, with dry run, approval, limits and a job record, and never overwrites silently.

## Requirements

### Requirement: Writing is off until switched on
`dtrack_set_analysis` and `dtrack_copy_analysis` SHALL be the only tools that write, in group "Triage write", which MUST default to Blocked. While blocked on a connection the tools are not listed and a call is refused with a hint to set "Triage write" to Ask (or Allowed) on a product under "Tools & permissions". A key without `VULNERABILITY_ANALYSIS_UPDATE` (or `VULNERABILITY_ANALYSIS`) MUST keep writing blocked.

#### Scenario: Default settings
- **WHEN** `dtrack_set_analysis` is called on a fresh installation
- **THEN** it is refused with "… Writing is off until the user sets “Triage write” to Ask (or Allowed) on a product under “Tools & permissions” in DTrack MCP Manager."

### Requirement: Only the analysis endpoint is written
The only writing request in `src/` MUST be `PUT /api/v1/analysis`, sent only from `DTrackWriter` and only by the code of `dtrack_set_analysis` and `dtrack_copy_analysis`. The body SHALL contain project, component and vulnerability UUIDs and only the fields that change (`analysisState`, `analysisJustification`, `analysisResponse`, `analysisDetails`, `comment`, `isSuppressed`). A PUT MUST NOT be repeated.

#### Scenario: Planted write elsewhere
- **WHEN** a file outside `DTrackWriter.cs` sends a PUT, POST, PATCH or DELETE
- **THEN** `WriteGuardTests` fails and names the file

### Requirement: Analysis rules before sending
The server SHALL check values against the allowed states, justifications and responses before anything is sent. A justification MUST only be allowed when the resulting state is NOT_AFFECTED. Setting NOT_AFFECTED or FALSE_POSITIVE MUST require `details`. A call without any value to change MUST fail.

#### Scenario: Justification with another state
- **WHEN** `justification` "CODE_NOT_REACHABLE" is given with `state` "EXPLOITABLE"
- **THEN** the error says "A justification is only allowed with state NOT_AFFECTED (state would be EXPLOITABLE)."

#### Scenario: NOT_AFFECTED without details
- **WHEN** `state` "NOT_AFFECTED" is given without `details`
- **THEN** the error says "State NOT_AFFECTED needs “details” – say why, so the decision can be followed later."

### Requirement: Dry run and preview
A dry run SHALL change nothing and return `previewId` ("p-" plus 8 hex digits), `validUntil`, `count`, the changes per target, the skipped targets with reason, the effective `mode` and the next call. `dtrack_set_analysis` MUST default to a dry run for more than one finding and refuse a direct write of more than one; `dtrack_copy_analysis` MUST default to a dry run.

#### Scenario: Several findings without dry run
- **WHEN** `dtrack_set_analysis` is called with three findings and `dryRun` false
- **THEN** the error says "3 findings would change – run with dryRun=true first, show the preview to the user, then execute it with previewId."

### Requirement: Executing a preview
Executing a preview SHALL take `previewId` and nothing else, at most once, within `PreviewMinutes` (default 15), with the tool and on the connection that made it.

#### Scenario: Preview executed twice
- **WHEN** a preview was executed and the same `previewId` is sent again
- **THEN** the error says "Preview <id> unknown or expired – make a new dry run."

#### Scenario: Extra parameters with previewId
- **WHEN** `previewId` is given together with `state`
- **THEN** the error says "With “previewId” give nothing else (got “state”) – the preview fixes findings and values. For a different selection make a new dry run."

### Requirement: Never overwrite silently
Each target SHALL carry the stamp from `dtrack_get_analysis` (per finding in `findings[].stamp`) or from the dry run. Right before writing, the analysis MUST be read again; a target whose stamp differs MUST be skipped with "changed since read" and reported. A target whose values would not change SHALL be skipped with "no change".

#### Scenario: Changed between dry run and execute
- **WHEN** someone changes the analysis in Dependency-Track after the dry run
- **THEN** executing the preview skips that finding with reason "changed since read" and writes the others

#### Scenario: Stale stamp on a single finding
- **WHEN** `dtrack_set_analysis` is called for one finding with an outdated `stamp`
- **THEN** nothing is written and the finding is reported as skipped "changed since read"

### Requirement: Copy targets and skip reasons
`dtrack_copy_analysis` SHALL take `vulnerability`, `source` (a leaf), optional `component`, and either `targets` (leaves) or `node` (all leaves under it, the source left out), and look the vulnerability up in each target under its aliases too. The source MUST have an analysis other than NOT_SET.

#### Scenario: Copy to a node
- **WHEN** NOT_AFFECTED is copied from "Alpha 3.2" to node "Alpha" and "Alpha 3.1" is already EXPLOITABLE
- **THEN** the open targets are written and "Alpha 3.1" is skipped with "already assessed"

#### Scenario: Overwrite
- **WHEN** the same copy runs with `overwrite` true
- **THEN** "Alpha 3.1" is written as well

#### Scenario: Neither targets nor node
- **WHEN** neither `targets` nor `node` is given
- **THEN** the error says "Give “targets” (leaves) or “node” (all leaves under it)."

### Requirement: Copy skip reasons
A copy target SHALL be skipped with "already assessed" (state other than NOT_SET or IN_TRIAGE and `overwrite` not set), "component differs" (another component version and `allowComponentChange` not set), "not present" (vulnerability not in that release), "blocked" (Triage write Blocked there) or "no change".

#### Scenario: Other component version
- **WHEN** the target release has the component in another version and `allowComponentChange` is not set
- **THEN** the target is skipped with "component differs"

### Requirement: Attribution comment
Because the API key is shared, every change SHALL add the line "Set by <Windows user> via <client> (DTrack MCP) · <yyyy-MM-dd HH:mm>" (local time) to the comment, after the AI's comment, while the connection's `AuditComment` is on (default). A copy SHALL use the comment "Copied from <source label> via MCP".

#### Scenario: Audit comment switched off
- **WHEN** `AuditComment` is off for the connection
- **THEN** the comment is sent without the attribution line

### Requirement: Limit per job
A job MUST NOT change more findings than `MaxWriteFindings` (default 100, set in the Manager as "Max findings per job"); a larger request MUST fail before anything is written.

#### Scenario: Too many findings
- **WHEN** a copy would change 120 findings with the limit 100
- **THEN** the error says "120 findings would change – more than the limit of 100 per job (set in DTrack MCP Manager). Narrow the request."

### Requirement: Approval and job record
In mode Ask, executing SHALL ask once for all targets with the write details and the number of findings changed since the dry run; Deny MUST write nothing. Each execution SHALL return done, skipped and failed per finding with reasons and a job ID, and store `jobs\<jobId>.json` with metadata and finding keys only – never comment or details text – kept 30 days.

#### Scenario: Ask denied
- **WHEN** the user denies the write approval
- **THEN** nothing is written and the call returns "Denied by the user."

#### Scenario: Executed job
- **WHEN** a preview with three findings is executed and one was changed since
- **THEN** the summary reads "<phrase>: 2 done, 1 skipped, 0 failed (job <jobId>)." and the job file holds no comment text
