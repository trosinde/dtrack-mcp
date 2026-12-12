# Proposal

## Why

Use case 3 of the concept: the AI sets the analysis of findings and copies a decision to the other releases of a
product – but an analysis must never be overwritten silently, Dependency-Track cannot tell who decided (the key is
shared), and writing must stay off until the user switches it on per product.

## What Changes

- `dtrack_set_analysis`: one or more findings, same new values, dry run with `previewId`, per-finding `stamp`.
- `dtrack_copy_analysis`: copy the analysis of a vulnerability from a source release to named leaves or all leaves under a node, aliases included, with `overwrite` and `allowComponentChange`.
- Rules checked before sending: justification only with NOT_AFFECTED; NOT_AFFECTED and FALSE_POSITIVE need details.
- Attribution comment "Set by <user> via <client> (DTrack MCP) · <yyyy-MM-dd HH:mm>" (switchable per connection with `AuditComment`), "Copied from <source> via MCP" for copies.
- Previews (in memory, 15 minutes, executed once), write jobs under `jobs\` (30 days), limit per job (`MaxWriteFindings`, default 100).
- `DTrackWriter` as the only code that sends `PUT /api/v1/analysis`, guarded by `WriteGuardTests`.

## Capabilities

### New Capabilities
- `triage-write`: setting and copying analyses with dry run, overwrite protection, skip reasons, attribution, limits, job records and the write guard.

### Modified Capabilities
- none

## Impact

- New code: `src/DTrackMcp.Core/Tools/TriageWriteTools.cs`, `src/DTrackMcp.Core/Writes/*`, `src/DTrackMcp.Core/DTrack/DTrackWriter.cs`.
- Uses the approval flow (write approvals) and the audit log (step, preview ID, job ID, counts).
