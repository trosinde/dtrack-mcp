# Requirements

## Windows

| Item | Requirement |
|---|---|
| Operating system | Windows 10 or Windows 11, 64-bit (x64) |
| .NET | Not needed. Both programs bring their own runtime (self-contained). |
| Rights | A normal user account is enough. Installation and operation need no admin rights and cause no UAC prompt. |
| Location | In the profile of the signed-in user: program in `%LOCALAPPDATA%\DTrackMcp\`, data in `%LOCALAPPDATA%\DTrackMcpData\`. The portable version runs from any folder you can write to. |
| Company policies | If AppLocker or WDAC block programs in `%LOCALAPPDATA%`, you need an exception from IT or the portable version (see [Installation](03-installation.md)). |
| Network | HTTPS access to the Dependency-Track API server. For approvals the Manager opens no network port; server and Manager communicate over a named pipe of your Windows user. |

Every Windows user has their own connections and API keys. A key stored under one user cannot be decrypted under another user.

On Linux and macOS (tests, containers) the server runs too, but API keys are not stored: the server reads them from the environment variable `DTRACKMCP_KEY_<NAME>` (see [Reference](11-reference.md#environment-variables)). The Manager runs on Windows only.

## Dependency-Track

The server supports **Dependency-Track 5.x** only. It reads the version at every connection test and at the first call (`GET /api/version`) and adapts its requests. A 4.x instance is refused with “Dependency-Track … is not supported – the server needs Dependency-Track 5.x or newer.”; its tools answer with the same message.

| Version | What the server uses |
|---|---|
| 5.0 – 5.1 | Team API keys; product tree from API v1; components from API v2 |
| 5.2 | Also service-account API keys with their own permissions |
| 5.3 and newer | Projects from API v2 |

The server uses API v2 where the instance offers the function, v1 otherwise. When Dependency-Track reports a call as deprecated, a warning goes to the log and the Manager shows it on the connection. What the instance lacks is left out and named in the server instructions the AI receives.

The address of a connection is the base URL of the Dependency-Track **API server** (not the frontend), e.g. `https://dtrack.example.local`. `http://` is only accepted when you allow it explicitly, because the key would travel unencrypted.

### What changed in version 5

Five changes in Dependency-Track 5 shape how the server works:

- **Paging:** findings and affected projects come in pages of 100 by default. The server always reads to the end, otherwise products would be missing silently.
- **Affected projects:** the query per vulnerability returns only name, version, active and affected components; the server adds path and analysis.
- **Hierarchy:** children no longer come with the project list; the server builds the tree from the parent of each project.
- **No full-text search:** version 5 removed it; `dtrack_find_component` therefore matches name, group or purl exactly.
- **API v1 and v2:** both exist side by side; see above.

## API key and its permissions

Create an API key in Dependency-Track and use it only for this server:

- A **team API key** (*Administration → Access Management → Teams*), or from Dependency-Track 5.2 a **service-account key**. Dependency-Track shows the key only once.
- Team keys have no expiry; for keys that expire, enter the date in the Manager to get a reminder.
- The key's team (or service account) needs these permissions:

| Permission | Needed for | Without it |
|---|---|---|
| `VIEW_PORTFOLIO` | projects, product tree, components | every tool of the connection is blocked |
| `VIEW_VULNERABILITY` | reading findings and assessments | Search, Findings and Triage read are blocked |
| `VIEW_POLICY_VIOLATION` | reading policy violations | Policies is blocked |
| `VULNERABILITY_ANALYSIS_UPDATE` | setting assessments | Triage write is blocked |

For writing, the fine-grained `VULNERABILITY_ANALYSIS_UPDATE` is enough. The coarse `VULNERABILITY_ANALYSIS` counts too, but it may also manage VEX documents and is therefore not recommended.

With portfolio access control active, the key sees only the projects its team is assigned to; other projects do not exist for the server. The Manager can narrow what the key sees, never widen it.

A missing permission is not an error: the connection test shows it with “no”, and the tool groups that need it are blocked for the whole connection. More rights never switch writing on by themselves (see [Permissions and approvals](06-permissions-and-approvals.md)).

Notes on the key:

- The key is shared by everyone who uses it, so Dependency-Track cannot tell which person changed an assessment. The server therefore adds a comment “Set by &lt;Windows user&gt; via &lt;client&gt; (DTrack MCP) · &lt;date time&gt;” to every change; you can switch this off per connection (see [Connections and products](04-connections-and-products.md#edit-a-connection)).
- The Manager stores the key encrypted (Windows DPAPI, your Windows user only). After saving, it can no longer be shown, only replaced.
- Never enter the key into an AI client, a prompt or a client configuration. This is not needed; the server reads it from the encrypted store itself.

## Supported MCP clients

| Client | Setup in the Manager | Configuration |
|---|---|---|
| Claude Code | **Run** or **Copy command** | via the command `claude mcp add --scope user` |
| Claude Desktop | **Write to config** | `%APPDATA%\Claude\claude_desktop_config.json` |
| GitHub Copilot CLI | **Write to config** or **Copy command** | `%USERPROFILE%\.copilot\mcp-config.json` or the command `copilot mcp add` |
| VS Code / GitHub Copilot | **User mcp.json** or **Workspace .vscode/mcp.json …** | `%APPDATA%\Code\User\mcp.json` or `.vscode\mcp.json` in the workspace |
| OpenCode 1.x and 2.x | **Write to config**; in WSL **Copy JSON** or **Copy prompt** | `%USERPROFILE%\.config\opencode\opencode.jsonc` (or `opencode.json` if only that file exists); in WSL `~/.config/opencode/opencode.json` |
| OpenCode Desktop | no configuration of its own | uses the configuration of the OpenCode server it connects to |

The client must be installed. For Claude Code, the command `claude` must be on the search path so that **Run** works; otherwise copy the command. Details in [MCP clients](05-mcp-clients.md).

Other MCP clients that start local servers over stdio usually work too. Enter the command `%LOCALAPPDATA%\DTrackMcp\current\dtrack-mcp.exe` with the argument `--stdio` there by hand.
