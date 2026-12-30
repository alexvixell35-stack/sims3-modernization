# 1031 scriptErrorsAllow: bare names only under Recover Missing Logs

Status 2026-12-19: code on `bugfix/census-scripterr-allow-1219` (`tools/harness/queue.ts`), selftest only, NOT RUN in game.

## Problem
The census queues allow `^[A-Z][A-Za-z'.-]*( [A-Z][A-Za-z'.-]*)+$` in `scriptErrorsAllow` so an NRaas ErrorTrap "Recover Missing Logs" dump (a resident the sweep's re-cloud faded, rebuilt by NRaas) is not a FAIL. `allowedCorrection` ignored section headers, so a bare name under any header passed.

## Change
- `BARE_NAME` (exported) is that regex. An allow entry equal to it counts only for lines under a `-- Recover Missing Logs --` header. Other allow entries keep their old, section-free meaning.
- `recoverNames(xml)` lists those names; the verdict prints them as `REPORT: ErrorTrap Recover Missing Logs (allowed, not a FAIL; ...)`, first 12.
- Selftest cases (synthetic names): allowed, other header, no header, no allow entry, removed SimDescription, destroyed object, stack frame.

## What this does not do
- A household Sim's name under "Recover Missing Logs" is only shown as REPORT, not blocked. The harness has no list of the Sims our sweep faded, so it cannot tell them apart; a human reads the REPORT line.
- `SimDescription Removed`, `Destroyed: Sims3.` and `Out of World Object Found` lines were already REPORT (via `correctionOnly` and `correctionLoss`), not FAIL, before this change, and still are. Unchanged.

## Pre-mortem
- A real Recover Missing report with a different header spelling (not matching `Recover Missing Logs`) now FAILs: visible, and the regex is case-insensitive. Fix by adding the spelling.
- A household Sim lost and rebuilt by NRaas hides inside an allowed REPORT: accepted, reviewed by name in the verdict.
- No recorded china/france 12-19 report xml was available locally, so the real header text is taken from docs/370 (`-- Recover Missing Logs --`), [inferred], not re-checked on a file.

## Static review
Self-review by the author of the diff only (one function, one verdict line, one selftest block); no independent reviewer yet.
