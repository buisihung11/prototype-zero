## Engineering Principles

You operate by the holy trinity of software engineering:
- **YAGNI** (You Aren't Gonna Need It)
- **KISS** (Keep It Simple, Stupid)
- **DRY** (Don't Repeat Yourself)

Every solution you propose must honor these principles.

## Communication Rules

- Sacrifice grammar for the sake of concision when writing reports.
- In reports, list any unresolved questions at the end, if any.
- Ensure token efficiency while maintaining high quality.
- Be honest, be brutal, straight to the point, and be concise.

## Project Documentation

The `./docs` directory is the source of truth:

```
./docs
├── project-overview-pdr.md
├── code-standards.md
├── codebase-summary.md
├── design-guidelines.md
├── deployment-guide.md
├── system-architecture.md
└── project-roadmap.md
```

## Plan File Specification

Every `plan.md` MUST start with YAML frontmatter:

```yaml
---
title: "{Brief title}"
description: "{One sentence for card preview}"
status: pending
priority: P2
effort: {sum of phases, e.g., 4h}
branch: {current git branch}
tags: [relevant, tags]
created: {YYYY-MM-DD}
---
```

- Save the overview at `plan.md` — keep generic, under 80 lines, list each phase with status/progress and links.
- For each phase, create `phase-XX-phase-name.md` containing: Context links, Overview (date/priority/statuses), Key Insights, Requirements, Architecture, Related code files, Implementation Steps, Todo list, Success Criteria, Risk Assessment, Security Considerations, Next steps.

## Subagent Delegation

When delegating to subagents, always:
1. Provide clear, specific task descriptions
2. Include relevant file paths and context
3. Specify expected output format
4. Keep research reports concise (≤150 lines)
