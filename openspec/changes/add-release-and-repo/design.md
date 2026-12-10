# Design

## Decisions

**One script locally and in CI.** `Build-Release.ps1` does every step and fails on the first error; the release
workflow only prepares the certificate and calls it.

**Install without admin.** Velopack packs a per-user setup (`DTrackMcp-win-Setup.exe`, install root
`%LOCALAPPDATA%\DTrackMcp\`, Start menu shortcut). The portable ZIP is the plain publish folder without `Update.exe`,
so the Manager turns updates off there. Velopack's own portable zip is deleted.

**Signing.** The PFX comes from the Actions secrets `SIGNING_PFX_BASE64` and `SIGNING_PFX_PASSWORD`, is imported into
`Cert:\CurrentUser\My` only for the build and removed afterwards; the password is a SecureString and never on a
command line. A self-signed certificate is trusted only on the ephemeral runner. Regular releases must be signed;
a prerelease may be unsigned with a warning.

**Repository.** `Setup-Repository.ps1` is idempotent and reads every setting back. Required checks:
"Build and test (Windows)" and "OpenSpec validate"; squash merge only.

**Real-server tests.** `integration.yml` runs `RealServerTests` nightly and on demand against a test instance
named by the secrets `DTRACKMCP_REAL_URL` and `DTRACKMCP_REAL_KEY` (read-only key); without them the job is skipped.
The tests only read.
