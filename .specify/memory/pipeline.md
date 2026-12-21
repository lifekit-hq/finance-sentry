# AI-Assisted Development Pipeline

**Version**: 2.0 | **Updated**: 2026-12-21

> Source of truth for how code is produced in this repository. Where `CLAUDE.md`, `AGENTS.md` or another doc conflicts with this file, this file wins.

## Current state

- **Claude writes the code.** The local-model implementer (Qwen2.5-coder through the `qwen-code` MCP server) was switched off on 2026-08-29. Its MCP config, the generated `QWEN.md` and the `.qwen/` command copies are gone (removed with #1627). Re-enabling it means a new decision and a new MCP config, not a flag.
- **Gates are the same for every author.** The local check (`scripts/check.sh`), the Claude hooks in `.claude/hooks/` and the pull request checks apply whoever wrote the change. See `AGENTS.md` (Gate) and the constitution's Code Review & Compliance section.

## Roles

| Role | Who | Responsibility |
|------|-----|----------------|
| Author | Claude (interactive session or a crew task) | Reads the spec, writes the change and its tests, runs the gates |
| Reviewer | Crew review, then the owner's merge click | Checks the diff against the constitution and `VISION.md` |

## Knowledge rules

- Rules live in `.specify/knowledge/rules/*.md` (angular, backend, testing, versioning, architecture) and are indexed in `.specify/knowledge/index.yaml`.
- Review records, when written, go to `.specify/knowledge/reviews/<feature>/`.
- The rules are read by people and agents directly; no script injects them into another tool's context file any more.

## Files

| File | Purpose |
|------|---------|
| `specs/<feature>/` | Feature history (speckit). Read as history, not as current behaviour; see `specs/*/HISTORY.md` |
| `.specify/knowledge/` | Rule index, rule files and review records |
| `.specify/memory/constitution.md` | Principles and the rules the gates enforce |
| `docs/claude/app-state.md` | What is built and running now |
