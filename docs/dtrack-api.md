# Dependency-Track 5.x API – what the server uses

Checked against the source of Dependency-Track 5.2.3 (`apiserver/.../resources/v1`, `api/src/main/openapi` for v2)
and the docs (`reference/api/v5-breaking-changes`, `reference/permissions`, `concepts/access-control`).
Re-check against the OpenAPI of the own instance (`/api/openapi.json`, `/api/v2/openapi.yaml`) when something fails.

## General

| Topic | Fact |
|---|---|
| Auth | Header `X-Api-Key: <key>` (team keys and service-account keys, 5.2+). 401 = missing/invalid/expired key; 403 = missing permission or project denied by portfolio access control (PAC). |
| Version | `GET /api/version` (no `v1`, no auth): `{application, version, timestamp, uuid, framework{…}}`. |
| Deprecation | Header `X-API-Deprecated: true` on every deprecated endpoint. No `Deprecation`/`Sunset` headers. |
| v1 paging | `pageNumber` (1-based) **and** `pageSize` – always both, `pageNumber` alone is ignored. Default 100. Total in `X-Total-Count`; findings also `X-Total-Count-Type: EXACT|AT_LEAST`. |
| v2 paging | `limit` (1–1000, default 100) + opaque `page_token`; answer `{items, next_page_token?, total{count,type}}`; last page has no `next_page_token`. |
| v2 errors | `application/problem+json` (RFC 9457). |
| v2 coverage in 5.2 | Only components, project components, service accounts, KEV assertions and admin endpoints. Projects, findings, vulnerabilities, analyses and violations are v1. `GET /api/v2/projects` exists only from 5.3. |

## Endpoints

| Use | Call | Permission | Notes |
|---|---|---|---|
| Project list (hierarchy) | `GET /api/v1/project` | VIEW_PORTFOLIO | paged; items `uuid, group, name, version, classifier, isLatest, active, inactiveSince, lastBomImport, tags[{name}], metrics{critical,high,medium,low,unassigned,…}, parent{uuid,name,version}, hasChildren`; no `children` in v5; `excludeInactive` |
| Children of a node | `GET /api/v1/project/{uuid}/children` | VIEW_PORTFOLIO | paged |
| One project | `GET /api/v1/project/{uuid}` | VIEW_PORTFOLIO | `parent` null when the caller cannot see it; 403 under PAC |
| Findings of a leaf | `GET /api/v1/finding/project/{uuid}` | VIEW_VULNERABILITY | `suppressed` (default false), `searchText` (component name/group/vulnId), paged (now applied in v5). Item: `component{uuid,name,group,version,purl,project}`, `vulnerability{uuid,source,vulnId,title,severity,cvssV3BaseScore,cvssV4Score,epssScore,epssPercentile,isKev,cwes[{cweId,name}],aliases[{cveId,ghsaId,…}]}`, `analysis{state,isSuppressed,detail}` (no justification/response), `matrix "project:component:vuln"` |
| Vulnerability | `GET /api/v1/vulnerability/source/{source}/vuln/{vulnId}` | VIEW_PORTFOLIO | 404 unknown. `description, detail, recommendation, references` (markdown), `published, updated`, `cvssV3BaseScore/Vector, cvssV4Score/Vector, severity, epssScore, epssPercentile, isKev, cwes, aliases[{cveId, ghsaId, osvId, snykId, sonatypeId, vulnDbId, gsdId, internalId}]` |
| Affected projects | `GET /api/v1/vulnerability/source/{source}/vuln/{vulnId}/projects` | VIEW_PORTFOLIO | paged, `excludeInactive`; items `uuid, name, version, active, dependencyGraphAvailable, affectedComponentUuids[]`; unknown vulnerability → `200 []` |
| Components | `GET /api/v2/components` | VIEW_PORTFOLIO | `name_contains, group_contains, version_contains, purl_prefix`; items carry `project{uuid,name,version}`; no exact filter → filter exactly in the client. `GET /api/v1/component/identity` is deprecated. |
| Analysis | `GET /api/v1/analysis?component=&vulnerability=` | VIEW_VULNERABILITY | internal UUIDs; 404 "No analysis exists."; `analysisState, analysisJustification, analysisResponse, analysisDetails, analysisComments[{timestamp,comment,commenter}], isSuppressed` |
| Set analysis | `PUT /api/v1/analysis` | VULNERABILITY_ANALYSIS or VULNERABILITY_ANALYSIS_UPDATE | body `project, component, vulnerability, analysisState, analysisJustification, analysisResponse, analysisDetails, comment, isSuppressed` (no `suppressed` alias) |
| Policy violations | `GET /api/v1/violation/project/{uuid}` | VIEW_POLICY_VIOLATION | only filter `suppressed`, paged; item `uuid, type (LICENSE|SECURITY|OPERATIONAL), timestamp, text, component, policyCondition{…, policy{name, violationState}}, analysis{analysisState,isSuppressed}` |
| Own permissions (service-account key) | `GET /api/v1/user/self/permissions` | – | array of names; 401 for a team key |
| Own permissions (team key) | `GET /api/v1/team/self` | – | `{uuid, name, permissions[{name}]}` |
| Key expiry | `GET /api/v2/service-accounts/{name}/api-keys` | ACCESS_MANAGEMENT(_READ) | `expires_at` (epoch ms); not readable for a normal reader → entered in the Manager |

## Enums

- Analysis state: `NOT_SET, IN_TRIAGE, EXPLOITABLE, FALSE_POSITIVE, NOT_AFFECTED, RESOLVED`
- Justification: `CODE_NOT_PRESENT, CODE_NOT_REACHABLE, REQUIRES_CONFIGURATION, REQUIRES_DEPENDENCY, REQUIRES_ENVIRONMENT, PROTECTED_BY_COMPILER, PROTECTED_AT_RUNTIME, PROTECTED_AT_PERIMETER, PROTECTED_BY_MITIGATING_CONTROL, NOT_SET`
- Response: `CAN_NOT_FIX, WILL_NOT_FIX, UPDATE, ROLLBACK, WORKAROUND_AVAILABLE, NOT_SET`
- Vulnerability sources: `NVD, GITHUB, OSV, SNYK, OSSINDEX, VULNDB, INTERNAL` (CVE-… → NVD, GHSA-… → GITHUB)

## Open

- Date fields of v1 objects (Project, analysis comments, violations) are probably epoch milliseconds; the client accepts both numbers and ISO-8601.
