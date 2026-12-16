---
name: vs-conventions
description: >-
  Workflow and index for Vintage Story 1.22.7 vanilla gameplay asset conventions
  (tools, containers, workstations, wearables, projectiles, interactive placeables).
  Activate when introducing a new reusable gameplay asset or drafting/updating a
  sheet in docs/conventions/.
---

# Vintage Story Asset Conventions

Use this skill when adding a new reusable gameplay asset so it matches vanilla *Vintage Story* `1.22.7` player expectations by default (active milestone specs override these defaults).

## 1. Existing Archetype Sheets

| Archetype Sheet | Status | Applies To |
| :--- | :--- | :--- |
| [handheld-tool.md](../../../docs/conventions/handheld-tool.md) | Active | Handheld tools, optical instruments, field gadgets, and held utility items |
| [interactive-placeable.md](../../../docs/conventions/interactive-placeable.md) | Active | Interactive placeable mechanisms, stations, rails, and world-mounted props |

## 2. Applying a Sheet

1. Read only the matching sheet(s) in `docs/conventions/`.
2. Include **Baseline (Default On)** items unless the active spec overrides them.
3. Check **Apply If Relevant** items and include what fits the asset's role.

## 3. When Not to Create a New Sheet

Do not draft a new sheet for one-off hero contraptions (timber derrick crane, diving bell, rocket entity) or plain crafting intermediates (lens blank, brass tube, sealant). Borrow relevant traits from existing sheets instead.

## 4. Drafting a New Reusable Archetype Sheet

If a reusable archetype (`storage-container`, `workstation`, `wearable`, `projectile`) has no sheet yet:

1. **Audit 2-3 vanilla counterparts once:**
   - Check `1.22.7` JSON schemas in `$env:VINTAGE_STORY\assets\survival\` (behaviors, ground storage, toolrack/shelf transforms, `storageFlags`, sounds, animations, `handbook`, durability/decay).
   - Check C# behavior classes in `refs/vssurvivalmod` (cross-check `$env:VINTAGE_STORY\VintagestoryAPI.xml` if `refs/` lags `1.22.7`).
2. **Write `docs/conventions/<archetype>.md` under 80 lines** with:
   - Intro line noting status (`Draft`) and what it applies to
   - `## Vanilla Reference Counterparts (VS 1.22.7)`
   - `## Baseline (Default On)`
   - `## Apply If Relevant`
   - `## See Also` (links to relevant `docs/vs-quirks.md` sections)
3. Add the new sheet to the index table above and flag it as `Draft` for user review.

## 5. Knowledge Boundaries

- `docs/conventions/*.md`: Player-facing UX and asset checklists by archetype (what vanilla assets include).
- `docs/vs-quirks.md`: Engine/API traps and `1.22.7` gotchas (why things break).
- `.agents/rules/vs-assets-and-shapes.md`: Repo asset layout, `.csproj` copy, valid JSON, and zero-warning log checks.
