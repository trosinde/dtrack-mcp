# Troubleshooting

Error messages name the connection and the cause. API keys never appear in them.

| Message | Cause | Fix |
|---|---|---|
| API key for connection X rejected (401) – expired, revoked or its owner suspended | Key expired, revoked or wrong | New key in Dependency-Track, then **Replace** on the Manager's **Connections** page or `dtrack-mcp connection set-key X` |
| API key for connection X missing or not readable | No key stored, or stored by another Windows user | `dtrack-mcp connection set-key X`; outside Windows set `DTRACKMCP_KEY_X` |
| No permission (403) on X for … – the API key needs … | The key's team lacks the permission, or portfolio access control denies the project | Grant the permission in Dependency-Track ([connections](connections.md#which-api-key)), then run the connection test |
| no access – the API key of X lacks VIEW_PORTFOLIO | The key cannot see any project | Grant `VIEW_PORTFOLIO` to the key's team |
| Blocked for … (the API key lacks …) | A right for this tool group is missing | Grant the right, then **Rescan** or `connection test` |
| Blocked for … (Triage write not switched on) | Writing is off for this product | Set **Triage write** to Ask on the product ([permissions](permissions.md#writing)) |
| no access – … is marked not visible | Project hidden | `dtrack-mcp connection unhide X <project>` or untick **hide** on **Tools & permissions** |
| Dependency-Track 4.x is not supported – the server needs Dependency-Track 5.x or newer | The instance runs 4.x | Upgrade Dependency-Track, or use another connection |
| /api/version did not answer like Dependency-Track – is the URL the base URL of the API server (not the frontend)? | The URL points to the frontend or another service | Use the base URL of the API server |
| Not found (404) on X | Project, vulnerability or finding does not exist (any more) | Check the name; `dtrack_get_hierarchy` lists the paths |
| No project “…” on X. Similar: … | The project reference does not match | Use one of the suggested paths |
| “…” is ambiguous on X: … | Several projects match | Give the path or the UUID |
| Dependency-Track (X) rejected the request (400). Dependency-Track says: … | Parameter not accepted by this version | Report it with the version from `connection test` |
| Dependency-Track (X) is rate limiting (429) | Too many requests | Wait a minute; the server already retried once |
| Dependency-Track (X) answered 5xx | Server problem | Try again later |
| Dependency-Track (X) did not answer within 30 s | Server slow or overloaded | Narrow the request (a node further down); raise `timeoutSeconds` in `config.json` |
| Dependency-Track (X) not reachable | URL, proxy, VPN or certificate | Open the URL in a browser; check `connection list` |
| … returned more than 20000 items … | Very large list | Narrow the request; raise `maxListItems` in `config.json` |
| The request covers N projects – more than 500 per call | Node with very many leaves | Use a node further down |
| No Dependency-Track connection configured | No connection yet | Add one in the Manager or `dtrack-mcp connection add NAME URL` |
| Unknown connection “…” / No default connection set | Wrong name or no default | Use a name from `connection list`; set a default on **Connections** |
| N findings would change – run with dryRun=true first … | A write of several findings without preview | Let the AI make the dry run first |
| N findings would change – more than the limit of 100 per job | Job too large | Narrow the request or raise **Max findings per write job** |
| Preview p-… unknown or expired – make a new dry run | Preview older than 15 minutes, already executed or from another server process | Make a new dry run |
| A justification is only allowed with state NOT_AFFECTED | Invalid combination | Set `NOT_AFFECTED` or drop the justification |
| State NOT_AFFECTED needs “details” | Details missing | Give the reason in `details` |
| DTrack MCP Manager not running – approval not possible | Tool in Ask mode, Manager not started | Start the Manager or set the tool to Allowed |
| Denied by the user / No answer – denied | Approval denied or timed out after 2 minutes | – |
| Paused by the user – resume in DTrack MCP Manager | All server instances stopped | **Resume** in the tray menu or on **Overview** |

## Diagnostics

- `dtrack-mcp.exe connection test NAME` checks URL, version, key and rights in one step.
- The audit log (`%LOCALAPPDATA%\DTrackMcpData\logs\`) and the Manager's **Activity log** show every call
  with its result.
- When Dependency-Track marks an API call as deprecated, the server writes a warning to stderr and the
  Manager shows it on the connection – check for a DTrack MCP update.
- Diagnostics of the server go to stderr, never to stdout (which belongs to the MCP protocol); your MCP
  client's log shows them.
