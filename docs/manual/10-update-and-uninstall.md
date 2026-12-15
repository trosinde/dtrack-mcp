# Update and uninstall

## Update

The installed version (`DTrackMcp-win-Setup.exe`) keeps itself up to date: at start and every six hours while it runs, the Manager checks the project's GitHub Releases for a newer version. A prerelease installation (for example 1.3.0-rc.1) also gets newer prereleases, a regular one only regular releases. Nothing is installed without your confirmation. The portable version has no updates.

### Update source

Without further setting the source is GitHub Releases of the project. To use another source or to turn the check off, create the file `%LOCALAPPDATA%\DTrackMcpData\update.json`:

```json
{ "source": "\\\\fileserver\\releases\\dtrackmcp", "checkOnStart": true }
```

`source` can be:

| Kind | Example |
|---|---|
| GitHub releases of a repository (the default) | `github:trosinde/dtrack-mcp` |
| Web address of a release folder | `https://dtrack.example.local/releases/dtrack-mcp/` |
| Network or local folder | `\\fileserver\releases\dtrackmcp` or `C:\Updates\DTrackMcp` |
| Empty: updates off | `""` |

A folder or web address must contain the Velopack release files that belong to every release (among others `RELEASES`, `releases.win.json` and the `.nupkg` packages). `"checkOnStart": false` turns off the automatic check at start and the six-hourly check. An `update.json` that is not valid JSON is ignored (defaults apply).

After creating or changing `update.json`, exit the Manager (tray menu **Exit**) and start it again.

### Update status in the footer

At the bottom left, the Manager shows the installation type and below it the version with the update status, e.g. “v1.0.0 · Updates: up to date”.

| Footer | Meaning |
|---|---|
| “Updates: up to date” | The update source was checked; there is no newer version. |
| “Update available (x.y.z)” | A newer version is ready; the button **Install update …** appears. |
| “Updates: not configured” | Installed version, but `source` in `update.json` is empty. |
| “Updates: checking …” | The check is running. |
| “Installing update …” | The update is being downloaded and installed. |
| “Updates: error” | Check or installation failed, e.g. source not reachable ([Messages and troubleshooting](09-messages-and-troubleshooting.md#updates)). |
| “Updates: off” | Portable version or a build of your own: updates are not possible. |

The line above shows the installation type: “User installation · no admin” for the installed version, “Portable · no admin” for the portable version.

### Install an update

The Manager only installs after you confirm:

1. Click **Install update …** in the footer.
2. Read the question “Install version x.y.z?”: “Running MCP servers are stopped; AI clients lose the Dependency-Track tools briefly and start them again on the next call. The Manager restarts afterwards.” Confirm.
3. The Manager asks all running MCP servers to exit, downloads the update, replaces the program files and restarts (minimised to the tray).

If servers are still running after 5 seconds, the update stops: “Update failed” with “N MCP servers are still running – close the AI clients and try again.” Then close all AI clients and try again.

What stays the same on an update:

- The path of the server `%LOCALAPPDATA%\DTrackMcp\current\dtrack-mcp.exe`. The MCP clients do not need to be set up again.
- All user data in `%LOCALAPPDATA%\DTrackMcpData\`: connections, API keys, permissions, product trees, log, write jobs, `update.json`.
- “Start with Windows”.

**Without an update source** you update by running the new `DTrackMcp-win-Setup.exe`. It installs over the existing version; the data is kept. Close the AI clients first.

**Portable version:** exit the Manager and the AI clients, extract the content of the new `DTrackMcp-<version>-portable.zip` into the same folder and replace the old files. If the folder stays the same, the entries in the clients stay valid too.

## Uninstall

### Installed version

1. Close the AI clients.
2. Windows “Settings” → “Apps” → “DTrack MCP Manager” → “Uninstall”.

Uninstalling needs no admin rights. It removes the program folder `%LOCALAPPDATA%\DTrackMcp\` with Manager and server, the Start menu entry and “Start with Windows”.

**Kept** is the data folder `%LOCALAPPDATA%\DTrackMcpData\` with connections, encrypted API keys, permissions, product trees, log and write jobs. A later reinstallation finds everything again.

**Also kept** are the entries `dependency-track` in the configuration files of the MCP clients. After uninstalling they point to a file that no longer exists; the clients then report that the server does not start. Remove the entries before uninstalling with **Remove** on the page **Clients**, or afterwards in the client, e.g. for Claude Code with `claude mcp remove --scope user dependency-track`, for the other clients in their file ([MCP clients](05-mcp-clients.md)). You can delete the backups `*.dtrack-mcp-backup-*` next to these files.

### Portable version

1. Turn off **Start with Windows** in the tray menu if it is on.
2. Exit the Manager (tray menu **Exit**) and close the AI clients.
3. Delete the folder of the portable version.
4. Remove the entries in the MCP clients (as above).

### Remove all data

If connections, API keys and log should go too, delete this folder after uninstalling:

```text
%LOCALAPPDATA%\DTrackMcpData\
```

This removes the encrypted API keys. Also revoke the API key in Dependency-Track (the team's or service account's API keys) if it is no longer needed.
