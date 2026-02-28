---
name: docs-summarize
description: Analyze codebase and create documentation summary
agent: agent
tools: ['agent', 'search', 'read']
agents: ['docs-manager']
argument-hint: focused topics (optional)
---

Run a subagent with the **docs-manager** agent to analyze the codebase based on `docs/codebase-summary.md` and respond with a summary report.

Focused topics: ${input:topics:focused topics or leave empty for all}

## Rules
- Use `docs/` directory as the source of truth
- Do not scan the entire codebase unless user explicitly requests it

**IMPORTANT:** Do not start implementing.
