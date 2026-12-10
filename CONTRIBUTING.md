# Contributing

Thanks for your interest! This project has a single maintainer (@trosinde).
Contributions are welcome as pull requests. Only the maintainer can push to `main` and merge.

By contributing you agree that your contribution is licensed under the project's [MIT license](LICENSE).

## How to

1. Fork the repository and create a branch from `main`.
2. Make your change and add or adjust tests for it. If behaviour changes, read and update the spec under
   `openspec/` first.
3. Run the tests locally (.NET SDK as in `global.json`):
   `dotnet run --project tests/DTrackMcp.Tests -c Release`
4. Run the end-to-end tests against the simulator:
   `dotnet run --project tests/DTrackMcp.IntegrationTests -c Release`
5. Check the specs: `npx @fission-ai/openspec@1.17.0 validate --all --strict`
6. Open a pull request against `main`.

No real server URLs, names, customer data or API keys in code, tests, docs or commits. Use placeholders
such as `https://dtrack.example.local` and “Max Muster”.

## What happens next

- CI runs automatically for your pull request. For brand-new GitHub accounts the maintainer has to
  approve the first run.
- The pull request is **reviewed only once all required checks are green**
  (`Build and test (Windows)` and `OpenSpec validate`). If a check fails, fix it with another push to
  the same branch.
- The maintainer decides whether and when to merge. Pull requests are squash-merged.

## Reporting vulnerabilities

Please do not open public issues for vulnerabilities. See [SECURITY.md](SECURITY.md).
