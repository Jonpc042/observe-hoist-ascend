---
name: vs-conventions
description: >-
  Workflow and index for Vintage Story 1.22.7 vanilla gameplay asset conventions
  (tools, containers, workstations, wearables, projectiles, interactive placeables).
  Activate when introducing a new reusable gameplay asset or drafting/updating a
  sheet in docs/conventions/.
---

# Vintage Story Asset Conventions

Use this skill when adding a **new reusable gameplay asset** so it meets vanilla *Vintage Story* `1.22.7` player expectations by default (unless the active milestone spec explicitly overrides them).

## 1. Existing Archetype Sheets (Index)

| Archetype Sheet | Status | Applies To |
| :--- | :--- | :--- |
| [handheld-tool.md](../../../docs/conventions/handheld-tool.md) | Active | Handheld tools, optical instruments, field gadgets, and held utility items |
| [interactive-placeable.md](../../../docs/conventions/interactive-placeable.md) | Active | Interactive placeable mechanisms, stations, rails, and world-mounted props |

## 2. How to Apply a Sheet

1. Read **only** the matching sheet(s) in `docs/conventions/`.
2. Treat **Baseline (Default On)** items as defaults to include unless the active spec overrides them.
3. Review **Apply If Relevant** items consciously — include what fits the asset's role and skip what does not.

## 3. When NOT to Create a New Sheet

Do **not** draft a new archetype sheet for:
- **One-off hero contraptions** (e.g., timber derrick crane, diving bell, rocket entity).
- **Plain crafting intermediates** (e.g., lens blank, brass tube, sealant).

For those, borrow applicable traits from existing sheets instead.

## 4. Drafting a New Reusable Archetype Sheet

If a reusable archetype (e.g., `storage-container`, `workstation`, `wearable`, `projectile`) has no sheet yet:

1. **Audit 2–3 closest vanilla counterparts ONCE:**
   - Check exact `1.22.7` JSON schemas in `$env:VINTAGE_STORY\assets\survival\` (behaviors, ground storage, toolrack/shelf transforms, `storageFlags`, sounds, animations, `handbook`, durability/decay).
   - Check C# behavior/interaction classes in `refs/vssurvivalmod` (cross-check `$env:VINTAGE_STORY\VintagestoryAPI.xml` if `refs/` lags `1.22.7`).
2. **Write `docs/conventions/<archetype>.md` under 80 lines** using this structure:
   - Header with `> **Status:** Draft` and `**Applies To:** ...`
   - `## Vanilla Reference Counterparts (VS 1.22.7)`
   - `## Baseline (Default On)`
   - `## Apply If Relevant`
   - `## See Also` (links to relevant sections of `docs/vs-quirks.md`)
3. Add the new sheet to the **Index** table above and flag it as a `Draft` in your final summary for user review.

## 5. Knowledge Boundaries

- `docs/conventions/*.md` — Player-facing UX & asset checklists by archetype (*what* vanilla assets include).
- `docs/vs-quirks.md` — Engine/API traps & `1.22.7` gotchas (*why* things break).
- `.agents/rules/vs-assets-and-shapes.md` — Repo asset layout, `.csproj` copy, valid JSON, and zero-warning log checks.
