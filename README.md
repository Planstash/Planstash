# Planstash

One local list of the Markdown plans scattered across your repositories, shared with desktop agents over a local MCP server.

Status: core, CLI, MCP and a first Avalonia desktop window. It watches tracked folders while open, stays in the menu bar / notification area when minimized or closed (quit from that icon), and speaks Turkish and English (to add a language, add `src/Planstash.Desktop/Resources/Strings.<code>.resx` and list it in `Localizer.Languages`). Settings (⌘, or Ctrl+,) cover appearance, language, automatic scanning, tracked folders and the agent configuration. No terminal UI or pre-tracking preview yet. The MVP plan lives in the `Plans` repository.

## Layout and conventions

```
src/Planstash.Core      Models, Abstractions (interfaces), Services, Scanning, Data, DependencyInjection
src/Planstash.Cli       Commands, Mcp
src/Planstash.Desktop   Views, ViewModels, Controls, Services, Abstractions, Localization, Resources
tests/Planstash.Tests
```

- One type per file; namespaces follow folders. Consumers depend on interfaces and are composed with `Microsoft.Extensions.DependencyInjection`.
- Shared build settings are in `Directory.Build.props` (warnings are errors, .NET analyzers on), package versions in `Directory.Packages.props`, style in `.editorconfig`. Check style with `dotnet format --verify-no-changes`.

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
planstash mcp
```

The catalog is stored in `~/Library/Application Support/Planstash/planstash.db` (`%LOCALAPPDATA%\Planstash` on Windows). Set `PLANSTASH_DB` to use another file. Scanning never writes into a scanned folder.

## Connect an agent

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
