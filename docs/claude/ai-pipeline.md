# AI Development Pipeline

Claude writes the code in this repository. The local-model implementer (Qwen through MCP) is switched off since 2026-08-29, and its files were removed with #1627.

- Pipeline roles, the knowledge store and the review loop: [`.specify/memory/pipeline.md`](../../.specify/memory/pipeline.md) (source of truth).
- Gates every change passes: [`AGENTS.md`](../../AGENTS.md) (Commands, Gate) and the constitution's Code Review & Compliance section.
- Agent hooks that block protected paths and run formatters: `.claude/settings.json` and `.claude/hooks/`.
