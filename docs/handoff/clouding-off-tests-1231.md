# Clouding switched-off tests: L1 (2026-12-31)

- Branch `test/clouding-off-1231` (from `merge/clouding-final-1231` 8958879b72), worktree with `game-copy` junction. Not pushed.
- Queue `tools/harness/queues/clouding-off-l1-1231-ea.json`, repro `clouded-catchup-generic-all-sv`, pins `clouding-off-l1-1231-ea169`. About 16 min (test plan estimate, inferred).
- Checks (after the audit fixes): preflight 48 ok 0 warn, dry run rc 0, test-audit --at write rc 0, queue-wiring, repro-wiring (34), repro-loop, fixes-require self-checks PASS.
- Not run: game, gate, selftest-all.
- Unproven: junkpile, dishwasher, terrarium can be bought and placed on this install (else hollow); a LizardAnole fits the terrarium (else pet=0, hollow); the lot dishwasher handle and pet survive the re-cloud (else FAIL at the end read). `catchupplace` hand-arms dishwasher and terrarium, so a PASS does not prove EA's own producer alarm is carried or the exact caps.
- Better producer test ops and unrun repros are on `dev/test/clouded-four-on-1229` (needs a rebuilt package; not used here).
- Next: gate, then run the queue (Lenovo). L2 to L6 and A1 to A6 are not started.

## Audit fixes (2026-12-31): compiled, not run. DO NOT run before the gate

- Findings 1 and 3: queue and repro use `armed=ea`, `catchupalarms:junkpile`, `catchuppage-repick`, JunkPile :2+ with a third hour 4 / 12 pair; the re-cloud log check captures the `page lot=` line.
- Findings 4 and 5: `catchupend:dishwasher|terrariumdirt` (running=0; pet and dirty), checked before the re-cloud (hollow) and after the page-in (FAIL); terrarium stocked as DebugImmediateStock; both test alarms at 8 h. Dishwasher and terrarium are now required, clothesline and chocolate are best effort.
- The end reads alone do not prove the switch: an alarm EA fires by itself also clears the dishwasher. The `mechanisms=` logRequire lines carry that.

## Set build (done 2026-12-31)

- `clouding-off-l1-1231-ea169`, lineage `clouding-off-l1`: ts3fixes built from a42ca7a144 (d4ffd3e19598, no compile fix needed); asi 0019829502ca, ini 97fee2168f79, agent 5861cf75edf7 are the clfinal1231c-ea169 files. Pinned in the queue.
- Left: gate with `--base 8958879b72`, then the queue run.

## Follow-up job (not built, not run): `clouded-catchup-save-household-sv`

A PASS of the first job proves 3 of 11 catch-up callbacks on one lot with no household. Wanted before the feature goes ON.

Blocker [verified in code]: `CxPickOk` (`CloudedCatchUp.cs:616`) picks only lots with `Household == null`, and no `CloudedBornCheck` op
reads objects or alarms on a chosen household or NPC lot. So it needs new test-only ops and a rebuild first:

- `catchuppick-npc`: a marked residential lot with a non-playable NPC household, same refusal checks; answers `pick lot=`.
- `catchupcontrol:<hh|pick>`: one line `control lot=0x... alarms=N next=... dishwasher=... pet/dirty=...` for the active household's lot or the pick.
  Read only. Never places or arms anything on the household lot.

Steps, two arms of one queue (ON: the three generic switches and `kCloudedCatchUp`; OFF: all four off), a repro per arm with `save: run.repro`:

1. `dialog_expect` 900 s before every `load_world`; new game, mark, `main_menu`, second new game with `hold` (first job steps 0-18).
2. `catchupcontrol:hh`, keep the line. `catchuppick-npc` (hollow if none).
3. Page in, place and arm the three families, `catchuprecloud` (first job steps 20-36).
4. Advance the clock, `recloud-in`, then require per family, bound to `lot=<pick> ... path=recloud ... pick=1`
   (OFF arm: forbid those three lines and require the `catchupend` reads to show the state not advanced).
5. `catchupcontrol:pick`, then `catchuprecloud` again, so the lot is clouded at the save. Confirm `recloud out` for the pick before saving
   and do not page it in between.
6. `save_game` (harness save name), `main_menu`, `load_save` (with its own `dialog_expect` of 900 s).
7. `recloud-in` or `catchuppage`, `catchupcontrol:pick`: same objects and state as step 5; no second run of a callback already caught up.
8. `catchupcontrol:hh`: same object and alarm facts as step 2 apart from what elapsed sim time explains. A forbid on any
   `clouded-catchup:` line naming the household lot id.
9. Forbids as in the first job, plus the save-failure lines `queue.ts` adds for saving jobs.

Check before writing it: whether a re-clouded lot survives a save and reload as clouded in this flow (`clouded-saveload-catchup-sv` covers the
born/deferred path, not re-cloud; it is also NOT RUN), and whether the NPC household's Sims block the re-cloud.
