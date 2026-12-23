# Changelog

Notable changes are listed here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org).

## [Unreleased]

## [0.3.0] - 2026-12-23

### Added

- Edit the title and text of a plan saved in Planstash with **Edit** in its detail. If an agent changed the plan in the meantime, you are told before your text replaces it. File plans keep **Open in editor**.
- Delete plans saved in Planstash, or whose file is missing, one or several at a time and after a confirmation. Agents cannot delete plans.
- Keyboard shortcuts for new, search, edit, status, copy link, delete and scan; the [user guide](docs/user-guide.md#keyboard-shortcuts) lists them.
- The right-click menu of the list sets every status, edits, opens, splits, exports, deletes and copies a link or ID, also for several plans where that makes sense.

### Changed

- More plans are found by default: `plans/`, `.plans/`, `.planning/` and `.local-planning/` at any depth (such as `.claude/plans/` and `.cursor/plans/`), plan files in nested `docs/` and in `specs/`, and `plan.md` or `*.plan.md` anywhere. A tracked folder that is itself named `plans`, such as `~/.claude/plans`, counts as a whole. The next scan adds them to repositories you already track; leave files out under **Settings > Folders > Rules…**.
- A simpler plan detail: the notes, relations and history below the text open when you need them and show how many entries they hold, what needs you comes first above the text, and split, export and delete are in the **⋯** menu. The title of a plan is shown when its text does not have it. The output of a check that passed is folded.

### Fixed

- The texts of the verify check were mixed up between Turkish, Russian and Ukrainian.

## [0.2.0] - 2026-12-23

### Added

- Before a plan is saved, the new plan window and quick note list open plans that look alike and let you edit one instead. `save_plan` reports them as `similar_plans` with a hint; `if_similar: "reject"` saves nothing and returns `duplicate_suspected`. The comparison is local.
- Split a large plan into one plan per level 2 section: **Split by headings** in a plan's detail (with a preview to pick sections), `planstash split PL-<n> --by-heading 2`, or `split_plan` for agents. The new plans and the source share a group; `--chain` or `chain` makes each wait for the one before. The source file is not changed, and a repeated `request_id` does not make the plans twice.
- Agents can ask you a question with `ask_user`. The plan shows as **Waiting for you** until you answer in its detail or with `planstash answer`; the answer, with who and when, is what the next agent reads in `get_plan`. Filter waiting plans in the sidebar, with `planstash list --waiting` or `list_plans` with `waiting`. A new plan question sends a desktop notification.
- `planstash standup`, the `standup_summary` MCP tool and **Copy standup** in the activity window: what closed, opened, is in progress, stuck or blocked since yesterday (or `--since`), grouped by repository. Read only.
- A definition-of-done check: a plan declares `verify: <command>` in its front matter (or gets one stored with `planstash verify --set`). `planstash verify PL-<n>` runs it in the plan's repository folder with a 10-minute timeout and keeps the result. The desktop plan detail shows the last run and a **Run check** button that asks first. `get_plan` shows the command and last result; closing a plan whose check is missing, failed or older than its last change returns a warning. Agents never run the command.
- Optional bug fix, feature, migration and research templates, each with a checklist and acceptance criteria, in the new plan window and `save_plan`.
- A dependency graph of a group, a repository or every plan, highlighting the plan that blocks the most others.
- Plans closed or cancelled for 30 days leave the default lists for an archive with its own filter (sidebar, terminal UI `f`, `planstash list --archived`, `list_plans` with `archived`). Searching still finds them. Change the age or turn it off in **Settings > General** or with `planstash archive-after`.
- `get_plan` with `resume` set to true also returns what to pick up: recent progress and decision notes, the commits and changed files of the claimed branch or worktree (read from Git, capped), the handoffs of the plans it waits for, and the text changed since that agent last read the plan. A released plan's handoff keeps the branch and commit of its claim.
- Profiles limit which repositories an agent connection sees and whether it may read, work on or manage plans. Set them in **Settings > Profiles** or with `planstash profile`. They are not authentication or a security boundary.
- Unfinished high priority plans come first in every list. Filter by priority in the sidebar, the terminal UI (`h`, `H`), `planstash list --priority` and `list_plans`, and set it with `planstash priority`.
- The claim banner shows the time of the last commit on the claimed branch or worktree, and marks a claim with no commit for 2 days.
- MCP prompts to take over a plan, write a handoff and create a plan for the current repository.
- `next_plan` and `planstash next` show the plans nobody holds and nothing blocks, best first.
- Claims that change the same files warn each other: `claim_plan` and `get_plan` list them under `conflicts`, the plan window shows a warning, the Activity window marks the repository, and `planstash conflicts` lists every overlap. The files are what each claimed work changed since its claim, committed or not. Git is only read, with a short time limit, and answers are kept until the next scan.
- Free tags on plans: filter by them in the sidebar, the terminal UI, `planstash list --tag` and `list_plans`, and set them in the app, with `planstash tag` or `set_plan_details`.
- `release_plan` warns when the handoff note is too short to say what was done, where it stopped and what is next.
- **Show changes** in a plan's detail shows the lines that changed since an agent last read it. The last 10 texts of each plan are kept.
- Open and in-progress plans that name repository paths show **May be outdated** when two of those files are gone, or four were gone or changed since the plan was last edited. The plan's detail lists them. `planstash stale` and `list_plans` with `stale_only` list these plans, and `get_plan` returns their counts and paths.
- Decisions: the notes agents record with kind `decision` are collected per repository, newest first, in the Activity window's **Decisions** tab, with search and a filter for superseded ones. Mark one as superseded (hidden by default). Also `list_decisions` and `planstash decisions`.
- Start at login, hidden behind the tray icon (macOS and Windows).
- Desktop notifications when an agent releases a plan, a plan stops being blocked or a claim goes stale (macOS and Windows). Turn them off in Settings. On macOS they show the Planstash name and icon and need your permission once.
- Opening the app again shows the running one instead of starting a second copy.
- `planstash://plan/PL-<n>` links open the desktop app on that plan (macOS app and Windows installer).
- A scorecard per agent name in the Activity window and `planstash agents --stats [--days <n>] [--json]`: plans closed, closures reopened later, handoffs and short handoffs, stale claims and median claim-to-close time, for today, 7 or 30 days. Names are self-reported.

### Fixed

- The verify check runs only the command you confirmed. If the plan declares another one by then, nothing runs. A run of an earlier command counts as out of date.
- A verify command that leaves a program running in the background no longer holds the result until that program ends.
- Git and other programs started by the MCP server no longer share its input stream.
- The new plan window stays open with your text when the plan cannot be saved, and a saved plan is shown even when a filter would hide it.
- The plan detail fits the smallest window: the path stays on one line, and the notices scroll with the text instead of covering the tabs.
- `next_plan` and `planstash next` leave out plans that wait for your answer. A closed or cancelled plan no longer shows as waiting for you, and takes no new questions.
- Opening a plan from a link, the graph or the Activity window works while **Waiting for you** is on.
- Changes that keep coming in a tracked folder no longer postpone the scan.
- The desktop search finds a plan by its id, such as `PL-12`.
- `list`, `next`, `decisions`, `stale`, `conflicts`, `set-status` and `answer` refuse unknown options instead of ignoring them.
- **Settings > Agents** lists every MCP tool.

## [0.1.1] - 2026-12-08

### Changed

- The "Missing files" filter is shown only when a file is missing, says when it is active and is left by choosing a status.
- The "Agent access" tab is now called "Agent reads" and says when no agent has read the plan.

## [0.1.0] - 2026-12-08

First version.

### Added

- Desktop app for macOS and Windows, command line, terminal UI and local MCP server over one SQLite catalog.
- Folder tracking with preview, include and exclude rules and automatic rescanning.
- Claims and handoff notes, dependencies, priority and groups.
- Activity, triage and quick notes, with a configurable system-wide shortcut.
- Backups and restore, `planstash doctor` and update notifications.
- Interface in 18 languages.
- Unexpected errors can be reported as a prefilled GitHub issue.
- `planstash` can be added to the PATH: a button in Settings on macOS, an option in the Windows installer.
