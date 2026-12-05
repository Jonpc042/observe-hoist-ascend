# Multi-Agent Collaboration & Knowledge Hygiene

## 1. Suggested Role Splits (Prevent Overlapping Edits)
When dividing Milestone 1+ work across specialized agents or models, assign clean file ownership:
- **Architect / Planner:** Owns `docs/milestone-*.md`, shared C# interfaces/contracts, and cross-system review.
- **Core C# Gameplay Agent:** Owns `GalacticStoryCore/` C# simulation, kinematics, entities/block entities, container serialization, and `GalacticStoryCore.Tests/`.
- **Assets & Shapes Agent:** Owns `GalacticStoryCore/assets/galacticstorycore/**` (blocktypes, entitytypes, shapes, textures, recipes, `lang/en.json`).
- **QA / Verification Agent:** Runs `scripts/build.ps1` and `scripts/headless-smoke-test.ps1`, inspects logs, and writes clean repro notes or headless integration tests.

## 2. Milestone Scope Guardrails
- Keep every implementation strictly inside the active milestone listed in [docs/roadmap.md](../../docs/roadmap.md) and its corresponding `docs/milestone-*.md` spec (respecting its **Explicit Non-Goals** section). Do not pull future-milestone features or unscheduled worldgen into the active milestone.
- If a change requires crossing module ownership or modifying an agreed contract, coordinate with the Architect / user before editing.

## 3. Keep `docs/vs-quirks.md` and `docs/conventions/` Cleanly Split
- Whenever you uncover a non-obvious Vintage Story `1.22.7` engine behavior, serialization detail, shape quirk, or CLI/tooling nuance, append a concise, verified note to [docs/vs-quirks.md](../../docs/vs-quirks.md).
- Keep reusable player-facing asset UX checklists in `docs/conventions/` via `.agents/skills/vs-conventions/SKILL.md`, rather than mixing them into `docs/vs-quirks.md`.
- Only record facts directly observed in `refs/`, `$(VINTAGE_STORY)\assets\survival\`, `VintagestoryAPI.xml`, or actual test runs.
