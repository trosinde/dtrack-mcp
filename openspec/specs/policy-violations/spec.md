# policy-violations Specification

## Purpose
Gives AI clients read access to the policy violations of projects in Dependency-Track.

## Requirements

### Requirement: Policy violations read only
`dtrack_get_policy_violations` SHALL take `project` (leaf or node) and return the policy violations of the leaf or of all leaves under the node with component, policy, condition, type, level, existing analysis state, suppressed flag and date, sorted FAIL, WARN, INFO. It SHALL filter by `type` (LICENSE, SECURITY, OPERATIONAL), `level` (INFO, WARN, FAIL) and `includeSuppressed` (default false) and page with `page`. The server MUST NOT set an analysis of a violation.

#### Scenario: Violations of a leaf
- **WHEN** `dtrack_get_policy_violations` is called for "Alpha 3.2"
- **THEN** the summary reads "<path>: <n> violations (<k> FAIL, …)." with the violations listed FAIL first

#### Scenario: Key without the right
- **WHEN** the key lacks `VIEW_POLICY_VIOLATION`
- **THEN** the tool is refused and the answer names the missing right
