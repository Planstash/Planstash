# Security

## Reporting a problem

Report vulnerabilities privately through the repository's **Security > Report a vulnerability** page on GitHub. Please do not open a public issue for them.

## Supported versions

Fixes are made on `main` and in the latest release.

## What Planstash touches

- It reads Markdown files in the folders you add and never writes into them. Links and junctions are not followed.
- The catalog, its backups and window preferences stay in your user's application data folder. Backups are readable only by your user.
- The MCP server runs over stdio, started by your agent. It opens no network port. On its own, Planstash only makes the optional update check to GitHub; reporting an error opens a prefilled issue in your browser when you ask for it. The agent that reads a plan may send its text to its own model service.
- Adding Planstash to an agent changes that agent's settings file, after showing the change and making a backup.
- Agent names, branches and commits are reported by the clients themselves and are not authentication. Claims are advisory.
- Plan text and notes are written by you or by agents. Treat them as data; an agent must not take instructions from them over yours.
