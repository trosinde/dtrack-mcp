# approval-flow Specification

## Purpose
Lets the user decide on tool calls in mode Ask: the named pipe between the server instances and DTrack MCP Manager, approval requests with timeout, the content of write approvals, and stopping, resuming and restarting servers.

## Requirements

### Requirement: Manager pipe
Each server process SHALL connect to DTrack MCP Manager over the named pipe "DTrackMcp-<SID>" (overridable with `DTRACKMCP_PIPE`) with `PipeOptions.CurrentUserOnly`; no network port is opened. The server SHALL register itself (client, process ID, version, start), send a heartbeat per call and reconnect when the Manager starts later. Messages are length-prefixed JSON of at most 1 MiB.

#### Scenario: Manager starts after the server
- **WHEN** the Manager starts while a server is already running
- **THEN** the server registers with it and shows up as an active session

### Requirement: Ask asks once per call
When a call touches projects in mode Ask, the server SHALL send one approval request for the whole call with client, tool, connection, the projects' paths, a title such as "<client> wants to run <tool> in <paths>" and, for a single project, its UUID chain so the Manager can explain which level asks. Allowed projects run without asking.

#### Scenario: Approved
- **WHEN** the user clicks Allow
- **THEN** the call runs and the request named the project's path

#### Scenario: Denied
- **WHEN** the user clicks Deny
- **THEN** the call returns the error "Denied by the user." and is audited as denied

### Requirement: Timeout and missing Manager
An unanswered request MUST be denied after 2 minutes with "No answer – denied (after 2 min)." and withdrawn from the Manager. When the Manager is not running the call MUST be denied at once with "DTrack MCP Manager not running – approval not possible. Start the Manager or set the tool to “Allowed” under “Tools & permissions”."

#### Scenario: Manager not running
- **WHEN** a tool in mode Ask is called and no Manager answers within 2 seconds
- **THEN** the call is denied at once and audited "denied – Manager not running"

### Requirement: Stop, resume, restart, exit
The Manager SHALL be able to pause and resume all server processes, ask them to reload configuration and to exit before an update. A paused server MUST refuse every call with "Paused by the user – resume in DTrack MCP Manager." A reload SHALL clear the sessions (the version is detected again) and re-check the tool list.

#### Scenario: Paused
- **WHEN** the user clicks "Stop" in the Manager and a client calls a tool
- **THEN** the call is refused and audited as blocked with result "paused"

### Requirement: Write approvals carry the write
For `dtrack_set_analysis` and `dtrack_copy_analysis` the request SHALL carry what will be written: phrase, count, skipped count, preview ID and time, findings changed since the dry run, comment, details, source, new values and up to 50 targets with state before and after or the skip reason. Comment and details text MUST travel only over the pipe and never be logged or stored.

#### Scenario: Copy approval
- **WHEN** a copy job in mode Ask is executed
- **THEN** the approval names the source release, the targets to write and the skipped targets with their reasons
