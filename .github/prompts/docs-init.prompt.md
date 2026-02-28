---
name: docs-init
description: Analyze the codebase and create initial documentation
agent: agent
tools: ['agent', 'search', 'read', 'edit', 'terminal']
agents: ['researcher', 'docs-manager']
---

## Phase 1: Codebase Scouting

1. Run `ls -la` to identify actual project directories
2. Run multiple subagents with the **researcher** agent in parallel to scan different parts of the codebase
3. Target directories **that actually exist** — adapt to project structure
4. Merge results into context summary

## Phase 2: Documentation Creation

Run a subagent with the **docs-manager** agent to create initial documentation:
- `docs/project-overview-pdr.md`: Project overview and PDR
- `docs/codebase-summary.md`: Codebase summary
- `docs/code-standards.md`: Codebase structure and code standards
- `docs/system-architecture.md`: System architecture
- Update `README.md` with initial documentation (keep under 300 lines)

Use `docs/` directory as the source of truth.

**IMPORTANT:** Do not start implementing.
