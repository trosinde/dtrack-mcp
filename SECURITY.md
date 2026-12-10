# Security policy

Please report vulnerabilities confidentially through
[GitHub Security Advisories](https://github.com/trosinde/dtrack-mcp/security/advisories/new)
(“Report a vulnerability”). Please do not open a public issue.

Do not copy real API keys, server URLs or customer data into the report; placeholders are enough.

You will get an answer as soon as the maintainer has reviewed the report.

## Release signature

Releases are signed with the self-signed certificate `CN=DTrack MCP Manager`. `build/Setup-Repository.ps1`
creates it once and writes the public part to `build/signing/DTrackMcp.cer`; its SHA-1 thumbprint is listed
here as soon as the certificate exists:

- SHA-1 thumbprint: *not created yet*
