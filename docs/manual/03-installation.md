# Installation

There are two versions. Neither needs admin rights.

| Version | File | For | Updates |
|---|---|---|---|
| **Setup** | `DTrackMcp-win-Setup.exe` | The normal case: installation for the signed-in user, Start menu entry, start with Windows | yes (see [Update and uninstall](10-update-and-uninstall.md)) |
| **Portable** | `DTrackMcp-<version>-portable.zip` | The same programs as a plain folder: unzip anywhere, no installation; for PCs on which no programs may run from `%LOCALAPPDATA%`, or for trying it out | no |

Both files are attached to every release on the project's GitHub Releases, together with:

| File | What |
|---|---|
| `DTrackMcp-Manual-<version>.pdf` | This manual |
| `SHA256SUMS.txt` | Checksums of all files |

With `SHA256SUMS.txt` you check that a file is unchanged:

```powershell
Get-FileHash .\DTrackMcp-win-Setup.exe -Algorithm SHA256
```

The value shown must match the line for the file in `SHA256SUMS.txt`.

## Installing with the setup

1. Download `DTrackMcp-win-Setup.exe` and start it with a double-click. No UAC prompt appears.
2. The setup installs for the signed-in user into `%LOCALAPPDATA%\DTrackMcp\`, adds the Start menu entry “DTrack MCP Manager” and turns on “Start with Windows”.
3. The Manager then starts. Without a connection it opens the setup wizard (see [Connections and products](04-connections-and-products.md#set-up-a-new-connection)). Its icon also appears in the notification area of the taskbar. When started with Windows, it starts in the notification area only, without a window.

After installation the files are here:

| Path | Content |
|---|---|
| `%LOCALAPPDATA%\DTrackMcp\current\DTrackMcp.Manager.exe` | Manager |
| `%LOCALAPPDATA%\DTrackMcp\current\dtrack-mcp.exe` | MCP server. This path stays the same after every update; the entries in the MCP clients never need to be changed. |
| `%LOCALAPPDATA%\DTrackMcp\current\DTrackMcp-Manual.pdf` | This manual |
| `%LOCALAPPDATA%\DTrackMcpData\` | Your connections, encrypted API keys, permissions, product trees, log and write jobs. Created on the first start and not changed by updates or uninstall. |

“Start with Windows” is the value `DTrackMcpManager` in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` and starts the Manager with `--minimized` in the notification area. You turn it on or off in the tray menu with **Start with Windows**.

If the Manager is started a second time, it brings the running window to the front; only one instance runs per Windows user.

## Portable version

1. Extract `DTrackMcp-<version>-portable.zip` into a folder of its own that you can write to, e.g. `%USERPROFILE%\Tools\DTrackMcp`.
2. Start `DTrackMcp.Manager.exe`.

Differences from the setup:

- No updates. The footer shows “Portable · no admin” and “Updates: off”. For a new version, extract the new ZIP file.
- No Start menu entry. **Start with Windows** in the tray menu works here too and starts the Manager from the extracted folder.
- The page **Clients** enters the actual path of `dtrack-mcp.exe` in the extracted folder: “Portable: the path changes when the folder is moved – then add the server again. Every change makes a backup of the client file first.”
- The manual `DTrackMcp-Manual.pdf` is in the extracted folder.
- The user data is in `%LOCALAPPDATA%\DTrackMcpData\`, as with the setup. Setup and portable version therefore share the same connections. For a separate data folder set `DTRACKMCP_DATA` (see [Reference](11-reference.md#environment-variables)).

## Build it yourself

With the .NET 10 SDK, into a folder of your choice (not `%LOCALAPPDATA%\DTrackMcp`, which belongs to the setup):

```powershell
dotnet publish src/DTrackMcp.Server -c Release -r win-x64 --self-contained -o "$env:USERPROFILE\Tools\DTrackMcp"
dotnet publish src/DTrackMcp.Manager -c Release -r win-x64 --self-contained -o "$env:USERPROFILE\Tools\DTrackMcp"
```

Such a folder behaves like the portable version. Your data lives separately in `%LOCALAPPDATA%\DTrackMcpData\`; updating or removing the program folder does not touch it. Build, tests and release are described in the [developer documentation](../development.md).

## Release signature

Released files are signed with the self-signed certificate `CN=DTrack MCP Manager`. Its SHA-1 thumbprint and the public part are listed in `SECURITY.md` in the repository. Check a download before you run it and compare the result with that thumbprint:

```powershell
(Get-AuthenticodeSignature .\DTrackMcp-win-Setup.exe).SignerCertificate.Thumbprint
```

Prereleases (e.g. `1.0.0-rc.1`) may be unsigned.

## SmartScreen

If Windows shows “Windows protected your PC” on start, choose “More info” and then “Run anyway”. Only do this for files from the official release whose checksum matches `SHA256SUMS.txt` and whose signature matches the thumbprint in `SECURITY.md`.

## AppLocker and WDAC

Some company policies (AppLocker, Windows Defender Application Control) block programs in `%LOCALAPPDATA%`. Then neither the Manager nor the server starts. Two ways out:

- IT allows the folder `%LOCALAPPDATA%\DTrackMcp\`, preferably by the signing certificate rather than by path.
- You extract the portable version into a folder where programs are allowed.

Important for the exception: both programs must be allowed to run, `DTrackMcp.Manager.exe` and `dtrack-mcp.exe`. The AI client starts the server; if only the Manager is allowed, the client reports that the server does not start.

## Check

After the first connection is set up and the client is connected (see [MCP clients](05-mcp-clients.md)), ask your AI: *“List the Dependency-Track connections.”* The answer names each connection with version, API key state and the key's rights. `dtrack-mcp.exe --version` prints the version of the server itself.
