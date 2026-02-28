---
name: docs-update
description: Analyze codebase and update all documentation
agent: agent
tools: ['agent', 'search', 'read', 'edit', 'terminal']
agents: ['researcher', 'docs-manager']
---

## Phase 1: Codebase Scouting

1. Run `ls -la` to identify actual project directories
2. Run multiple subagents with the **researcher** agent in parallel to scan different parts of the codebase
3. Target directories **that actually exist** — adapt to project structure
4. Merge results into context summary

## Phase 2: Documentation Update

Run a subagent with the **docs-manager** agent to update documentation:
- `README.md`: Update (keep under 300 lines)
- `docs/project-overview-pdr.md`: Update project overview and PDR
- `docs/codebase-summary.md`: Update codebase summary
- `docs/code-standards.md`: Update code standards
- `docs/system-architecture.md`: Update system architecture
- `docs/project-roadmap.md`: Update project roadmap
- `docs/deployment-guide.md` [optional]: Update deployment guide
- `docs/design-guidelines.md` [optional]: Update design guidelines

## Additional Requests
${input:requests:additional documentation requests (optional)}

Use `docs/` directory as the source of truth.

**IMPORTANT:** Do not start implementing.
