# 3203: the Insane random pass (insanepick, insanelocallot, insanefallback)

2026-12-22. Decompiled code only. Built, NOT RUN in game. All three switches default ON. One swap of
`Autonomy.TestInsaneAutonomy(CommodityKind, bool)`, installed when any of the three is on at load. Counters 32832-32842
(block `fixes-32832`, 32843-32847 spare). Code: `mods/ts3fixes/src/InsaneRandom.cs`, check `InsaneRandomChecks.cs`,
repro `insanerandom-force`, queue `tools/harness/queues/force-insanerandom-1222.json`.

`RunAutonomy` calls `TestInsaneAutonomy` first for every Insane Sim. When the Sim is idle (no conversation, no debuff,
empty queue, local autonomy allowed), EA tries up to `kInsaneTraitChancesToTestRandomInteraction` random pairs of the lot
map and the Sim's inventory map, pushing the first that passes its Test [verified].

## 1. insanepick (performance, plus the catch guard)

EA builds a new list of every pair of both maps on each such pass: one entry per advertised commodity, so thousands on
a furnished lot and more on the world lot. Each failed try then pays an O(n) `List.Remove`, which drops only one copy,
so a pair that advertises several commodities can be tried again in the same pass [verified].

The rewrite keeps:
- EA's weighting: a random index over the summed list counts, walked in place;
- the same Test, the same push, the same tuning value;
- EA's map removal for a pair whose Test throws.

What changes:
- tried pairs are skipped (bounded redraws);
- the copy is gone;
- the catch no longer dereferences a null lot. EA's catch reads `lotCurrent.Map` even when the pair came from the
  inventory map and `lotCurrent` is null; counter 32836 counts these.

Any error in the rewrite runs EA's body instead (32834).

## 2. insanelocallot (EA intent)

EA uses `mActor.LotCurrent` (or the override lot). On a street or in an unlotted park that is the world lot, so the
random action can be any world-lot object in town, which means long routes. Normal local autonomy
(`ScoreInteractionsForLocalAutonomy`) replaces the world lot with `FindClosestLotForLocalAutonomy()` [verified]; this
switch does the same. With no closest lot there is no random action this pass, and normal autonomy runs. An explicit
override lot is kept. With `insanepick` off, EA's body runs on the chosen lot through the override field it already
reads.

## 3. insanefallback (EA intent, behaviour change)

`kInsaneTraitChancesToTestRandomInteraction`'s TunableComment ends: "... before going to a fallback plan of choosing a
random commodity to find the best action of." The code never had that fallback: it returns false and normal autonomy
runs [verified].

Built:
1. Pick a random commodity with candidates in the lot map.
2. Run EA's `FindBestActionForCommodityOnLot(commodity, lot, prioritizeDistance: false, Autonomy)`.
3. Push the result with EA's `ConsiderPerformingAutonomousAction`.
4. If nothing is found, give `RunAutonomy` its scoring table back (EA's `FindBestAction` cleared it) so the normal pass
   runs as before.

**Risk (flagged):** Insane Sims act noticeably more at random when the random tries fail. That matches the trait's text
but is a visible change. The cost is about one normal autonomy pass, which runs anyway when the fallback finds nothing.

## 4. Switches and counters

| switch | tuning | default | counters |
|---|---|---|---|
| `insanepick` | `kInsanePick` | ON | 32832 rewrite passes, 32833 would, 32834 errors, 32835 tries, 32836 null-lot throws guarded |
| `insanelocallot` | `kInsaneLocalLot` | ON | 32837 world lot replaced, 32838 would |
| `insanefallback` | `kInsaneFallback` | ON | 32839 searches, 32840 found, 32841 would, 32842 errors |

No tuning value, player order, lock or route is changed. Selectable Insane Sims are covered too: no teleports, fakes or
save changes are involved.

## 5. Proof plan

`InsaneRandomCheck` steps on the sim thread, off arm then on arm:
1. **prep:** cancel the household's queues (test save only).
2. **pick:** call `TestInsaneAutonomy` 20 times with `addToQueue` false for the first Sim meeting EA's entry conditions,
   timed.
3. **lot:** run the lot rule with the world lot as the active Sim's current lot.
4. **fallback:** run the fallback on the active Sim's lot with `addToQueue` false.

Expected:
- off arm: each line `verdict: BROKEN` (would counters);
- on arm: each line `verdict: FIXED`;
- errors stay 0.

When no Sim meets the conditions, `pick` sets one up: a Sim with an empty queue loses its negative moodlets, and EA's
`mForceRunLocalAutonomy` stands in for "on screen" during the calls. The step polls for up to 90 s. A `NOSIM` pick after that is a
setup miss. No verdict from the game yet (2026-12-22 load: `NOSIM`, before this set-up existed).

Load of 2026-12-22: off arm BROKEN for all three switches (random picks passed in 11 and 6 of 20 calls). On arm: only 1 of 20 calls reached the
rewrite, passed 0, no verdict. The check was wrong: it set EA's `mForceRunLocalAutonomy` once, and `insanefallback` runs EA's
`FindBestActionForCommodityOnLot`, which ends with that flag off. The check now sets the Sim up before each call, and a verdict needs at least one
random action that passed, in both arms. The same EA method also empties the lot override. `insanefallback` now puts both back, because
`RunAutonomy`'s normal pass, which follows a fallback without a find, reads them.
