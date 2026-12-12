# Proposal

## Why

The concept takes installation, signing, repository protection and release process over from the AzDO and SonarQube
MCP servers: a per-user install without admin rights plus a portable ZIP, releases signed with the self-signed
code-signing certificate, checksums, no GPL/AGPL dependency, and a public repository where only the owner merges to
`main` through pull requests with required checks.

## What Changes

- `build/Build-Release.ps1`: test, publish self-contained win-x64, build the manual, sign, portable ZIP, Velopack per-user setup, signature check, `SHA256SUMS.txt`.
- `build/Test-ReleaseSignatures.ps1`: verifies the signatures of everything that ships.
- `build/Setup-Repository.ps1`: repository options, security features, ruleset "main protection", self-signed certificate "CN=DTrack MCP Manager" as Actions secrets.
- `build/check-licenses.py`: fails on GPL/AGPL NuGet dependencies.
- GitHub workflows `ci.yml`, `release.yml`, `signing-test.yml`, `screenshots.yml`, `integration.yml`; Dependabot for Actions.

## Capabilities

### New Capabilities
- `release-pipeline`: packaging, signing, checksums, licence check, CI and release workflows, repository protection.

### Modified Capabilities
- none

## Impact

- Files under `build/` and `.github/`; Velopack tool via `dotnet tool restore`.
- Taken over from SonarQube MCP and adapted to Dependency-Track.
