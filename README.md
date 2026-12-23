<div align="center">

<img src="src/Planstash.Desktop/Assets/icon.png" width="96" alt="Planstash icon">

# Planstash

**Every Markdown plan in your repositories, in one local list that your coding agents share.**

[![CI](https://github.com/Planstash/Planstash/actions/workflows/ci.yml/badge.svg)](https://github.com/Planstash/Planstash/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![.NET 11](https://img.shields.io/badge/.NET-11-512BD4)
![Platforms](https://img.shields.io/badge/platform-macOS%20%7C%20Windows-lightgrey)

[Features](#features) · [Install](#install) · [Quick start](#quick-start) · [Agents](#connect-your-agents) · [CLI](docs/cli.md) · [MCP](docs/mcp.md) · [User guide](docs/user-guide.md)

</div>

<img src="docs/images/main-dark.png" alt="The Planstash window: status, repository, group and tag filters, the plan list, and a plan an agent is working on">

## Why

Plans written with coding agents end up scattered across repositories, and the next session does not know what is done, what is in progress or where someone stopped. Planstash collects them into one catalog on your computer and gives agents a local [MCP](https://modelcontextprotocol.io) server to read them, claim them and hand them over.

- **Local.** No account and no telemetry. The only request it makes on its own is an optional [update check](docs/user-guide.md#updates).
- **Read-only towards your code.** Nothing is ever written into a scanned folder.
- **Agent neutral.** Work can move between Claude, Codex, Gemini and other MCP clients.

## Features

- **One list** with status, repository, group, tag and priority filters, full-text search and checklist progress.
- **Handoffs:** an agent claims a plan, leaves progress notes and releases it with a note for the next one. The claim shows the last commit.
- **What is next:** the plans nobody holds and nothing blocks, best first.
- **Dependencies, priority, groups and tags**, also across repositories, with a dependency graph that shows what blocks the most.
- **Changes to a plan's text** since an agent last read it, and **templates** for new plans.
- **Archive** for plans finished long ago.
- **Agent profiles** that limit which repositories a connection sees and what it may change.
- **`planstash://` links** that open a plan, and **MCP prompts** to take over and hand off.
- **Activity** per repository and agent, including work that looks stuck.
- **Triage** for old or unclassified plans, and a **quick note** shortcut.
- **Backups**, daily and before every upgrade or restore.
- **Starts at login** if you want, quietly in the menu bar or notification area.
- **Notifications** when an agent releases a plan, a plan is unblocked or a claim goes stale.
- **Desktop app, terminal UI, CLI and MCP server** over the same catalog.
- **18 languages:** Chinese (Simplified, Traditional), Dutch, English, French, German, Hindi, Indonesian, Italian, Japanese, Korean, Polish, Portuguese, Russian, Spanish, Turkish, Ukrainian, Vietnamese.

| Activity overview | Repositories |
| --- | --- |
| <img src="docs/images/activity.png" alt="Activity overview: started and closed work, stuck plans and work per agent"> | <img src="docs/images/activity-repositories.png" alt="One card per repository with its status share, working agents and blocked plans"> |
| **Recent actions** | **Triage** |
| <img src="docs/images/activity-actions.png" alt="What agents and you did, grouped by day"> | <img src="docs/images/triage.png" alt="Triage shows one plan at a time with why it is asked about"> |

<img src="docs/images/dependency-graph.png" alt="The dependency graph, with the plan that blocks the most others highlighted">

## Install

| Platform | Download | Install |
| --- | --- | --- |
| macOS 14+ (Apple silicon) | `Planstash-v<version>-osx-arm64.dmg` | Open it and drag Planstash to Applications. |
| Windows (x64) | `Planstash-v<version>-win-x64-setup.exe` | Run it; it installs for your user, without administrator rights. |
| Windows (x64), portable | `Planstash-v<version>-win-x64.zip` | Unpack and run `PlanstashDesktop.exe`. |

The builds are not yet signed and notarized, so the first launch is stopped:

- **macOS:** try to open it, then choose **System Settings > Privacy & Security > Open Anyway**.
- **Windows:** in the SmartScreen dialog choose **More info > Run anyway**.

Downloads are published on the [Releases](https://github.com/Planstash/Planstash/releases) page with `SHA256SUMS.txt`. If there is no release yet, build from source. Linux is not packaged or tested.

### Build from source

You need Git and the [.NET SDK](https://dotnet.microsoft.com/download) 11.0.100 or a later feature band.

```bash
git clone https://github.com/Planstash/Planstash.git
```

```bash
cd Planstash
```

Run the desktop app:

```bash
dotnet run --project src/Planstash.Desktop
```

On macOS, build `artifacts/Planstash.app`, with the command line binary inside, and its disk image:

```bash
sh scripts/package-macos.sh
```

Publish only the command line tool (use `win-x64` on Windows):

```bash
dotnet publish src/Planstash.Cli -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/osx-arm64
```

## Quick start

1. Open Planstash and choose **Add folder…**: the folder that holds your repositories.
2. Review what was found and choose **Start tracking**.
3. Open **Settings > Agents** (⌘, or Ctrl+,) and add Planstash to your agent, then restart the agent.
4. Ask the agent, inside one of those repositories: *"What plans are open here?"*

Or from the terminal. To have the `planstash` command there, choose **Settings > General > Add to PATH** on macOS (it links `/usr/local/bin/planstash`), or keep **Add the planstash command to PATH** ticked in the Windows installer:

```bash
planstash scan ~/code
```

```bash
planstash list --status in_progress
```

```text
PL-5    in_progress shop-api                 Payment endpoints
PL-4    in_progress shop-api                 Rate limiting for public routes
PL-1    in_progress mobile-app               Offline cart
```

## Which files are plans

| Location in a repository | Included |
| --- | --- |
| `plans/`, `.plans/`, `.planning/`, `.local-planning/`, at any depth, such as `.claude/plans/`, `.cursor/plans/` or `packages/web/plans/` | every `.md` file |
| repository root, and `docs/`, `local-docs/` or `specs/` at any depth | `.md` files with the word `plan`, `plans`, `plani` or `planı` in the name |
| anywhere else | `plan.md` and `*.plan.md` |

`README.md`, `AGENTS.md`, files over 2 MiB and the folders `.git`, `node_modules`, `.venv`, `bin`, `obj`, `dist`, `build` are left out. Links are not followed. Below the top level, the folders `vendor`, `third_party`, `Pods`, `site-packages`, `target`, `coverage`, `testdata` and `fixtures` are left out too. You can change this per repository with [include and exclude rules](docs/user-guide.md#choosing-what-is-tracked).

An optional front matter block sets the title and status:

```markdown
---
title: Payment endpoints
status: in_progress
---
```

| Status | Accepted values |
| --- | --- |
| Open | `open`, `todo` |
| In progress | `in_progress`, `doing`, `wip` |
| Closed | `closed`, `done`, `completed` |
| Cancelled | `cancelled`, `canceled`, `abandoned` |

Without a recognised value the status is *unknown*. A status you set in Planstash is kept in the catalog; the file is not changed.

## Connect your agents

**Settings > Agents** adds or removes Planstash in **Codex** (also used by the ChatGPT desktop app), **Claude Desktop**, **Claude Code**, **Antigravity** and **Gemini CLI**. It shows the change first, backs up the settings file and keeps your other settings. Web and phone chats cannot reach a local server.

To set it up by hand, use the absolute path of the `planstash` binary.

Claude Code:

```bash
claude mcp add --scope user planstash -- /absolute/path/to/planstash mcp
```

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

The tools are described in the [MCP reference](docs/mcp.md).

## Data and configuration

| What | macOS | Windows |
| --- | --- | --- |
| Catalog, preferences, backups | `~/Library/Application Support/Planstash/` | `%LOCALAPPDATA%\Planstash\` |
| Installed MCP binary | `bin/` in the same folder | `bin\` in the same folder |

| Environment variable | Effect |
| --- | --- |
| `PLANSTASH_DB` | Use another catalog file. |
| `PLANSTASH_NO_UPDATE_CHECK=1` | Turn automatic update checks off. |
| `CODEX_HOME` | Where the Codex settings are, if not `~/.codex`. |

## Troubleshooting

```bash
planstash doctor
```

It checks the catalog, the installed binary, agent settings and tracked folders, suggests a fix and changes nothing. See [`doctor`](docs/cli.md#doctor).

## Documentation

- [User guide](docs/user-guide.md)
- [Command line reference](docs/cli.md)
- [MCP reference](docs/mcp.md)
- [Contributing and development](CONTRIBUTING.md)
- [Changelog](CHANGELOG.md)
- [Security](SECURITY.md)

## Contributing

Issues and pull requests are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) first, and report vulnerabilities privately as described in [SECURITY.md](SECURITY.md).

## License

[MIT](LICENSE) © 2026 Mehmet Can Kanpolat
