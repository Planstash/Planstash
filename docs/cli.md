# Command line reference

The `planstash` binary works on the same catalog as the desktop app. From a source checkout, replace `planstash` with `dotnet run --project src/Planstash.Cli --`.

| Command | Purpose |
| --- | --- |
| [`scan <folder>`](#scan) | Track a folder and read its plans |
| [`list`](#list) | List plans |
| [`next`](#next) | Show what to work on next |
| [`stale`](#stale) | List plans the code has moved past |
| [`conflicts`](#conflicts) | List claimed plans that change the same files |
| [`set-status`](#set-status) | Change a plan's status |
| [`answer`](#answer) | Answer a question an agent asked |
| [`verify`](#verify) | Run a plan's definition-of-done command |
| [`priority`](#priority) | Change a plan's priority |
| [`split`](#split) | Split a plan into one plan per section under a heading |
| [`tag`](#tag) | Add and remove tags |
| [`archive-after`](#archive-after) | Set when finished plans are archived |
| [`backup`](#backup) | Create, list and restore catalog backups |
| [`profile`](#profile) | Limit what agent connections see and change |
| [`tui`](#tui) | Interactive terminal list |
| [`mcp`](#mcp) | Run the MCP server over stdio |
| [`doctor`](#doctor) | Check an installation |
| `--version` | Print the version and catalog schema |

Exit codes: `0` success, `1` the command failed, `2` the arguments were not understood, such as an unknown option (the usage text is printed).

## scan

```text
planstash scan <folder>
```

Finds the repositories under `<folder>` (up to 5 levels deep), reads their plan files and prints how many were added, updated, moved or missing. Problems go to standard error; the exit code is `1` if the scan did not complete. Nothing is written into the folder.

## list

```text
planstash list [--status <status>] [--query <text>] [--priority <priority>] [--group <name>] [--tag <tag>]... [--archived] [--waiting]
```

| Option | Value |
| --- | --- |
| `--status` | `open`, `in_progress`, `closed`, `cancelled` or `unknown` |
| `--query` | Searches title, repository name, path and plan text |
| `--priority` | `normal` or `high` |
| `--group` | Only the plans of this group |
| `--tag` | Only the plans with this tag; repeat it to require several |
| `--archived` | Only the archive |
| `--waiting` | Only the plans waiting for your answer |

Columns: id, status, priority, repository, title. Unfinished high priority plans come first, then the newest. Archived plans are left out unless `--query` or `--archived` is given.

## decisions

```text
planstash decisions [--repo <id or folder>] [--query <text>] [--state active|superseded|all]
```

The decisions agents recorded with `add_plan_note` and kind `decision`, newest first. Each entry has the plan id, date, repository, agent and plan title, with the decision text below it. `--repo` takes a repository id or a folder inside it. Superseded decisions are left out unless `--state` says otherwise; the Activity window's Decisions tab marks them.

## standup

```text
planstash standup [--since 24h|7d|<date>] [--repo <folder>] [--json]
```

What closed, opened, is in progress, stuck (claim expired, or nothing for a week) and blocked, grouped by repository. `--since` takes a span such as `24h` or `7d`, or a local date such as `2026-12-14`; the default is `24h`. `--repo` keeps to the repository containing the folder. Markdown by default; `--json` prints the same report. Read only.

## next

```text
planstash next [--path <folder>] [--limit <n>]
```

Plans nobody holds, nothing blocks and no open question holds up: open ones, and work in progress that was released or whose claim expired. High priority comes first, then handed over work, then what unblocks most, then the oldest. `--path` keeps to the repository containing the folder; `--limit` is 1-20, default 5.

## agents

```text
planstash agents --stats [--days <n>] [--json]
```

A scorecard per agent name for the last `--days` days (default 7, 1-366): plans closed, closures reopened later, handoffs left, short handoffs (the same rule `release_plan` uses), stale claims (ended without a handoff from their holder, or still past their expiry) and the median time from claim to close. Agent names are self-reported by each client, so the figures show what each name recorded. `--json` prints the same figures as an object with `agents`.

## stale

```text
planstash stale
```

Open and in-progress plans that may be outdated: two or more of the repository paths they name are missing, or four or more are missing or changed since the plan was last edited. Each is followed by its counts and the paths, up to ten of each. Changes are the commits on the checked-out branch of the plan's repository. Nothing is written.

## conflicts

```text
planstash conflicts
```

Pairs of claimed plans in one repository whose work changed the same files since their claims, committed or uncommitted. Each pair names both plans and their agents, then up to 10 shared files.

## priority

```text
planstash priority <PL-id> normal|high
```

## split

```text
planstash split <PL-id> --by-heading 1-6 [--group <name>] [--chain]
```

Makes one plan per section under the headings of that level (`--by-heading 2` for `##`), each with the section's text and the heading as its title. The new plans and the source go in one group: `--group` names it, otherwise the source's group or one named after the source. `--chain` makes each plan wait for the one before it. A note on the source lists the new plans. The source file is not changed. Text before the first heading stays with the source only.

## answer

```text
planstash answer <PL-id> <text> [--question <number>]
```

Answers the oldest open question of the plan, or the one with `--question`. The plan stops waiting once no question is open.

```bash
planstash answer PL-5 "Keep the old endpoint until v2."
```

## set-status

```text
planstash set-status <PL-id> <status> [--note <text>]
```

`<status>` is `open`, `in_progress`, `closed` or `cancelled`.

```bash
planstash set-status PL-5 closed --note "Shipped"
```

## verify

```text
planstash verify <PL-id> [--set <command> | --clear]
```

Runs the plan's `verify:` command in its repository folder and records whether it passed, its exit code, how long it took and the end of its output. It exits with 0 when the command passed and 1 otherwise. A command that runs longer than 10 minutes is stopped and counts as failed.

A file plan declares its command in the front matter of the file:

```markdown
---
title: Login page
verify: dotnet test tests/Login
---
```

A plan saved in Planstash has no file, so store its command with `--set`; `--clear` removes it. A stored command takes precedence over a `verify:` line in the plan's text.

```bash
planstash verify PL-5
planstash verify PL-7 --set "npm test"
```

Agents cannot run the command through MCP. `set_plan_status` and `release_plan` with `closed` warn when the last run is missing, failed or older than the plan's last change, or ran another command.

## archive-after

```text
planstash archive-after [<days>]
```

Plans closed or cancelled that many days ago are archived: they leave the lists but searching still finds them. The default is 30, at most 3650, and `0` never archives. Without `<days>` it prints the current value, which the app and agents share. A file that was already finished when first scanned counts from when it was last written.

## tag

```text
planstash tag <PL-id> +<tag>|-<tag>...
```

```bash
planstash tag PL-5 +backend -draft
```

## backup

```text
planstash backup create [--to <file>]
planstash backup list
planstash backup restore <file or name> [--yes]
```

`restore` replaces the catalog after backing up the current one. It asks you to type `yes`; scripts must pass `--yes`.

## profile

```bash
planstash profile set web-work --access work --repo ~/code/web
```

```bash
planstash profile default web-work
```

`profile set <name> --access read|work|manage` creates or replaces a [profile](mcp.md#profiles). Add `--repo <folder>` for each repository, `--unassigned` for plans without one, or `--all-repos`. `profile list` shows them, `profile default <name>|none` chooses the one for connections that name none, and `profile delete <name>` removes one.

## tui

```text
planstash tui
```

Needs an interactive terminal.

| Key | Action |
| --- | --- |
| `o` `p` `c` `x` | Set open, in progress, closed, cancelled |
| `h` | Toggle high priority |
| `H` | Show only high priority |
| `t` | Add and remove tags, typed as `backend -draft` |
| `f` | Cycle the status filter, including the archive |
| `/` | Search titles, tags and text |
| `r` | Reload |
| `q`, `Esc` | Quit |

## mcp

```text
planstash mcp [--profile <name>]
```

Started by an MCP client, not by hand. Standard output carries only the protocol; diagnostics go to standard error. See the [MCP reference](mcp.md).

## doctor

```text
planstash doctor [--fix] [--online] [--json]
```

Reports `OK`, `WARN` or `FAIL` for the catalog, the installed MCP binary, agent settings and tracked folders. It works even when the catalog does not open.

| Option | Effect |
| --- | --- |
| `--fix` | Refreshes the installed binary, and nothing else. Run it from the `planstash` binary itself. |
| `--online` | Also asks GitHub for a newer release. |
| `--json` | Machine readable output. |

Exit code `1` means at least one check failed; warnings do not change the exit code.
