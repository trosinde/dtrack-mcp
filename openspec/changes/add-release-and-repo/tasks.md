# Tasks

## 1. Packaging

- [x] 1.1 `build/Build-Release.ps1`: tests, self-contained publish, portable zip without `Update.exe`, Velopack per-user setup, `SHA256SUMS.txt`; verify `pwsh ./build/Build-Release.ps1 -Version 0.0.1-local` on Windows and `.github/workflows/release.yml` (required-files check)
- [x] 1.2 Manual PDF via `build/Build-Manual.ps1` and `build/ManualBuilder` (footer "DTrack MCP Manager – Manual"); verify `pwsh ./build/Build-Manual.ps1` on Windows

## 2. Signing

- [x] 2.1 Sign with PFX or thumbprint, certificate removed afterwards, unsigned prerelease only with warning; verify `.github/workflows/release.yml` and `.github/workflows/signing-test.yml` ("Signed build (must pass)")
- [x] 2.2 `build/Test-ReleaseSignatures.ps1` checks setup, full package and portable zip; verify `.github/workflows/signing-test.yml` ("Tampered executables (must fail and name the file)")

## 3. Licences

- [x] 3.1 `build/check-licenses.py` fails on GPL/AGPL; verify `python3 build/check-licenses.py DTrackMcp.sln` (job "Core tests (Linux) and licences" in `ci.yml`)

## 4. Workflows

- [x] 4.1 `ci.yml`: Windows and Linux build and tests, licence check, OpenSpec validate; verify a pull request shows the checks "Build and test (Windows)" and "OpenSpec validate"
- [x] 4.2 `release.yml` on tags `v*.*.*`; verify a prerelease tag such as `v0.1.0-rc.1` produces a GitHub release with all required assets
- [x] 4.3 `integration.yml` nightly against the test instance from the secrets `DTRACKMCP_REAL_URL` / `DTRACKMCP_REAL_KEY`, skipped without them; verify `RealServerTests.Connection_test_detects_the_server`, `RealServerTests.Read_tools_end_to_end` in a manual workflow run
- [x] 4.4 `screenshots.yml` renders the Manager views with `tools/Screenshots`; verify a manual run of the workflow
- [x] 4.5 Dependabot for GitHub Actions; verify `.github/dependabot.yml` review

## 5. Repository

- [ ] 5.1 `build/Setup-Repository.ps1`: options, security features, ruleset "main protection", certificate "CN=DTrack MCP Manager" as secrets, `build/signing/DTrackMcp.cer`; verify `pwsh ./build/Setup-Repository.ps1 -VerifyOnly` reports no difference – open: not run yet (`build/signing/DTrackMcp.cer` does not exist)
- [x] 5.2 No SonarQube leftovers in `build/` and `.github/`; verify `grep -rni sonar build .github` finds nothing
