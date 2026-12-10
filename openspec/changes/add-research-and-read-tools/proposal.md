# Proposal

## Why

Use cases 1 and 2 of the concept and the reading half of use case 3: an AI agent has to find which products and
releases contain a vulnerability, list what is open in a release or under a node, compare releases, read policy
violations and read the current analysis (with a stamp for the later write) – always with paths and without
silently missing projects.

## What Changes

- Search tools `dtrack_get_vulnerability`, `dtrack_find_affected` (aliases, `activeOnly`) and `dtrack_find_component` (exact name/group or purl).
- Findings tools `dtrack_get_hierarchy`, `dtrack_get_project_versions`, `dtrack_get_findings` (filters, `fields`, paging) and `dtrack_diff_findings`.
- Policy tool `dtrack_get_policy_violations` (read only).
- Triage read tools `dtrack_get_analysis` (comment history, `stamp`) and `dtrack_find_related_analyses`.
- Shared resolution of project references to leaves, permission filtering per project and alias lookup.

## Capabilities

### New Capabilities
- `vulnerability-search`: vulnerability details, affected projects across aliases, component search.
- `findings-read`: hierarchy, versions, findings with filters and paging, diff between releases.
- `policy-violations`: policy violations of a leaf or node.
- `triage-read`: analysis with comment history and stamp, related analyses across versions.

### Modified Capabilities
- none

## Impact

- New code: `src/DTrackMcp.Core/Tools/{SearchTools,FindingTools,PolicyTools,TriageReadTools,Targets,VulnLookup}.cs`.
- GET endpoints only; no new dependencies.
