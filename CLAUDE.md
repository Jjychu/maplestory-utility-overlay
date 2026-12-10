# CLAUDE.md

## Source of truth

- `docs/spec.md` (what we're building) and `docs/decisions.md` (status, decisions, known issues, gotchas) are the source of truth.
- At the start of every thread, pull the latest `main` and read both files before discussing or changing anything.

## Keeping docs current

- Any PR that changes behavior, scope, structure or design must update `docs/spec.md` and/or `docs/decisions.md` in the same PR, including a dated entry in the Decisions table (date | decision | why | alternatives rejected).
- Keep the Status section in `docs/decisions.md` accurate (built / in progress / next).

## Planning threads

- In planning threads, don't change code.
- When we settle something, offer a docs-only PR that records it.
- When we agree on a feature, write a Feature Brief with these sections:
  - **Goal**
  - **Approach**
  - **Scope**
  - **Likely files**
  - **Acceptance criteria**
  - **Open questions**

## Project rules

- Keep personal information out of anything public in the repo (docs, code, commit messages, PR titles and descriptions): no real names, emails, locations or time zones. Refer to people by role, e.g. "the maintainer".

- Screen-reading only. Never read game memory, inject into the game, or send input/macros to it.
- Each utility is a self-contained feature module; don't couple features to each other.

## Setup, run and test

There is no code yet, so there are no setup, run or test commands. Add them here in the same PR that introduces them.
