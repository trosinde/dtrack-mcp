# release-pipeline Specification

## Purpose
Defines how DTrack MCP Manager is built, signed, checked and published, and how the repository and its workflows are protected.

## Requirements

### Requirement: Per-user installation and portable ZIP
A release SHALL contain a Velopack per-user setup `DTrackMcp-win-Setup.exe` that installs without admin rights or UAC under `%LOCALAPPDATA%\DTrackMcp\`, the Velopack update files (`*-full.nupkg`, `RELEASES`, `releases.win.json`), and `DTrackMcp-<version>-portable.zip` without `Update.exe`. Both MUST contain the self-contained win-x64 `dtrack-mcp.exe` and `DTrackMcp.Manager.exe` and the manual. User data MUST stay in `%LOCALAPPDATA%\DTrackMcpData\` so an uninstall does not delete it.

#### Scenario: Release output
- **WHEN** `build/Build-Release.ps1 -Version 1.0.0` succeeds
- **THEN** the output folder holds the setup, the portable zip, the full package, `RELEASES`, `DTrackMcp-Manual-1.0.0.pdf` and `SHA256SUMS.txt`, and Velopack's `DTrackMcp-win-Portable.zip` is removed

### Requirement: Code signing
With a certificate the build SHALL sign both executables and the setup with a timestamp and then verify with `build/Test-ReleaseSignatures.ps1` that every shipped EXE (setup, `lib/app` in the full package, portable zip) is valid and signed by the release certificate. The certificate MUST be removed from the store after the build, also on failure, and its password MUST never appear on a command line or in a log. Without a certificate the build SHALL warn that the release is not signed.

#### Scenario: Tampered executable
- **WHEN** the signing test workflow changes a byte of a signed `dtrack-mcp.exe`
- **THEN** `Test-ReleaseSignatures.ps1` fails and names the file

#### Scenario: Regular release without certificate
- **WHEN** a tag without pre-release suffix is pushed and `SIGNING_PFX_BASE64` is missing
- **THEN** the release workflow fails with "SIGNING_PFX_BASE64 is missing: regular releases must be signed."

### Requirement: Checksums
The build SHALL write `SHA256SUMS.txt` with the SHA-256 of every release file.

#### Scenario: Verify a download
- **WHEN** a user hashes the downloaded setup
- **THEN** the hash matches its line in `SHA256SUMS.txt`

### Requirement: Licence check
`python3 build/check-licenses.py DTrackMcp.sln` SHALL fail when a direct or transitive NuGet dependency is licensed under GPL or AGPL, and CI MUST run it.

#### Scenario: GPL dependency added
- **WHEN** a package under GPL is referenced
- **THEN** the licence check exits non-zero and names the package

### Requirement: CI and release workflows
CI SHALL build and run the unit and simulator end-to-end tests on Windows and Linux, run the licence check and `openspec validate --all --strict` on every push to `main` and every pull request. A tag `v<major>.<minor>.<patch>[-pre]` SHALL build, test, sign and publish a GitHub release with the required files and fail when one is missing.

#### Scenario: Release tag
- **WHEN** tag `v1.2.0` is pushed
- **THEN** the release workflow publishes the setup, portable zip, manual, checksums and update files as GitHub release assets

#### Scenario: Invalid tag
- **WHEN** the workflow is started for tag `release-1`
- **THEN** it fails with "Invalid tag: release-1"

### Requirement: Nightly real-server tests
A nightly and on-demand integration workflow SHALL run `RealServerTests` against the Dependency-Track 5.x test instance named by the secrets `DTRACKMCP_REAL_URL` and `DTRACKMCP_REAL_KEY`, and MUST skip the job when they are not set. The tests MUST only read.

#### Scenario: Secrets not set
- **WHEN** the integration workflow runs without `DTRACKMCP_REAL_URL`
- **THEN** it prints "No test instance configured (secrets DTRACKMCP_REAL_URL, DTRACKMCP_REAL_KEY) – skipping." and runs no test

### Requirement: Repository protection
`build/Setup-Repository.ps1` SHALL configure the public repository like AzDO MCP: ruleset "main protection" on the default branch (no deletion, no force push, pull request required, squash merge only, required checks "Build and test (Windows)" and "OpenSpec validate", bypass only for the admin role), secret scanning with push protection, vulnerability alerts, automated security fixes and private vulnerability reporting. It MUST read every setting back.

#### Scenario: Verify only
- **WHEN** `build/Setup-Repository.ps1 -VerifyOnly` runs
- **THEN** it changes nothing and reports every setting that differs

### Requirement: Signing certificate setup
`build/Setup-Repository.ps1` SHALL create the self-signed code-signing certificate "CN=DTrack MCP Manager" when none is valid for at least 30 more days, store it as the Actions secrets `SIGNING_PFX_BASE64` and `SIGNING_PFX_PASSWORD` and write the public part to `build/signing/DTrackMcp.cer`. Secrets MUST NOT appear on the command line, in the log or in the repository.

#### Scenario: Certificate exists
- **WHEN** a valid certificate "CN=DTrack MCP Manager" is in `Cert:\CurrentUser\My`
- **THEN** the script reuses it instead of creating a new one
