# triage-read Specification

## Purpose
Gives AI clients read access to the assessment of a finding with its comment history and to assessments of the same vulnerability in other versions.

## Requirements

### Requirement: Analysis with comment history and stamp
`dtrack_get_analysis` SHALL take `project` (a leaf), `vulnerability` (ID or finding key) and optional `component` (name, group:name, purl or UUID), and return per affected component state, justification, response, details, suppressed, the complete comment history with time and author, and `stamp`. The stamp MUST change whenever state, justification, response, details, suppression or the comment trail change. A vulnerability that is not a finding of the leaf MUST fail.

#### Scenario: Read before writing
- **WHEN** `dtrack_get_analysis` is called for "Alpha 3.2" and "CVE-2024-1234"
- **THEN** the answer lists the analysis with its comments and a `stamp` to pass to `dtrack_set_analysis`

#### Scenario: Not a finding
- **WHEN** the vulnerability does not occur in the leaf
- **THEN** the error says "<vulnerability> is not a finding of this project (suppressed findings included). See dtrack_get_findings."

### Requirement: Related analyses across versions
`dtrack_find_related_analyses` SHALL take `vulnerability` and `project` (product name, node path or UUID) and list for every version of the product, or every leaf under the node, whether the vulnerability is present (aliases included) and per component the current analysis with its stamp and comment count.

#### Scenario: Before a copy
- **WHEN** `dtrack_find_related_analyses` is called with "CVE-2024-1234" and "Alpha"
- **THEN** the summary reads "CVE-2024-1234 in Alpha: present in <n> of <m> versions, <k> assessed."
