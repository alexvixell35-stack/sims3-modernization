# Rabbit hole resort test: Isla Paradiso (design)

Branch `test/rabbithole-resort-1231` on `test/rabbithole-cloud-1230` @ d5b1a697a1. Test files only, no product code. `RabbitHoleCloud` (0 as shipped) has NOTHING RUN IN GAME for this lot. History: `docs/handoff/rabbithole-resort-1231.md`.

## What it tests

A premade Isla Paradiso resort with its own rabbit hole (`ResortTower`) clouds in play, comes back with every object and survives a save and reload. Queue `tools/harness/queues/rabbithole-resort-1231-ea.json`, EA 1.69, town lane set `rabbithole-cloud-1231d-ea169` (no build of its own). Fixed lot `0x08F30054A57E8950`.

- `rhcloud-resort-on` (repro `rhcloud-resort-ip-1231`, `RabbitHoleCloud=1`): born game, snap counts, camera on a community lot more than 700 m from the resort, cloud, page in, compare, cloud again, hold the save, save, compare, reload, compare.
- `rhcloud-resort-off` (repro `rhcloud-resort-ip-1231-off`, `RabbitHoleCloud=0`): the same lot must be refused (`pinned: rabbit hole` or `rabbit hole (never out, docs/370 sec. 201)`), no save.

Harness additions: step key `farFrom` (camera lot must be more than N m from a point, else HOLLOW; one retry with a farther lot) and `{{hex16:NAME}}` in step text (lot id as the native log pads it).

## How it can fail

- The queue's `logRequire` and `logForbid` lines, `scriptErrorsMax: 0`, a `mustMatch` on a step (counts differ, no `rh-keep` line, refusal in the ON job, a re-cloud in the OFF job).
- HOLLOW: lot not of type `community:kEP10_Resort`, no tower on it, camera lot not far enough.

## What a PASS does not show

- Other resorts, other rabbit hole classes, other worlds, BP.
- The save is held before completion, so it does not show an unheld save.

## Pre-mortem

1. The fixed lot id is built with `System.String.Concat` through `reflect_call`, never run live: the job stops at the resort type check.
2. A visitor or effect changes object counts between snap and compare: false FAIL.
3. The mod keeps the resort loaded although the camera is farther than 700 m: the re-cloud is refused and the retries run out.
4. The second far lot is not far enough either: HOLLOW.
5. The compare after reload shows door-jig losses on set `1231d`: the FAIL would belong to the town lane.
6. A `picker_play` status read comes before the born marks exist: a `mustMatch` fails on a correct build (the steps have `until`, not run).

## Static review (author's own reading of the diff d5b1a697a1..31362bc6cc; no independent reviewer)

1. [verified] `tools/harness/fixes-require.ts:187-193`: `farFrom` fails as HOLLOW when the distance is not above N, including a missing `lot_centre` (NaN). The check is skipped when `ok` is false, which fails the step on its own.
2. [verified] `tools/harness/fixes-require.ts:175-184`: the retry runs only for a distance miss on a lot taken from the last `pick_lot`, once; `vars` is updated only after the second camera succeeds, and the second answer is checked again.
3. [verified] `tools/harness/repro.ts:343-345`: `far` replaces the answer and the failure only when a retry ran; otherwise the first miss stands. `picked` is set from every `ok` `pick_lot`.
4. [verified] `tools/harness/walk-target.ts:151-158`: `hex16:` pads to 16 digits; `hex:` and plain names are unchanged.
5. [verified] `tools/harness/repro-loop.ts:278` only allows the `farFrom` key for `repro` steps. Self-check cases: `fixes-require.ts:448-450`, `repro-wiring-selftest.ts` `farMissHit` / `farMissTwice`.
6. [verified] No file under `mods/` or `native/` differs from d5b1a697a1; no shipped default changes. Both jobs start a new game; only the ON job saves, under its own name `RhResort-1231-on`.
7. [inferred] Household exemption: the lane adds no teleport, fake or save-changing path.
8. The 1537 added lines of `repros.json` were read as a step list, not line by line.
