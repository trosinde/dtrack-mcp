# audit-log Specification

## Purpose
Records every tool call with metadata only, so the user can see later what an AI client did, without keys, comment or details texts on disk.

## Requirements

### Requirement: One record per call, metadata only
Every tool call SHALL be appended as one JSON line to `logs\audit-YYYYMMDD.jsonl` (local day) with time, client, tool, connection, project paths, duration, outcome (Ok, Error, Denied, Pending, Blocked), result text and finding count; write calls add step, preview ID, job ID and done/skipped/failed counts. Records MUST NOT contain API keys, comment or details texts; vulnerability IDs are allowed. Concurrent servers MUST append safely.

#### Scenario: Read call
- **WHEN** `dtrack_get_findings` succeeds for "Alpha 3.2"
- **THEN** the record holds client, tool, connection, path, finding count and result "OK", and no API key

#### Scenario: Waiting for approval
- **WHEN** a call waits for approval
- **THEN** a record with outcome Pending and result "waiting for approval" is written, and the final record carries the same request ID

#### Scenario: Log not writable
- **WHEN** the log file cannot be written
- **THEN** the call still answers and stderr gets "Log not writable: …"

### Requirement: Retention
Day files older than 30 days SHALL be deleted when a server starts.

#### Scenario: Old day file
- **WHEN** a server starts and a day file is 31 days old
- **THEN** that file is deleted

### Requirement: CSV export
The log SHALL be exportable as CSV (semicolon, UTF-8 with BOM) with the columns "Time;Client;Tool;Connection;Project;Findings;Duration (s);Result". Values starting with "=", "+", "-" or "@" MUST be neutralised against spreadsheet formulas.

#### Scenario: Export the filtered rows
- **WHEN** the user exports the Activity log with a filter set
- **THEN** only the filtered rows are written to the CSV file
