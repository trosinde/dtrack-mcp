# Tasks

## 1. Client setup

- [x] 1.1 `ClientKind.CopilotCli`: config path, entry, command, write, detect, CLI lookup, prompt (D2). Verify: `ClientSetupFamilyTests.Copilot_cli_*`
- [x] 1.2 `ClientKind.OpenCode` with format 1.x/2.x: detect, write into the detected level, duplicate check, status detail (D3). Verify: `ClientSetupFamilyTests.Opencode_*`, `ClientPromptTests.Opencode_servers_block_is_valid_and_duplicate_is_flagged`
- [x] 1.3 OpenCode in WSL: path conversion, entry, prompt (D4). Verify: `ClientSetupFamilyTests.Wsl_*`
- [x] 1.4 Prompt texts, targets and test question (D6). Verify: `ClientPromptTests`
- [x] 1.5 "Remove" for Copilot CLI and OpenCode on Windows (D7). Verify: `ClientSetupFamilyTests.Remove_*`

## 2. Page

- [x] 2.1 `ToolCard` with CLI/Desktop toggle, `ClientsViewModel.Tools`, OpenCode Desktop side, folded prompt, test question per side (D1, D5, D6). Verify: `ClientSetupFamilyTests.Page_*`
- [x] 2.2 `ClientsView.xaml` after `docs/design/ClientsTools.dc.html`. Verify: CI build (Windows), screenshot `clients.png` from `tools/Screenshots`
- [x] 2.3 Overview lists all five clients. Verify: `ClientSetupFamilyTests.Overview_lists_all_clients`

## 3. Docs

- [x] 3.1 Manual chapters 05-mcp-clients and 09-messages-and-troubleshooting, client lists in README, 01, 02, 11 and index. Verify: `pwsh ./build/Build-Manual.ps1 -SkipPdf`
- [x] 3.2 Render the screenshots with the workflow `screenshots.yml` and commit the changed ones. Verify: visual check against the artboard
- [x] 3.3 `npx @fission-ai/openspec@1.17.0 validate --all --strict`
- [ ] 3.4 Try Copilot CLI and OpenCode 1.x/2.x on a real machine (owner)
