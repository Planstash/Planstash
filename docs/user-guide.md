# User guide

## The window

Closing or minimizing keeps Planstash running behind its menu bar (macOS) or notification area (Windows) icon, and removes it from the Dock or taskbar. Open it again or quit from that icon. While it runs it watches tracked folders for changes. **Settings** (⌘, or Ctrl+,) covers appearance, language, automatic scanning, notifications, tracked folders, agents, backups and update checks.

**Settings > General > Start at login** starts Planstash with your session, behind that icon and without a window. It is off by default and needs the installed app. Opening Planstash while it is running shows its window.

While it runs, Planstash sends a desktop notification when an agent releases a plan, when a plan stops being blocked, when a claim goes stale and when an agent asks you a question. Each is sent once, and what happened before the app started is not reported. Turn them off in **Settings > General**. On macOS they carry Planstash's name and icon, and the system asks for permission before the first one; change the answer in **System Settings > Notifications > Planstash**. Clicking one opens the window. Run from source with `dotnet run`, the app has no bundle, so they appear under **Script Editor** instead. On Windows they are shown through PowerShell and listed under **Windows PowerShell**. Allow notifications for that name if none appear.

## Keyboard shortcuts

Use Cmd on macOS and Ctrl on Windows.

| Keys | Action |
| --- | --- |
| Cmd/Ctrl+N | New plan |
| Cmd/Ctrl+F | Search; ↓ goes on to the list, Esc clears the search |
| Cmd/Ctrl+E | Edit the plan, or open its file in your editor |
| Cmd/Ctrl+1 to 4 | Set the selected plans to open, in progress, closed or cancelled |
| Cmd/Ctrl+Shift+C | Copy a link to the selected plans |
| Cmd+Backspace, Delete on Windows | Delete the plans selected in the list, after asking |
| Cmd/Ctrl+R | Scan the tracked folders |
| Cmd/Ctrl+, | Settings |

Select several plans with Shift or Cmd/Ctrl. The right-click menu of the list offers the same actions, also for several plans where that makes sense, and shows their shortcuts.

## Links to a plan

**Copy link** in a plan's **⋯** menu or in the right-click menu of the list copies its link. A `planstash://plan/PL-12` link, in a note, a commit message or a chat, opens the desktop app on that plan, starting it if needed. Only this exact form is accepted: anything added to it, such as a query or a trailing slash, is ignored. A link only shows a plan and changes nothing.

Links work with the installed app: the macOS `Planstash.app` and the Windows installer register them. The portable Windows zip does not.

## Choosing what is tracked

Adding a folder first shows its repositories and Markdown files, with common plan locations ticked. Per repository you can untick files, add include or exclude patterns (`*`, `**`, `?`; exclude wins) or leave it out. Worktrees and submodules start unticked. Reopen this from **Settings > Folders > Rules…**. A file the rules leave out is hidden with its history.

Claude Code keeps its plans in your home folder unless a project sets another place. To see them, add `~/.claude/plans` as a folder of its own: every Markdown file in a tracked folder named `plans` is a plan. In the macOS folder dialog, Cmd+Shift+. shows hidden folders.

Removing a folder hides its plans and keeps their history. Adding it again brings them back.

## Templates

