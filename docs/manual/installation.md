# Installation

## Requirements

- Windows 10/11 (x64). No administrator rights: everything lives in your user profile.
- OWASP Dependency-Track **5.x** (see [versions](versions.md)) and an API key for it
  ([Connections and API keys](connections.md)).
- An MCP client: Claude Code, Claude Desktop, OpenCode (also in WSL2) or VS Code with Copilot.

## Install

Download from the project's GitHub Releases:

| File | What |
|---|---|
| `DTrackMcp-win-Setup.exe` | Setup for your user only, no admin rights. Installs to `%LOCALAPPDATA%\DTrackMcp\current\`, adds a Start menu entry, starts DTrack MCP Manager with Windows and keeps itself up to date. |
| `DTrackMcp-<version>-portable.zip` | The same programs as a plain folder: unzip anywhere, no installation, no automatic updates. |
| `DTrackMcp-Manual-<version>.pdf` | This manual. |
| `SHA256SUMS.txt` | Checksums of all files. |

Run the setup; the Manager opens with the setup wizard ([Manager](manager.md)). Both `DTrackMcp.Manager.exe`
and `dtrack-mcp.exe` are included.

### Updates

The installed Manager checks GitHub Releases at start; the footer shows “Update available (x.y.z)”. Before
installing it asks, because running MCP servers are stopped for a moment: the AI clients lose the
Dependency-Track tools briefly and start them again on the next call. The Manager restarts afterwards. The
portable folder shows “Updates: off”. To use another feed (a folder or web server with the Velopack release
files) or to turn the check off, create `update.json` in the data folder:

```json
{ "source": "\\\\fileserver\\releases\\dtrackmcp", "checkOnStart": true }
```

`"source": ""` turns updates off.

### Uninstall

Windows Settings → Apps → DTrack MCP Manager → Uninstall. The program folder and the autostart entry are
removed. Your data folder stays.

### Build it yourself

With the .NET 10 SDK, into a folder of your choice (not `%LOCALAPPDATA%\DTrackMcp`, which belongs to the setup):

```powershell
dotnet publish src/DTrackMcp.Server -c Release -r win-x64 --self-contained -o "$env:USERPROFILE\Tools\DTrackMcp"
dotnet publish src/DTrackMcp.Manager -c Release -r win-x64 --self-contained -o "$env:USERPROFILE\Tools\DTrackMcp"
```

Your data (connections, encrypted API keys, permissions, product trees, logs) lives separately in
`%LOCALAPPDATA%\DTrackMcpData\`; updating or removing the program folder does not touch it.

### Release signature

Released files are signed with the self-signed certificate `CN=DTrack MCP Manager`. Its SHA-1 thumbprint
and the public part are listed in `SECURITY.md` in the repository. Check a download before you run it and
compare the result with that thumbprint:

```powershell
(Get-AuthenticodeSignature .\DTrackMcp-win-Setup.exe).SignerCertificate.Thumbprint
```

## Register in your MCP client

The Manager's page **Clients** does this for you: **Run** or **Copy command** for Claude Code, **Write to
config** for Claude Desktop and VS Code, **Copy** for OpenCode in WSL. Each client gets an entry named
`dependency-track`.

By hand: first set up a connection ([Connections and API keys](connections.md)), then:

**Claude Code**

```powershell
claude mcp add --scope user dependency-track -- "%LOCALAPPDATA%\DTrackMcp\current\dtrack-mcp.exe" --stdio
```

**Claude Desktop** (`%APPDATA%\Claude\claude_desktop_config.json`):

```json
{ "mcpServers": { "dependency-track": { "command": "C:\\Users\\<you>\\AppData\\Local\\DTrackMcp\\current\\dtrack-mcp.exe", "args": ["--stdio"] } } }
```

**OpenCode in WSL2** (`~/.config/opencode/opencode.json`):

```json
{ "mcp": { "dependency-track": { "type": "local", "command": ["/mnt/c/Users/<you>/AppData/Local/DTrackMcp/current/dtrack-mcp.exe", "--stdio"], "enabled": true } } }
```

**VS Code** (user `mcp.json`, `%APPDATA%\Code\User\mcp.json`):

```json
{ "servers": { "dependency-track": { "type": "stdio", "command": "C:\\Users\\<you>\\AppData\\Local\\DTrackMcp\\current\\dtrack-mcp.exe", "args": ["--stdio"] } } }
```

No API key appears in any client configuration: the server reads it from its own encrypted store. Restart
the client afterwards.

## Check

Ask your AI: *“List the Dependency-Track connections.”* The answer names each connection with version,
API key state and the key's rights. `dtrack-mcp.exe --version` prints the version of the server itself.
