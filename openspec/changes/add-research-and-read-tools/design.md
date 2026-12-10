# Design

## Decisions

**Leaves from a reference.** `Targets.LeavesAsync` resolves one reference (UUID, path, "name version", name) and
expands a node to all leaves below it. `MaxLeavesPerCall` (default 500) caps a call; the permission check runs per
leaf, refused leaves drop out and are named in `notes`.

**Aliases.** `VulnLookup` tries the likely sources for an ID (or "SOURCE:ID") and adds the aliases the instance
knows (GSD left out). The findings search matches only a finding's own ID, so it runs once per ID and the results
are merged by finding key.

**Paging for the AI.** Dependency-Track is always paged to the end; the answer itself is paged with `page` at
`FindingsPageSize` (default 200) findings or violations, with `total` and `nextPage`.

**Compact answers.** Each answer is one summary line plus compact JSON without empty fields; findings carry only
key, vulnerability, component, severity and state unless `fields` asks for more.

**Stamp.** `dtrack_get_analysis` returns a short hash over state, justification, response, details, suppression and
the comment trail; the write tools use it as overwrite protection.

## Risks

- `dtrack_find_affected` costs one findings query per affected leaf and ID; accepted for correctness.
