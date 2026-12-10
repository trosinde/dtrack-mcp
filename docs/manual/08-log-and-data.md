# Log and data

## Activity log

Every tool call of an AI assistant is logged – successful, failed, denied, blocked and waiting ones. So you can see at any time what an assistant did with your access to Dependency-Track. The page **Activity log** in DTrack MCP Manager shows the entries of the last 30 days.

![Page Activity log with tool calls of Claude Code and Claude Desktop on PROD and TEST: results OK, a timeout, denied by the user and blocked for a hidden release](images/log.png)

### Columns

| Column | Content |
|---|---|
| “Time” | Time of the call |
| “Client” | Name of the assistant, e.g. “Claude Code”, “Claude Desktop” |
| “Tool” | Name of the tool, e.g. `dtrack_get_findings` |
| “Connection · project” | Connection and path of the project (“–” for tools without one) |
| “Findings” | Number of findings in the answer or the write |
| “Duration” | Duration of the call |
| “Result” | “OK”, an error with a short text (e.g. “Dependency-Track did not answer within 30 s”), waiting, “Denied by the user.” or a block such as “no access – Lab Secret 1.0 is marked not visible” |

At the top you filter by period (“Today”, “7 days”, “30 days”), client (“All clients”), connection (“All connections”) and result (“All results”, “Errors”, “Denied / blocked”, “Waiting”, “Write jobs and previews”). A waiting call opens its approval window. The page states: “Every tool call, kept 30 days. No API keys, no comment or details texts.”

### Write jobs

![Activity log filtered to write jobs and previews: the job of dtrack_copy_analysis with the preview, the approval and the result per finding – one done, one skipped](images/log-job.png)

Selecting a write job shows who ran it via which client, the preview, the approval and the result per finding (done, skipped, failed, with the reason and the state before → after).

### Export

**Export** saves the filtered entries as a CSV file in a place of your choice (suggestion `dtrack-mcp-log-<YYYYMMDD>.csv`). The file has the columns `Time;Client;Tool;Connection;Project;Findings;Duration (s);Result`, is UTF-8 encoded and separated by semicolons. The Manager then reports e.g. “42 entries exported:” with the path. **Open folder** opens the log folder.

### What is logged – and what is not

The log contains **metadata** only: time, client, tool, connection, projects, number of findings, result and duration; for writes also the step (dry run, execute), preview ID, job ID and the numbers done, skipped and failed. Vulnerability IDs are logged.

The log **never** contains:

- API keys
- comment or details texts of an assessment

Dependency-Track itself keeps every assessment change in the finding's comment history.

### Retention

The log is stored as one file per day in `%LOCALAPPDATA%\DTrackMcpData\logs\` (`audit-YYYYMMDD.jsonl`, one line per call). Server and Manager delete files older than 30 days at start. If several servers run at the same time, all write to the same daily file without mixing up lines. Each write job is also recorded in `jobs\<jobId>.json` (finding keys, results, analysis before – not the comment or details text), kept 30 days as well. The log never leaves the computer.

## Data folder

All user data is in the user profile under:

```text
%LOCALAPPDATA%\DTrackMcpData\
```

The folder is deliberately separate from the program folder `%LOCALAPPDATA%\DTrackMcp\`. Updates and uninstall leave it unchanged ([Update and uninstall](10-update-and-uninstall.md)). The portable version uses the same data folder.

| File or folder | Content |
|---|---|
| `connections.json` | Connections, detected version, key expiry and rights, hidden projects, audit trail on/off – no secrets |
| `secrets\<id>.bin` | The API key, DPAPI-encrypted for your Windows user; `<id>` is the internal ID of the connection from `connections.json` |
| `permissions.json` | Allowed / Ask / Blocked ([Permissions and approvals](06-permissions-and-approvals.md)) |
| `hierarchy\<id>.json` | The applied product tree of a connection |
| `config.json` | Optional limits ([Reference](11-reference.md#limits-config-file)) |
| `update.json` | Optional update source ([Update and uninstall](10-update-and-uninstall.md)) |
| `reminders.json` | When the key reminder was last shown per connection |
| `logs\audit-YYYYMMDD.jsonl` | Activity log, 30 days |
| `jobs\<jobId>.json` | Write jobs, 30 days |

### How the API key is protected

- The key is stored only encrypted with Windows DPAPI for the signed-in Windows user (`secrets\<id>.bin`). Only this user on this computer can decrypt it; a copied file is worthless on another computer or for another user.
- The key is never in plain text on disk, never in `connections.json`, never in the log, never in the results the assistant gets, and never in the configuration files of the MCP clients. The clients only start `dtrack-mcp.exe --stdio`; the server reads the key itself.
- Error texts are cleaned before they are shown: a key in them is removed.
- A key that can no longer be decrypted (e.g. after the profile was copied to another computer) is reported as “API key for connection X missing or not readable”. Enter it again with **Replace** on **Connections** or `dtrack-mcp connection set-key X`.

### What is not stored

- no content from Dependency-Track (findings, analyses, components) – the server queries anew on every call and passes the result only to the assistant
- no comment or details texts of an assessment
- no telemetry; the Manager and the server only talk to your Dependency-Track and to the update source

### Another data folder (`DTRACKMCP_DATA`)

If the environment variable `DTRACKMCP_DATA` is set, Manager and server use this folder instead of `%LOCALAPPDATA%\DTrackMcpData\`, for example for tests or a portable setup. Manager and server must see the same folder, otherwise the server does not find the connections.
