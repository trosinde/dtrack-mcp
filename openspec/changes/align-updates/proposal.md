# Proposal

## Why

All MCP servers of the family (AzDO, SonarQube, Dependency-Track, Polarion, ServiceNow, Outlook, Intranet) shall find,
offer and install updates the same way; Polarion MCP sets the form. Here the Manager checks only once at start and never offers prereleases to a prerelease installation, so a release candidate cannot be updated to the next one.

## What changes

- The installed Manager checks again every six hours while it runs (silently, result in the footer).
- A prerelease installation also follows prereleases (`UpdateSettings.IncludePrereleases`).
- The manual says both.

## Impact

- `src/DTrackMcp.Manager.Core/Services/UpdateService.cs`, `src/DTrackMcp.Manager/Updater.cs`, `src/DTrackMcp.Manager/App.xaml.cs`, `docs/manual/10-update-and-uninstall.md`, tests `UpdaterStatusTests`.
- Spec `manager-app`: requirement "Updates".
