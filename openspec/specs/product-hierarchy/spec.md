# product-hierarchy Specification

## Purpose
Defines how Dependency-Track projects form a tree of products and releases, how paths and project references are resolved, and how a rescanned tree is applied.

## Requirements

### Requirement: Tree from parent references
The server SHALL build the product tree of a connection from all projects the API key can see (active and inactive), using each project's parent reference. Nodes are projects with children; leaves are projects without children and hold the SBOM and the findings. Cycles in parent references MUST NOT hang the build.

#### Scenario: Family, product, releases
- **WHEN** the key sees "Atlas", "Alpha" (parent "Atlas") and "Alpha 3.1", "Alpha 3.2" (parent "Alpha")
- **THEN** "Atlas" and "Alpha" are nodes and "Alpha 3.1" and "Alpha 3.2" are leaves under "Alpha"

#### Scenario: Cyclic parents
- **WHEN** two projects name each other as parent
- **THEN** the tree is built and both projects appear as roots

### Requirement: Placeholders for invisible parents
A parent the key cannot see SHALL become a placeholder with the parent's name when Dependency-Track reports it, otherwise "(not visible)", so every path stays complete. A placeholder MUST have no rights of its own and is never a leaf.

#### Scenario: Portfolio access control hides the family
- **WHEN** the key sees "Alpha 3.2" but not its parent "Alpha"
- **THEN** "Alpha" appears as placeholder and the path of the leaf is still "… / Alpha / Alpha 3.2"

### Requirement: Paths in every result
Every result that names a project SHALL carry its path: the labels from the root to the project joined with " / ", where a label is "name version" or the name alone, e.g. "Atlas / Alpha / Alpha 3.2".

#### Scenario: Findings of a leaf
- **WHEN** findings of "Alpha 3.2" are read
- **THEN** the answer names the path "Atlas / Alpha / Alpha 3.2"

### Requirement: Project references
Tools SHALL accept a project as UUID, as path (a trailing part is enough, each part matching label or name), as "name version" or as name, case-insensitively. An ambiguous reference MUST fail with the candidates' paths; when the matches are a node and projects below it, the node is meant. An unknown reference MUST name similar projects or point to `dtrack_get_hierarchy`.

#### Scenario: Ambiguous name
- **WHEN** "Alpha" matches two unrelated projects
- **THEN** the error says "“Alpha” is ambiguous on <connection>: <path> (<uuid>); … Give the path or the UUID."

#### Scenario: Unknown project
- **WHEN** "Alpha 9.9" does not exist but "Alpha 3.2" does
- **THEN** the error says "No project “Alpha 9.9” on <connection>." and lists similar ones

### Requirement: Versions newest first
Versions of a product (projects with the same name) SHALL be ordered newest first with a numeric comparison ("3.10" after "3.9"; a pre-release such as "1.2-rc1" before "1.2").

#### Scenario: Numeric order
- **WHEN** a product has versions 3.9, 3.10 and 3.2
- **THEN** they are listed 3.10, 3.9, 3.2

### Requirement: Applied tree and rescan
The tree applied in the Manager or by `dtrack-mcp connection test` SHALL be saved in `hierarchy\<connection-id>.json` without placeholders. Permission paths MUST come from the applied tree when the project is in it, otherwise from the live parent chain, so a moved project keeps its applied path until the next "Apply" and a new project inherits its parent's settings at once. A rescan SHALL report new, moved and removed projects against the applied tree.

#### Scenario: Moved project before Apply
- **WHEN** a leaf is moved to another node in Dependency-Track and the tree is not applied again
- **THEN** its permissions still follow the old node

#### Scenario: Rescan diff
- **WHEN** a rescan finds a new leaf, a moved leaf and a removed leaf
- **THEN** the changes are listed as New, Moved (old and new path) and Removed
