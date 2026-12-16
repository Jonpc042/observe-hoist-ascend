# Writing Style Guide

Use a plain, direct, conversational voice. Write like a human developer explaining things clearly, without hype or stiffness.

## Two Registers

- **Player-facing text** (`lang/*.json`, `modinfo.json`, `README.md`, handbook pages, text-bearing patches): Use plain, natural language with zero dev jargon. Do not leak internal implementation terms (`EntityBehaviorAttachable`, `"backpack"` attribute, `TreeAttribute`, `losslessly disassemblable`) into player descriptions, tooltips, errors, or READMEs. Keep subtle *Vintage Story* flavor in item and block descriptions (practical, grounded 19th-century craft), not dramatic prose.
- **Canonical vocabulary:** Keep precisely defined project terms intact (see [glossary.md](./architecture/glossary.md): Cargo, Carrier, Cargo Slot, Hook, Fixture). Do not narrow general terms into narrower ones (for example, do not replace "Cargo" with "container" where equipment or rigs also apply).
- **Internal docs** (`docs/**`, `AGENTS.md`, `.agents/**`): Stay direct and concise. Exact class names, file paths, and engineering terms are fine when they clarify behavior, not as filler.

## Cut AI Writing Habits

- Cut filler and hype words: `cleanly`, `seamlessly`, `effortlessly`, `unified`, `ground-parity`, `100%`, `pure`, `strictly`, `actionable`, `comprehensive`, `robust`, `leverage`.
- Avoid em-dashes (`—`). Use periods, commas, colons, or parentheses instead.
- Do not put bold lead-in labels on every bullet (`**Feature Name:** ...`). Save bold lead-ins for real key/value lists (config options, glossary terms, named deliverables).
- Break up stacked noun jargon and multi-clause run-on sentences (`quick, losslessly disassemblable`, semicolon-packed bullets). Aim for one clear idea per sentence.
- Drop rhetorical AI habits: "not X, it's Y" contrasts, dramatic labels (`Living North Star`, `Non-Negotiable`), and unnecessary exclamation marks.

## Structure and Length

- Cut fluff and repetition aggressively (~30-50% shorter where verbose) without dropping real facts, specs, or design decisions.
- Skip horizontal rules (`---`) between every section. Headings give enough separation.
- Avoid metadata banner blockquotes (`> **Status:** ...`) at the top of docs. A short intro line is enough.
- Keep lists shallow and scannable. Keep in-game tooltips, HUD prompts, and error messages short enough to read at a glance.
