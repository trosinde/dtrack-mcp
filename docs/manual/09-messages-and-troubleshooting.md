# Messages and troubleshooting

Messages come from two sources:

- **MCP server `dtrack-mcp.exe`:** error texts the AI assistant gets as the result of a tool call. The assistant usually passes them on word for word or in its own words. The same cases appear with a short text in the column “Result” of the page **Activity log** ([Log and data](08-log-and-data.md)).
- **DTrack MCP Manager:** windows with an “OK” button, texts on the pages, notifications at the tray icon.

Error messages name the connection and the cause. API keys never appear in them. In the tables, `X` stands for the connection name and “…” for the part that names the project, the permission or what Dependency-Track adds.

General steps for problems:

1. Open **Connections**, select the connection, **Test connection** – or on the command line `dtrack-mcp.exe connection test X`.
2. Open the page **Activity log** and read the result of the call concerned.
3. After changes to connections or permissions, running servers reload them by themselves. If in doubt, choose **Restart** on the **Overview**.

![Tray menu of DTrack MCP Manager beside an approval window](images/tray.png)

## Connection and API key

| Message | Cause | Fix |
|---|---|---|
| API key for connection X rejected (401) – expired, revoked or its owner suspended | Key expired, revoked or wrong | New key in Dependency-Track, then **Replace** on the Manager's **Connections** page or `dtrack-mcp connection set-key X` |
| API key for connection X missing or not readable | No key stored, or stored by another Windows user | `dtrack-mcp connection set-key X`; outside Windows set `DTRACKMCP_KEY_X` |
| No permission (403) on X for … – the API key needs … | The key's team lacks the permission, or portfolio access control denies the project | Grant the permission in Dependency-Track ([connections](02-requirements.md#api-key-and-its-permissions)), then run the connection test |
| no access – the API key of X lacks VIEW_PORTFOLIO | The key cannot see any project | Grant `VIEW_PORTFOLIO` to the key's team |