The new plan window can start from a template: bug fix, feature, migration or research. It adds a checklist and acceptance criteria to the text, ready to edit; the template text is in English. A section your text already has is not added again. Choosing another template replaces one you have not edited. Agents can do the same with [`save_plan`](mcp.md#templates).

## Similar plans

When a new plan or quick note looks like an open plan of the same repository (all repositories for a quick note), the window lists up to three of them before saving, with their status and how similar they are. Edit one of them instead, or choose **Save anyway**. Changing the title or text hides the list again. The comparison happens on this computer; see [Similar plans](mcp.md#similar-plans) for agents.

## A plan's detail

What needs you comes first above the text: an open question, a missing file, who holds the plan and what blocks it. Below the text, the tabs **Handoff notes**, **Relations**, **Status history**, **Agent reads** and, when there are any, **Questions** show how many entries they hold. Click a tab to open it and click it again, or the arrow beside the tabs, to give the text the whole height. Planstash remembers whether they are open. Splitting, exporting and deleting are in the **⋯** menu.

## Editing a plan

**Edit** in a plan's detail changes the title and text of a plan saved in Planstash. Cmd/Ctrl+S or Cmd/Ctrl+Enter saves. If an agent changed the plan while you were editing, you are told before your text replaces it. A plan that comes from a file is changed in that file: **Open in editor** opens it, and Planstash never writes to it.

## Deleting a plan

**Delete…**, in the **⋯** menu of a plan's detail and in the right-click menu of the list, removes a plan with its text, status, history and notes, after asking you. It works for plans saved in Planstash and for plans whose file is missing. To stop tracking a file that exists, delete the file yourself or [leave it out](#choosing-what-is-tracked).

A plan an agent holds is not deleted until its claim is released. Plans that waited for a deleted plan no longer do, and get a note that says so. A deleted plan comes back only by restoring a [backup](#backups). Agents have no tool to delete plans.

## Changes to a plan's text

Planstash keeps the last 10 texts of each plan: what was saved or updated in Planstash, and what a scan read from a file. **Show changes** appears above a plan when its text differs from what an agent last read, and shows the changed lines with a few lines around them. If no agent has read the plan, it compares with the previous version instead. When the text an agent read is no longer kept, the oldest kept one is used.

Versions are stored in the catalog, and so in its backups. A file that changed several times between two scans has one version for all of them. Scanned files are never written to.

## Definition of done

A plan can say how to check that it is done: add `verify: <command>` to its front matter, for example `verify: dotnet test`. Planstash runs the command in the plan's repository folder, with your permissions, and keeps whether it passed, its exit code, how long it took and the end of its output. A plan saved in Planstash has no file, so give it a command with `planstash verify PL-<n> --set "<command>"`.

The plan detail shows the command and the last run, with **Run check** beside it. **Output** shows what the run printed; it is open after a failed run. Planstash asks you to confirm the exact command first, and runs nothing if the plan has another command by then. A run is marked out of date when the plan's text or its command changed after it. Agents can read the command and the result, but they cannot run it; when they close a plan whose check is missing, failed or out of date, they get a warning.

## Dependencies, priority, groups and tags

A plan can wait for others, also across repositories, for example a screen waiting for its API. Until they are finished it shows as blocked. That is a warning, not a lock, and cycles are refused. Plans can be marked high priority and grouped. Set these in the **Relations** tab, or let an agent use `link_plans` and `set_plan_details`. Priority can also be set for several selected plans from their right-click menu. Unfinished high priority plans come first in every list, and **High priority** in the sidebar shows only them. To get the next thing to do, ask an agent (`next_plan`) or run `planstash next`.

A large plan can be split into one plan per section: in the plan's detail, **Split by headings** in the **⋯** menu lists its level 2 sections, with a preview of each, and makes a plan of each checked one, in one group with the original. The original and its file stay as they are. Agents can do the same with `split_plan`, and `planstash split PL-<n> --by-heading 2` does it from the command line.

Tags such as `backend` or `bug` say what a plan is about; priority is not a tag. A plan has up to 8 of them, each one word of letters, digits, `-` or `_`. Type them in the **Relations** tab, use `planstash tag` or press `t` in the terminal UI. The sidebar then filters by tag, and searching `#bug` finds it too.

**Dependency graph** in the sidebar draws what waits for what, for a group, a repository or every plan. Arrows point from a plan to the plan that waits for it, and finished dependencies are dashed. The plan that blocks the most unfinished plans, directly or through others, is highlighted; ties are all highlighted. A group or repository also shows the plans outside it, faded, that are part of the same chains. Plans without dependencies are only counted. Click a plan to open it. The window changes nothing.

## Archive

A plan closed or cancelled 30 days ago moves out of the list into **Archived** in the sidebar; choosing a status leaves the archive. Searching still finds it, and reopening it brings it back. Change the age, or choose **Never**, in **Settings > General**. A file that was already finished when first scanned counts from when it was last written. Nothing is deleted and no file changes.

## Activity

The **Activity** window opens on what was started and closed today or in 7 or 30 days, work that looks stuck and activity per agent. **Repositories** shows each one's standing (open, in progress, unknown, stuck, blocked, last activity, who is working); click one to filter the list. **Recent actions** is a filterable history by day. **Scorecard** gives each agent name's plans closed and how many were reopened later, handoffs left and how many were short, stale claims and the median time from claim to close, for today, 7 or 30 days. Agent names are self-reported. The same figures come from `planstash agents --stats`. **Decisions** lists the decisions agents recorded on plans, newest first, per repository, with search. Mark one as superseded when a later decision replaces it: it is then hidden unless you show superseded decisions, and **Restore** brings it back.

## Triage and quick notes

**Triage** walks through plans with no status, or open and untouched for 30 days, one at a time: still open (`O`), closed (`C`), cancelled (`X`) or later (`L`).

The quick note window opens from the tray icon, or with a system-wide shortcut while the app runs: Control+Option+N on macOS, Ctrl+Alt+N on Windows. Change it or turn it off in **Settings > General**. A shortcut needs two modifier keys, and one the system reports as taken is refused; macOS does not report every clash with other apps. The first line becomes the new plan's title; Cmd/Ctrl+Enter saves. Similar open plans are listed first, as in the new plan window; **Save anyway** saves.

## Claimed plans

A plan an agent holds shows who has it, with **Release claim** beside it. Under it is the time of the last commit on the branch the agent reported or, if Git does not know that branch, in its worktree. The line is marked when there has been no commit for 2 days, counted from the start of the claim if that is later.

Git is only read, and only inside the plan's tracked repository: the reported branch and folder are compared with what Git lists there and never passed to it. No time is shown for a plan without a repository, or for a branch and folder the repository does not have.

When another claimed plan in the same repository has changed some of the same files, its warning is shown under the claim, with that plan, its agent and the shared files. The files are what each claim changed since it was made, committed or not. **Repositories** in the Activity window marks such a repository, and `planstash conflicts` lists every overlap.

## Outdated plans

An open or in-progress plan that names files of its repository, in backticks or as links, is checked against the code. Two of those files gone, or four gone or changed since the plan was last edited, marks it **May be outdated** in the list, and its detail lists the files. Changes are the commits on the checked-out branch. Planstash only reads the files and Git's history; nothing is written. Use [`planstash stale`](cli.md#stale) to list them in the terminal.

## Lost files

A moved file with unchanged content keeps its plan. Otherwise a **Missing files** entry appears in the sidebar; it lists only those plans. Select one and link it to the newly found file. It keeps its id, history and notes.

## Backups

The catalog is copied to `backups/` next to it: daily, before a schema upgrade, before a restore and when you ask. Planstash keeps 7 daily, 5 before-restore and 3 before-upgrade copies; manual copies are never removed. Repository files and window preferences are not included. Restore in **Settings > Backups** or with [`planstash backup`](cli.md#backup).

## Agent settings files

Before changing an agent's settings file Planstash shows the change and makes a backup; the last five copies are kept. A file it cannot edit safely is left alone. The command line binary is copied to `bin/` in the Planstash data folder and kept up to date when the app starts.

## Agent profiles

**Settings > Profiles** limits which repositories a connected agent sees and what it may change. Choose a profile for each agent in **Settings > Agents**, then restart the agent. A profile belongs to the connection, not to the agent's name, and is [not a security boundary](mcp.md#profiles).

## Unexpected errors

If the app hits an error it did not expect, it keeps running and shows the details. **Open GitHub issue** opens a prefilled issue in your browser; nothing is sent until you choose it, and nothing is posted until you submit it. Your home folder is written as `~`, but other file and folder names can appear, so read the text first.

## Updates

The app asks GitHub's release API whether a newer version exists: daily by default, or at startup, weekly or never (**Settings > General**). It only tells you; nothing is downloaded. GitHub sees your IP address and a `planstash/<version>` User-Agent. `PLANSTASH_NO_UPDATE_CHECK=1` turns automatic checks off.
