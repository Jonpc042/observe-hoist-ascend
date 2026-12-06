# Multi-Agent Collaboration & Knowledge Hygiene

## 1. Suggested Role Splits (Prevent Overlapping Edits)
When dividing milestone work across specialized agents or models, assign clean file ownership:
- **Architect / Planner:** Owns `docs/trilogy-vision.md`, `docs/<mod>/milestone-*.md`, shared interfaces/contracts, and cross-mod boundary review.
- **Mod C# Gameplay Agent:** Owns `src/<Mod>/` C# simulation, entities/block entities, networking, and `tests/<Mod>.Tests/`.
- **Assets & Shapes Agent:** Owns `src/<Mod>/assets/<modid>/**` (blocktypes, entitytypes, itemtypes, patches, shapes, textures, recipes, `lang/en.json`).
- **QA / Verification Agent:** Runs `scripts/build.ps1` and `scripts/headless-smoke-test.ps1 -Profile all`, inspects logs, and maintains per-mod smoke test suites.

## 2. Milestone & Mod Boundary Guardrails
- Keep every implementation strictly inside the active milestone listed in `docs/<mod>/roadmap.md` and its corresponding `docs/<mod>/milestone-*.md` spec (respecting its **Explicit Non-Goals** section).
- Never introduce circular or hard dependencies between `Naturalia` and `Mechanica`. Always verify standalone boot for each mod (`-Profile naturalia`, `-Profile mechanica`) in addition to full-stack boot (`-Profile astronautica`).

## 3. Keep `docs/vs-quirks.md` and `docs/conventions/` Cleanly Split
- Whenever you uncover a non-obvious Vintage Story `1.22.7` engine behavior, serialization detail, shape quirk, or CLI/tooling nuance, append a concise, verified note to [docs/vs-quirks.md](../../docs/vs-quirks.md).
- Keep reusable player-facing asset UX checklists in `docs/conventions/` via `.agents/skills/vs-conventions/SKILL.md`, rather than mixing them into `docs/vs-quirks.md`.
- Only record facts directly observed in `refs/`, `$(VINTAGE_STORY)\assets\survival\`, `VintagestoryAPI.xml`, or actual test runs.