When an API key expires within its reminder days, the connection turns yellow and a notification appears; an expired or rejected key turns red (see [Connections and products](04-connections-and-products.md#key-reminders)).

## Dependency-Track version and address

| Message | Cause | Fix |
|---|---|---|
| Dependency-Track 4.x is not supported – the server needs Dependency-Track 5.x or newer | The instance runs 4.x | Upgrade Dependency-Track, or use another connection |
| /api/version did not answer like Dependency-Track – is the URL the base URL of the API server (not the frontend)? | The URL points to the frontend or another service | Use the base URL of the API server |

## Answers from Dependency-Track

| Message | Cause | Fix |
|---|---|---|
| Not found (404) on X | Project, vulnerability or finding does not exist (any more) | Check the name; `dtrack_get_hierarchy` lists the paths |
| Dependency-Track (X) rejected the request (400). Dependency-Track says: … | Parameter not accepted by this version | Report it with the version from `connection test` |
| Dependency-Track (X) is rate limiting (429) | Too many requests | Wait a minute; the server already retried once |
| Dependency-Track (X) answered 5xx | Server problem | Try again later |
| Dependency-Track (X) did not answer within 30 s | Server slow or overloaded | Narrow the request (a node further down); raise `timeoutSeconds` in `config.json` |
| Dependency-Track (X) not reachable | URL, proxy, VPN or certificate | Open the URL in a browser; check `connection list` |

## Connections and projects

| Message | Cause | Fix |
|---|---|---|
| No Dependency-Track connection configured | No connection yet | Add one in the Manager or `dtrack-mcp connection add NAME URL` |
| Unknown connection “…” / No default connection set | Wrong name or no default | Use a name from `connection list`; set a default on **Connections** |
| No project “…” on X. Similar: … | The project reference does not match | Use one of the suggested paths |
| “…” is ambiguous on X: … | Several projects match | Give the path or the UUID |
| no access – … is marked not visible | Project hidden | `dtrack-mcp connection unhide X <project>` or untick **hide** on **Tools & permissions** |
| … returned more than 20000 items … | Very large list | Narrow the request; raise `maxListItems` in `config.json` |
| The request covers N projects – more than 500 per call | Node with very many leaves | Use a node further down |

## Permissions and approvals

| Message | Cause | Fix |
|---|---|---|
| Blocked for … (the API key lacks …) | A right for this tool group is missing | Grant the right, then **Rescan** or `connection test` |
| Blocked for … (Triage write not switched on) | Writing is off for this product | Set **Triage write** to Ask on the product ([permissions](06-permissions-and-approvals.md#writing)) |
| DTrack MCP Manager not running – approval not possible | Tool in Ask mode, Manager not started | Start the Manager or set the tool to Allowed |
| Denied by the user / No answer – denied | Approval denied or timed out after 2 minutes | – |
| Paused by the user – resume in DTrack MCP Manager | All server instances stopped | **Resume** in the tray menu or on **Overview** |

## Writing assessments

| Message | Cause | Fix |
|---|---|---|
| N findings would change – run with dryRun=true first … | A write of several findings without preview | Let the AI make the dry run first |
| N findings would change – more than the limit of 100 per job | Job too large | Narrow the request or raise **Max findings per write job** |
| Preview p-… unknown or expired – make a new dry run | Preview older than 15 minutes, already executed or from another server process | Make a new dry run |
| A justification is only allowed with state NOT_AFFECTED | Invalid combination | Set `NOT_AFFECTED` or drop the justification |
| State NOT_AFFECTED needs “details” | Details missing | Give the reason in `details` |

## Input in the Manager

| Message | Cause | Fix |
|---|---|---|
| Connection name: letters, digits, “-” and “_” only, e.g. PROD. | Invalid character in the name | Use e.g. `DTRACK` |
| Plain HTTP sends the API key unencrypted – tick “Allow plain HTTP” for test servers only. | The URL starts with `http://` | Use `https://`, or tick “Allow http:// (not recommended)” for a test server |
| Enter the API key. | Wizard without a key | Paste the key from Dependency-Track |
| A connection named “…” already exists. | Name taken | Choose another name |

## MCP clients

| Message | Cause | Fix |
|---|---|---|
| Claude Code CLI (“claude”) not found. Copy the command and run it in a terminal. | `claude` is not on the search path | **Copy command** and run it in a terminal |
| Copilot CLI (“copilot”) not found on PATH – copy the command or write the file. | `copilot` is not on the search path (`PATH`) | **Write to config** writes the entry without the CLI; or **Copy command** and run it in a terminal where `copilot` works |
| “Not added” – The file was not changed. … | The client's configuration file is faulty or cannot be written | Fix the file (the side shows “File faulty” with the problem) or use **Copy prompt** and let the assistant do the setup. Without a reason text the file is read-only or open in the client: quit the client and try again |
| Status “File faulty” | The client's configuration file is not valid JSON | Fix the file; the Manager writes nothing into a faulty file |
| Status “check”: “dependency-track” is under “mcp” and under “mcp” → “servers” – keep one | OpenCode has the entry twice: directly under `mcp` (OpenCode 1.x) and under `mcp` → `servers` (OpenCode 2.x) | Keep the level of your OpenCode version (`opencode --version`) and delete the other entry; or **Remove** (clears both levels) and **Write to config**; or paste **Copy prompt** into OpenCode |
| Status “copy to set up” | OpenCode in WSL: the Manager cannot see or write the file in WSL | **Copy JSON** or **Copy prompt**; check with the [test question](05-mcp-clients.md#test-question) |
| The client reports that the server does not start | Wrong path, program blocked (AppLocker/WDAC) or uninstalled | Set the client up again on **Clients**; see [Installation](03-installation.md#applocker-and-wdac) |

## Updates

| Message | Cause | Fix |
|---|---|---|
| “Update failed” – N MCP servers are still running – close the AI clients and try again. | Servers did not exit within 5 seconds | Close the AI clients and install again |
| Footer “Updates: error” | Update source not reachable or installation failed | Check `update.json` and the network ([Update and uninstall](10-update-and-uninstall.md)) |

## Messages of the server on stderr

The server writes diagnostics only to stderr, never to stdout (which belongs to the MCP protocol); your MCP client's log shows them.

| Message | Meaning |
|---|---|
| Warning: config.json is invalid: … – using defaults. | `config.json` is not valid JSON; the server runs with the defaults ([Reference](11-reference.md#limits-config-file)) |
| Note: no Dependency-Track connection configured – open DTrack MCP Manager. | No connection yet |
| DTrack MCP Manager is installing an update – server is exiting. | The Manager asked the server to exit for an update; the client starts it again on the next call |

## Diagnostics

- `dtrack-mcp.exe connection test NAME` checks URL, version, key and rights in one step.
- The audit log (`%LOCALAPPDATA%\DTrackMcpData\logs\`) and the Manager's **Activity log** show every call
  with its result.
- When Dependency-Track marks an API call as deprecated, the server writes a warning to stderr and the
  Manager shows it on the connection – check for a DTrack MCP update.
- Diagnostics of the server go to stderr, never to stdout (which belongs to the MCP protocol); your MCP
  client's log shows them.
