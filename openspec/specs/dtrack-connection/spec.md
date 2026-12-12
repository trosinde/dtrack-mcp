# dtrack-connection Specification

## Purpose
Defines how connections to Dependency-Track 5.x are configured, stored and tested: address, API key protection, version detection, paging, HTTP behaviour, key rights and key expiry.

## Requirements

### Requirement: Connections without secrets
Connections SHALL be stored in `connections.json` under the data root (`%LOCALAPPDATA%\DTrackMcpData\`, overridable with `DTRACKMCP_DATA`) – never an API key. Names MUST consist of letters, digits, "-" and "_" and be unique case-insensitively. At most one connection SHALL be default; a single connection is the implicit default. Writes MUST be atomic under a named mutex; readers MUST re-read a changed file.

#### Scenario: Duplicate name
- **WHEN** a second connection named "prod" is saved while "PROD" exists
- **THEN** saving fails with "A connection named “prod” already exists."

#### Scenario: Second default
- **WHEN** a connection is saved as default while another is default
- **THEN** only the new connection is default afterwards

### Requirement: HTTPS unless HTTP is confirmed
A connection URL MUST be an absolute http or https URL. Plain HTTP SHALL only be accepted when it was confirmed explicitly for that connection (`--allow-http`, or the tick in the Manager).

#### Scenario: Plain HTTP without confirmation
- **WHEN** a connection with `http://dtrack.example.local` is saved without confirmation
- **THEN** saving fails with "Plain HTTP sends the API key unencrypted – confirm it explicitly for this connection (--allow-http)."

### Requirement: API key protection
API keys SHALL be stored DPAPI-encrypted (CurrentUser, app entropy) in `secrets\<connection-id>.bin`. Where DPAPI does not exist nothing is stored and the key MUST come from `DTRACKMCP_KEY_<CONNECTION>`; on Windows the variable is a fallback when no readable key is stored. Removing a connection MUST delete its key file. Keys MUST be masked by `SecretScrubber` (`odt_…` keys, `X-Api-Key`, `Authorization`, `Basic`, `Bearer` values) in every message.

#### Scenario: Key never in connections.json
- **WHEN** a connection is saved with an API key
- **THEN** `connections.json` does not contain the key and the key file is not plain text

#### Scenario: Missing key
- **WHEN** a tool runs for a connection without a stored key and without environment variable
- **THEN** the error says "API key for connection <name> missing or not readable – set it in DTrack MCP Manager (or: dtrack-mcp connection set-key <name>)"

### Requirement: Connection CLI
`dtrack-mcp connection` SHALL offer `list`, `add <name> <url> [--default] [--allow-http] [--expires yyyy-mm-dd]`, `set-key <name>`, `test <name>`, `hide <name> <project>`, `unhide <name> <project>`, `write <name> <project> allowed|ask|blocked` and `remove <name>`. `add` and `set-key` SHALL read the key from stdin; an unknown verb MUST print the usage.

#### Scenario: Hide a product
- **WHEN** `dtrack-mcp connection hide PROD "Atlas / Alpha"` runs after a test
- **THEN** it prints "Atlas / Alpha and everything below it is now not visible on PROD."

#### Scenario: Unknown verb
- **WHEN** `dtrack-mcp connection frobnicate` runs
- **THEN** the usage starting with "Usage:  dtrack-mcp connection list" is printed to stderr

### Requirement: Version detection and 4.x refusal
The server SHALL read `GET /api/version` on the first use of a connection per process and in the connection test, store the version in `connections.json` and refuse a major version below 5. An answer that does not look like Dependency-Track MUST be reported as a wrong base URL.

#### Scenario: Dependency-Track 4.x
- **WHEN** a connection answers version 4.12.0
- **THEN** every tool and the connection test report "Dependency-Track 4.12.0 is not supported – the server needs Dependency-Track 5.x or newer."

#### Scenario: Frontend URL given
- **WHEN** `/api/version` does not answer like Dependency-Track
- **THEN** the error says "<name>: /api/version did not answer like Dependency-Track – is the URL the base URL of the API server (not the frontend)?"

### Requirement: Paging to the end and size cap
Every list call SHALL page to the end: v1 with `pageNumber` and `pageSize` until `X-Total-Count` is reached or a page comes back empty, v2 with `limit` and `page_token` until no `next_page_token` comes back. More than `MaxListItems` (default 20 000) items MUST fail instead of cutting silently.

#### Scenario: Server caps the page size
- **WHEN** Dependency-Track returns fewer items per page than requested while `X-Total-Count` is higher
- **THEN** the client keeps paging until all items are read

#### Scenario: Runaway list
- **WHEN** a list exceeds `MaxListItems`
- **THEN** the call fails with "<path> returned more than <n> items on <name> – narrow the request (a node, a project) or raise MaxListItems in config.json."

### Requirement: HTTP behaviour
Every request SHALL carry the header `X-Api-Key`. The client SHALL limit parallel requests (`MaxParallelRequests`, default 4), apply a timeout per request (`TimeoutSeconds`, default 30) and retry exactly once on 429 or 503. A timeout MUST NOT be retried. An answer with `X-API-Deprecated: true` SHALL write a warning to stderr and store the path as `LastDeprecation` on the connection.

#### Scenario: Rate limited once
- **WHEN** the first answer is 429 and the second succeeds
- **THEN** the call returns the second answer

#### Scenario: Deprecated endpoint
- **WHEN** an answer carries `X-API-Deprecated: true`
- **THEN** stderr gets "Warning: Dependency-Track (<name>) reports <path> as deprecated." and the call still answers

### Requirement: Key rights and expiry
The connection test SHALL read the key's permissions (`GET /api/v1/user/self/permissions` for service-account keys from 5.2, otherwise `GET /api/v1/team/self`) and store them with the check time. A successful test MUST clear the last authentication failure; a 401 MUST record it. The coarse `VULNERABILITY_ANALYSIS` SHALL count as `VULNERABILITY_ANALYSIS_UPDATE`.

#### Scenario: Team key
- **WHEN** the key is a team key on 5.2
- **THEN** `/api/v1/user/self/permissions` answers 401, the test falls back to `/api/v1/team/self` and stores the team's permissions

### Requirement: Key status traffic light
The key status SHALL be red when the key is expired, rejected (401) or unreadable, yellow within `ReminderDays` (default 7) before expiry, and green otherwise; a key without expiry MUST show "no expiry".

#### Scenario: Expired key
- **WHEN** the key's expiry date has passed
- **THEN** the status is red with "expired"

#### Scenario: Expiry within the reminder days
- **WHEN** the key expires in 5 days and `ReminderDays` is 7
- **THEN** the status is yellow with "Replace API key"
