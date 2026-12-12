# Manual images

The pictures in this folder and in [`docs/assets/`](../../assets/) are screenshots of the **real** DTrack MCP Manager,
rendered by the dev tool [`tools/Screenshots`](../../../tools/Screenshots/) from the actual WPF views at twice the
size (shown at half size). The tool runs the Manager on a temporary profile with placeholder data only: the
connections `PROD` (`https://dtrack.example.local`, Dependency-Track 5.2.3) and `TEST`
(`https://dtrack-test.example.local`, Dependency-Track 5.1.2, key expiring soon), the sample portfolio
“Atlas / Alpha” (3.0, 3.1, 3.2), “Atlas / Beta 1.0”, “Nova / Gamma 2.0” and “Lab Secret 1.0”, the person
“Max Muster” (`C:\Users\max.muster`) and an in-memory Dependency-Track. Two simulated MCP servers (Claude Code,
Claude Desktop) connect to the Manager. The setup wizard pictures add a third connection `QA`
(`https://dtrack-qa.example.local`) whose key sees the same projects as `PROD`. No real servers, products, people or API keys appear.

In the sample data, the key of `PROD` cannot see the parent project “Nova” (placeholder row), “Lab Secret 1.0” is
hidden, Triage write is Allowed on “Atlas / Alpha” and Findings is Ask on “Atlas / Beta”; on `TEST`, Triage write is
Ask on “Atlas”.

| Picture | View | Content | Used in |
|---|---|---|---|
| `overview.png` | Overview | server state, figures, connections with version, key expiry and rights, clients | [Overview](../01-overview.md) |
| `wizard-1-connection.png` | Setup wizard, step Connection | connection QA with the passed connection test and the rights of the key | [Connections and products](../04-connections-and-products.md) |
| `wizard-2-products.png` | Setup wizard, step Products | discovery table: rights per tool group, status, placeholder “(Nova)”, Lab Secret unticked | [Connections and products](../04-connections-and-products.md) |
| `wizard-3-product.png` | Setup wizard, step Product 1 of 1 · Atlas | mode per tool group, Triage write set to Ask | [Connections and products](../04-connections-and-products.md) |
| `wizard-4-summary.png` | Setup wizard, step Summary | connection, product set up, changed mode, hidden product | [Connections and products](../04-connections-and-products.md) |
| `connections.png` | Connections | PROD after a connection test: version, rights, audit trail | [Connections and products](../04-connections-and-products.md) |
| `permissions.png` | Tools & permissions | product tree with placeholder, hidden release and overrides | [Connections and products](../04-connections-and-products.md), [Permissions and approvals](../06-permissions-and-approvals.md) |
| `clients.png` | Clients | one card per tool (Claude, GitHub Copilot, OpenCode) with CLI / Desktop toggle and status | [MCP clients](../05-mcp-clients.md) |
| `tray.png` | Tray | tray menu beside the read approval window | [Permissions and approvals](../06-permissions-and-approvals.md), [Messages and troubleshooting](../09-messages-and-troubleshooting.md) |
| `approval-read.png` | Approval window | a read: Findings set to Ask on Atlas / Beta | [Permissions and approvals](../06-permissions-and-approvals.md) |
| `approval-copy.png` | Approval window | `dtrack_copy_analysis` from Alpha 3.1 to Alpha 3.2, Alpha 3.0 skipped | [Permissions and approvals](../06-permissions-and-approvals.md) |
| `log.png` | Activity log | tool calls with OK, error, denied and blocked | [Permissions and approvals](../06-permissions-and-approvals.md), [Log and data](../08-log-and-data.md) |
| `log-job.png` | Activity log | write job of `dtrack_copy_analysis` with the result per finding | [Log and data](../08-log-and-data.md) |

README pictures in `docs/assets/`: `hero.png` (overview), `feature-discovery.png` (setup wizard, step Products),
`feature-permissions.png` (tools & permissions with the read approval window in front), `feature-triage.png`
(approval window of `dtrack_copy_analysis`), `feature-clients.png` (clients), `feature-log.png` (activity log).

## Rendering the pictures again

The tool needs Windows. The workflow [Screenshots](../../../.github/workflows/screenshots.yml) runs it on a GitHub
Windows runner for every pull request that changes the Manager or the tool, and uploads the pictures as artifact
`screenshots`. It can also be started by hand (“Run workflow”). Commit the pictures from the artifact. Locally on
Windows, from the repository root:

```powershell
dotnet run -c Release --project tools/Screenshots -- .
```

The file names stay the same so the links in the chapters and the README keep working.
