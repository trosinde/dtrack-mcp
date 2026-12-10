# DTrack MCP Manager – Manual

For users of the Dependency-Track MCP server (`dtrack-mcp.exe`) and the tray app **DTrack MCP Manager**.
The server lets an AI client research vulnerabilities across all products in OWASP Dependency-Track 5.x,
read what is open in a release and – where you allow it – assess findings. Connections and API keys can be
set up in the Manager or on the command line.

Examples of what you can ask:

- “Which products and releases contain CVE-2021-44228?”
- “What is open in Alpha 3.2?”
- “Copy the assessment of CVE-2021-44832 from Alpha 3.1 to all versions of Alpha.”

| Chapter | Contents |
|---|---|
| [Installation](installation.md) | Requirements, download or build, register in Claude Code, Claude Desktop, OpenCode, VS Code |
| [DTrack MCP Manager](manager.md) | Tray icon, setup wizard, pages, approvals, key reminders |
| [Connections and API keys](connections.md) | Key type and rights, `dtrack-mcp connection …`, product tree, hidden projects, data folder |
| [Tools](tools.md) | All tools with parameters, example prompts and example answers |
| [Permissions and approval](permissions.md) | Allowed / Ask / Blocked on every level of the product tree, `permissions.json`, audit log |
| [Dependency-Track versions](versions.md) | Which versions are supported and what differs between them |
| [Troubleshooting](troubleshooting.md) | Error messages, their cause and the fix |

The manual is published with each release as a PDF.
