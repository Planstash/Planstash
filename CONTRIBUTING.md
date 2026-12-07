# Contributing

## Before you start

Open an issue for anything larger than a small fix, so the approach can be agreed first. Report security problems privately: see [SECURITY.md](SECURITY.md).

## Setup

You need the .NET SDK from [`global.json`](global.json).

```bash
dotnet test
```

```bash
dotnet format --verify-no-changes
```

CI runs both on macOS and Windows. Set `PLANSTASH_DB` to a temporary file when you try changes, so your own catalog stays untouched.

## Layout

```text
src/Planstash.Core      Models, abstractions, services, scanning, data, agent integrations, backups
src/Planstash.Cli       Commands, MCP server, terminal UI
src/Planstash.Desktop   Views, view models, controls, services, localization, resources
tests/Planstash.Tests
scripts                 Packaging
```

## Conventions

- One type per file; namespaces follow folders.
- Consumers depend on interfaces and are composed with `Microsoft.Extensions.DependencyInjection`.
- Warnings are errors and .NET analyzers are on (`Directory.Build.props`); package versions are in `Directory.Packages.props`; style is in `.editorconfig`.
- Planstash never writes into a scanned folder. A change must keep that true.

## Database changes

Data access is Entity Framework Core over SQLite. A schema change is a migration:

```bash
dotnet tool restore
```

```bash
dotnet ef migrations add <Name> --project src/Planstash.Core --output-dir Data/Migrations
```

## Translations

User-facing text lives in `src/Planstash.Desktop/Resources/Strings.resx` (English). A new key must be added to every `Strings.<code>.resx`; a test checks keys and `{0}` placeholders. To add a language, add its `.resx` and list the culture in `Localizer.Languages`. Check that long strings still fit at the minimum window size. Corrections from native speakers are especially welcome.

## Pull requests

- Keep one topic per pull request, with a short imperative commit summary.
- Add or update tests for changed behaviour.
- Update the documentation and [CHANGELOG.md](CHANGELOG.md) when users will notice the change.

## Releasing

Set `<Version>` in `Directory.Build.props`, move the changelog entries under that version, then push a matching `v<version>` tag. The release workflow builds the macOS (arm64) disk image, the Windows (x64) installer ([`scripts/planstash.iss`](scripts/planstash.iss)) and portable archive, with `SHA256SUMS.txt`, and opens a **draft** release for you to publish. macOS builds are signed with a Developer ID only when the signing secrets exist; they are not notarized yet.
