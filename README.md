# Planstash

One local list of the Markdown plans scattered across your repositories, shared with desktop agents over a local MCP server.

Status: core, CLI, MCP and a first Avalonia desktop window. It watches tracked folders while open, stays in the menu bar / notification area when minimized or closed (quit from that icon), and speaks Chinese (Simplified and Traditional), Dutch, English, French, German, Hindi, Indonesian, Italian, Japanese, Korean, Polish, Portuguese, Russian, Spanish, Turkish, Ukrainian and Vietnamese (to add a language, add `src/Planstash.Desktop/Resources/Strings.<code>.resx` and list it in `Localizer.Languages`). Settings (⌘, or Ctrl+,) cover appearance, language, automatic scanning, tracked folders and the agent configuration. No terminal UI or pre-tracking preview yet. The MVP plan lives in the `Plans` repository.

## Layout and conventions

```
src/Planstash.Core      Models, Abstractions (interfaces), Services, Scanning, Data, DependencyInjection
src/Planstash.Cli       Commands, Mcp
src/Planstash.Desktop   Views, ViewModels, Controls, Services, Abstractions, Localization, Resources
tests/Planstash.Tests
```

- One type per file; namespaces follow folders. Consumers depend on interfaces and are composed with `Microsoft.Extensions.DependencyInjection`.
- Shared build settings are in `Directory.Build.props` (warnings are errors, .NET analyzers on), package versions in `Directory.Packages.props`, style in `.editorconfig`. Check style with `dotnet format --verify-no-changes`.

Data access is Entity Framework Core over SQLite; only the SQLite provider is supported. Provider-specific code (backups, versioning) is under `Data/Sqlite` and `Backups`. A schema change is a migration:

```bash
dotnet tool restore
```

```bash
dotnet ef migrations add <Name> --project src/Planstash.Core --output-dir Data/Migrations
```

## Build and test

```bash
dotnet test
```

```bash
dotnet publish src/Planstash.Cli -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/osx-arm64
```

## Desktop app

```bash
dotnet run --project src/Planstash.Desktop
```

macOS bundle with the MCP binary inside (`artifacts/Planstash.app`):

```bash
sh scripts/package-macos.sh
```

## Use

```
planstash scan <folder>
planstash list [--status <status>] [--query <text>]
planstash set-status <PL-id> <status> [--note <text>]
planstash tui
planstash mcp
```

The catalog is stored in `~/Library/Application Support/Planstash/planstash.db` (`%LOCALAPPDATA%\Planstash` on Windows). Set `PLANSTASH_DB` to use another file. Scanning never writes into a scanned folder.

## Finding the plans of the current project

`list_plans` accepts `path`: an agent passes its working folder and gets the plans of the tracked repository containing it. A Git worktree counts as its main checkout.

## Activity

The app's **Activity** window opens on each repository's standing (open, in progress, stuck, blocked, last activity, who is working; click to filter the list), and also shows what was started and closed today, in 7 or 30 days, work that looks stuck, activity per agent, and a filterable list of recent actions. Removing a folder hides its plans but keeps their history. Agent names are self-reported.

## Choosing what is tracked

Adding a folder first shows its repositories and Markdown files; common plan locations are ticked. Per repository you can untick files, add include or exclude patterns (`*`, `**`, `?`; exclude wins) or leave it out. Worktrees and submodules start unticked. Reopen from **Settings > Folders > Rules**. A file the rules leave out is hidden with its history.

The list shows checklist progress (`7/12`) and search also looks inside plan text. Files are only read.

## Dependencies, priority and groups

A plan can wait for others, also across repositories (a screen waiting for its API). Until they are finished it shows as blocked; that is a warning, not a lock, and cycles are refused. `get_plan` carries what the finished work left behind (closing note, handoff, branch, commit). Plans can be marked high priority and grouped (`Payment flow 1/2`). Set them in the **Relations** tab or with `link_plans` and `set_plan_details`. Nothing is written into repositories.

## Limits and retention

`get_plan` returns up to 20,000 characters (`offset` reads the rest) and leaves reads out unless asked. Reads are kept for 90 days; status history and notes are kept. The last five copies of each agent settings file are kept.

## Triage and quick notes

**Triage** walks through plans with no status, or open and untouched for 30 days, one at a time: still open, closed, cancelled or later. A quick note window opens from the tray icon or with Control+Option+N (Ctrl+Alt+N on Windows) while the app runs; its first line becomes a new plan's title.

## Checking an installation

```bash
planstash doctor
```

It reports OK, WARN or FAIL for the catalog, the installed MCP binary, agent settings and tracked folders, with a suggestion, and changes nothing. `--fix` only refreshes the installed binary; `--json` for scripts. Exit code 1 means something failed. `planstash --version` prints the version, set once in `Directory.Build.props`, and the catalog schema.

## Updates and releases

The app asks GitHub's release API whether a newer version exists: daily by default, or at startup, weekly or never (**Settings > General**), and only tells you; nothing is downloaded. GitHub sees your IP address and a `planstash/<version>` User-Agent. `PLANSTASH_NO_UPDATE_CHECK=1` turns automatic checks off. `planstash doctor --online` checks once. While the repository is private the check finds nothing.

To release: set `<Version>` in `Directory.Build.props`, then push a matching `v<version>` tag. The workflow builds macOS (arm64) and Windows (x64) archives with `SHA256SUMS.txt` and opens a **draft** release for you to publish. macOS builds are signed with a Developer ID only when the signing secrets exist; otherwise ad hoc.

## Lost files

A moved file with unchanged content keeps its plan. Otherwise the old plan shows under **Missing files**; select it and link it to the newly found file. It keeps its id, history and notes.

## In the terminal

`planstash tui` lists plans with the selected one beside them. Keys: `o` open, `p` in progress, `c` closed, `x` cancelled, `f` cycle the status filter, `/` search (titles and text), `r` reload, `q` quit.

## Backups

The catalog (`planstash.db`) is copied to `backups/` next to it: daily, before a schema upgrade, before a restore, and when you ask. Daily keeps 7, before-restore 5, before-upgrade 3; manual copies are kept. Repository files and window preferences are not included. Restore in **Settings > Backups** or:

```bash
planstash backup list
```

```bash
planstash backup restore <name>
```

## Handing work from one agent to another

An agent claims a plan (`claim_plan`), leaves notes (`add_plan_note`) and releases it with a handoff (`release_plan`). The next agent sees the claim and the last handoff first in `get_plan`. A claim expires after two hours without a note (adjustable), then shows as stale. The user can release any claim in the app.

A claim is advisory: it guards writes to Planstash, not the files an agent edits. The server sends the routine as MCP instructions; the lines under Settings > Agents can be added to a repository's `AGENTS.md` or `CLAUDE.md`. Nothing is written into your repositories.

## Connect an agent

In the app, **Settings > Agents** adds or removes Planstash in Codex (also used by the ChatGPT desktop app), Claude Desktop, Claude Code, Antigravity and Gemini CLI. It shows what will be written first, backs up the file, keeps other settings and leaves files it cannot edit safely alone. The command line binary is copied to `~/Library/Application Support/Planstash/bin` and kept up to date when the app starts. Web and phone chats cannot reach a local server.

By hand:

Use the absolute path of the published binary.

Claude Desktop, `claude_desktop_config.json`:

```json
{ "mcpServers": { "planstash": { "command": "/absolute/path/to/planstash", "args": ["mcp"] } } }
```

Codex, `~/.codex/config.toml`:

```toml
[mcp_servers.planstash]
command = "/absolute/path/to/planstash"
args = ["mcp"]
```
