# findings-read Specification

## Purpose
Gives AI clients read access to the product hierarchy, project versions and findings, including the difference between two releases, in compact and paged answers.

## Requirements

### Requirement: Hierarchy tool
`dtrack_get_hierarchy` SHALL return the product tree the key can see, optionally from `node`, limited to `depth` levels, filtered by `name` (parents kept for the path), `tag` (leaves) and `activeOnly` (default false). Per leaf it MUST show label, UUID, active, latest flag, last SBOM import and findings per severity; placeholders MUST be marked `placeholder`. Hidden projects and leaves refused by permissions MUST be left out, the latter counted in the notes.

#### Scenario: Whole tree
- **WHEN** `dtrack_get_hierarchy` is called without parameters
- **THEN** the summary reads "<n> leaves under <m> roots on <connection>." and every leaf carries its findings per severity

### Requirement: Project versions
`dtrack_get_project_versions` SHALL take `project` (product name, node path or UUID) and list all versions of that product, or all leaves under the node, newest first, with path, version, UUID, active, latest flag, last SBOM import and findings per severity.

#### Scenario: Product name
- **WHEN** `dtrack_get_project_versions` is called with `project` "Alpha"
- **THEN** the summary reads "Alpha: <n> versions (<k> active), newest first."

### Requirement: Findings of a leaf or a node
`dtrack_get_findings` SHALL take `project` (leaf or node) and return the findings of the leaf or of all leaves under the node, sorted by severity, then EPSS, then vulnerability ID. It SHALL filter by `severity`, by `state` (several allowed; "open" means NOT_SET and IN_TRIAGE) and by `includeSuppressed` (default false).

#### Scenario: Open findings only
- **WHEN** `dtrack_get_findings` is called with `state` ["open"]
- **THEN** only findings with state NOT_SET or IN_TRIAGE are returned

#### Scenario: Unknown state
- **WHEN** `state` contains "FIXED"
- **THEN** the error says "Unknown state “FIXED”. Allowed: open, NOT_SET, IN_TRIAGE, EXPLOITABLE, FALSE_POSITIVE, NOT_AFFECTED, RESOLVED."

### Requirement: Compact finding rows
By default a finding row MUST carry only key, vulnerability, component, severity and state (plus path when several leaves are covered). `fields` SHALL add title, cvss, epss, kev, cwes, aliases, details, suppressed, purl or uuids; an unknown field MUST fail.

#### Scenario: Extra fields
- **WHEN** `fields` is ["epss", "purl"]
- **THEN** each row also carries the EPSS score and the component's purl

#### Scenario: Unknown field
- **WHEN** `fields` is ["exploit"]
- **THEN** the error says "Unknown field(s) exploit. Allowed: title, cvss, epss, kev, cwes, aliases, details, suppressed, purl, uuids."

### Requirement: Answer paging
Findings answers SHALL be paged with `page` at `FindingsPageSize` (default 200) entries and carry `total`, `page` and `nextPage`. A page beyond the last MUST fail. Dependency-Track itself MUST always be read to the end.

#### Scenario: Second page
- **WHEN** a node has 450 findings and `page` 2 is asked
- **THEN** findings 201 to 400 are returned with `nextPage` 3

#### Scenario: Page too far
- **WHEN** `page` 5 is asked and there are 3 pages
- **THEN** the error says "Page 5 does not exist – there are 3 pages."

### Requirement: Diff between releases
`dtrack_diff_findings` SHALL take two leaves `from` and `to` and return new, gone and unchanged findings, matching on vulnerability and component (any component version). For unchanged findings it MUST show state and suppression on both sides and `sameAnalysis`. `includeSuppressed` defaults to true. A node or the same project twice MUST be refused.

#### Scenario: Release 3.1 to 3.2
- **WHEN** `dtrack_diff_findings` is called with `from` "Alpha 3.1" and `to` "Alpha 3.2"
- **THEN** the summary reads "<from path> → <to path>: <a> new, <b> gone, <c> unchanged (<d> with a different analysis)."

#### Scenario: Node given
- **WHEN** `from` names a node
- **THEN** the error says "<path> is a node, not a single release. Leaves below it: …"
