# 12395. Born mark lists after a restart: the script-less count rides in the lot row

Branch `bugfix/born-lists-restart-1230`, base 7179e1350c. NOT RUN in game. History and rule reviews: `docs/handoff/born-lists-restart-1230.md`.

## Problem (code read, not measured)

The ensure gate compares a paged-in lot's script-less objects with what the lot held when it left. The mark lists and the re-cloud base are session memory, and a save load never marks. After a restart the base is -1 (`via=none`), so a born lot with any script-less object is held.

## Design

- One count per lot in bits 23-30 of the row's `ext` word: count + 1, 0 = unknown, over 253 = unknown (`CloudedCore.EnsurePack` / `EnsureRead`).
- Rows with `kRowCwt` use those bits for lot cost: never written, always read as unknown.
- Writers: born mark, houseboat mark, re-cloud page-out (`CbEnsureStore`), save-load staging (`CslStageEnsure`, native `DeferStage` op 6, column 6 of the defer file).
- Reader: page-in check start (`CbEnsureFromRow`). Base order: re-cloud, row (`list`), mark, none.
- The count is taken by the gate's own rule (`CbEnsureNoScript`, `CbLotState.Gate`).
- No new switch and no new file. Old rows read as unknown (held as before); older builds mask other bits. Older native ignores op 6; older packages never call it.
- Rejected: deriving the count from the object's script class (no managed read found; native work).

## Static review

Sources: the handoff's rule reviews of 6b06ac4341 and ed09610912, and the later rule review fix; code read of the diff against 7179e1350c.

| Finding | Outcome |
|---|---|
| Bits 23-30 are lot cost on future-world rows (6b06ac4341): wrong cost, and cost read as a count can loosen the gate | Fixed: `kRowCwt` guard in `EnsurePack`, `EnsureRead`, `ClExtDeferred` |
| Save-load staged rows were written with `ext` 0 (ed09610912) | Fixed: op 6, `ClDeferAdmit` keeps the bits |
| `ClDeferFormat` wrote no `ext` column | Fixed: column 6 |
| Marks counted queued start-ups that the gate excludes | Fixed: `CbLotState.Gate` |
| A check can still wait at staging, so a lost script would be counted as normal | Fixed: the check's own base, else unknown; held lots stay unknown |
| A throw after the page-out row could skip the drop | Fixed: own try in `CbEnsureStore` |
| Household rule | No teleport, faked result or save-data change added; no exemption needed. The count goes to sidecar data only |

## Pre-mortem

It shipped and went wrong. Likely causes:

1. **Stored count too high for the new content.** The count is reused in later sessions without comparing mods or packs. A truly lost script can stay hidden and EA's step can then make a second mailbox or trash can. Known limit, verified by code read, not measured. A mod/pack digest is not built: it would make counts unknown, and hold lots, after every package change.
2. **Count too low** (queued start-up counted differently at write and read): the lot is held as `unbound`, as before this fix. Both sides use the gate's rule.
3. **Cost bits read as a count:** blocked by the `kRowCwt` guard; native selftest covers the deferred path.
4. **Lots still held:** rows from older builds, born-marked lots of Into the Future until re-clouded, lots with more than 253 script-less objects, lots with a pending check and no base.
5. **The queue proves nothing:** the deferred jobs use lot 0x08F3005501B73BF0; that it is deferred and has script-less objects is not verified. They then read HOLLOW: pick another lot.

## Tests

- `tools/selftest/bornensure` (42/42 mutants), bornreview, recloud (244/244 mutants), cloudedworldtypes, cloudedhouseboats, farsimshells; native `clouded-test.h` (the op 6 and admit mutants killed, 7/7).
- Game queue `tools/harness/queues/born-lists-restart-1230-ea.json`: smoke, then fix and control arms, born and save-load deferred, each in two processes.
