# DTrack MCP Manager – User Manual

**Dependency-Track for your AI assistant – you decide what it may do.**

Manual for users and for IT. It describes how to install DTrack MCP Manager, set up connections to OWASP Dependency-Track 5.x, connect your AI assistant (Claude Code, Claude Desktop, GitHub Copilot CLI, VS Code with GitHub Copilot, OpenCode) and decide which tools the assistant may run without asking, only with your approval or not at all. It also covers all tools, the activity log, the messages and the command line.

<!-- Title page: everything above "## Contents" becomes the title page of the PDF (build/ManualBuilder). The build script adds version and date. -->

## Contents

1. [Overview](01-overview.md) – purpose, how it works, components, the main window, terms
2. [Requirements](02-requirements.md) – Windows, Dependency-Track versions, API key and its permissions, supported clients
3. [Installation](03-installation.md) – setup, portable version, building it yourself, signature, SmartScreen, AppLocker/WDAC
4. [Connections and products](04-connections-and-products.md) – setup wizard, API keys, product tree, rescan and apply, hidden projects
5. [MCP clients](05-mcp-clients.md) – one-click setup, setup prompt, configuration by hand, test question
6. [Permissions and approvals](06-permissions-and-approvals.md) – Allowed / Ask / Blocked on every level of the product tree, writing, approval windows
7. [Tools](07-tools.md) – all tools with parameters, example prompts and example answers
8. [Log and data](08-log-and-data.md) – activity log, write jobs, data folder, what is stored and what is not
9. [Messages and troubleshooting](09-messages-and-troubleshooting.md) – messages of server and Manager with cause and fix
10. [Update and uninstall](10-update-and-uninstall.md) – updates, status in the footer, uninstall
11. [Reference](11-reference.md) – command line, paths, files, `config.json`, environment variables

Pictures: the pictures show the real user interface with sample data. [images/README.md](images/README.md) lists them and how they are made.

Conventions: texts that the software shows are in “quotes”, **bold** (buttons and pages) or in `code`. Values in angle brackets such as `<name>` are to be replaced. All examples use placeholders: the server `https://dtrack.example.local`, the person “Max Muster”, the connection `DTRACK` and the sample portfolio “Atlas / Alpha” (releases 3.0, 3.1, 3.2), “Atlas / Beta”, “Nova / Gamma” and “Lab Secret”. The pictures show the connections `PROD` and `TEST` with the same portfolio.
