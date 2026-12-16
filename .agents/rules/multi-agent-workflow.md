# Multi-Agent Collaboration and Knowledge Hygiene

## 1. Suggested Role Splits
Assign clear file ownership when splitting milestone work across agents:
- **Architect / Planner:** Owns `docs/trilogy-vision.md`, `docs/<mod>/milestone-*.md`, shared interfaces/contracts, and cross-mod boundaries.
- **Mod C# Gameplay Agent:** Owns `src/<Mod>/` C# simulation, entities/block entities, networking, and `tests/<Mod>.Tests/`.
- **Assets & Shapes Agent:** Owns `src/<Mod>/assets/<modid>/**` (blocktypes, entitytypes, itemtypes, patches, shapes, textures, recipes, `lang/en.json`).
- **QA / Verification Agent:** Runs `scripts/build.ps1` and `scripts/headless-smoke-test.ps1 -Profile all`, checks logs, and maintains per-mod smoke tests.

## 2. Milestone and Boundary Guardrails
- Keep work inside the active milestone in `docs/<mod>/roadmap.md` and `docs/<mod>/milestone-*.md` (respecting its deferred items).
- Never add circular or hard dependencies between `Naturalia` and `Mechanica`. Verify standalone boot (`-Profile naturalia`, `-Profile mechanica`) alongside full-stack boot (`-Profile astronautica`).

## 3. Keep `docs/vs-quirks.md` and `docs/conventions/` Separate
- Append verified Vintage Story `1.22.7` engine behaviors, serialization details, shape quirks, or tooling gotchas to [docs/vs-quirks.md](../../docs/vs-quirks.md).
- Keep reusable player-facing asset checklists in `docs/conventions/` via `.agents/skills/vs-conventions/SKILL.md` instead of mixing them into `docs/vs-quirks.md`.
- Record only facts observed directly in `refs/`, `$(VINTAGE_STORY)\assets\survival\`, `VintagestoryAPI.xml`, or test runs.
