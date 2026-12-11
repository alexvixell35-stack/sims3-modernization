# 702. houseboatlegcut: the stranded NPC's houseboat leg that the unseen-NPC deadline cuts is planned again on every try

Written 2026-12-11. Static analysis of the fork's run logs (hitch ranking 1211, 1302 deduplicated ts3native logs) plus the
code of docs/853 §2 and docs/202. Built from code, **default off, not yet run in game**. Switch `houseboatlegcut` (ts3fixes),
counters 6941-6943 (moved 2026-12-11 from 6920-6922, which post/career-1204's carpoolmisshh already used unreserved). Needs `houseboatlegmemo` on (ON in v0.3.4).

## 1. What the logs show

- The second-largest sim-thread hitch function across all logs is `ScriptCore.Route.Route_PlanFromPoint` (533 hitches, 232 s;
  p95 767 ms). In logs since 12-05, its named caller is `RouteBackoffHook.PlanFromPointAsyncBody` (cause `sync-plan`).
- Every PlanFromPoint plan that ran on the sim thread for >= 150 ms, by context (`route async: sync plan N ms, IC
  PlanFromPoint, reason NoStart`, the `ufplan: kind 2` line after it and the `houseboatlegmemo` line between them):
  **143 of 314 plans (35.8 s of 88 s) are one case**: a houseboat gangway leg of an unseen NPC, `why 0 marked cut`, cut at
  ~230 ms, followed by `houseboatlegmemo: skip record N ms, cut, gangway leg, start ... (16.5 m, Docked)`.
- It is the same Sim and the same spot again and again: Akoni Kahale at 573.5,1447.1 (22.2 m from its gangway) and Rubisel
  Ichtaca at 736.8,1114.4 (16.5 m), 4-8 times per 38-min Isla Paradiso soak (phase-20261204-1832, -20261207-0633,
  -20261209-2007, -20261209-2304, -20261210-0055, -20261210-1931, -20261210-2007 ...). Each one is a 230-250 ms sim-cpu hitch.
- Rubisel Ichtaca at 736.8,1114.4 is the docs/853 §1 case: there the uncut leg from that spot was measured at 1118-1139 ms,
  FailedBecauseNoPathToDestination, and houseboatlegmemo answered the repeats.

## 2. Why houseboatlegmemo does not catch it [verified in code]

- `UfPlan` (UnseenFallback.cs) runs the kind-2 leg; HlmPre looks the leg up, `UfPlanBody` marks it (unseen NPC, why 0), and
  ts3native's unseen-NPC deadline cuts it (`UfSend(2)` true). `UfPlanBody` then sets `last.Cut` and returns the plan's result,
  `FailedBecauseNoPathToDestination`.
- `HlmPost` records only an uncut no-path leg ("a leg that ran, was not cut short", docs/853 §2), because a cut plan did not
  search to the end. So the leg is never recorded, never answered, and the next try home plans it again (~230 ms, same cut).
- UfPlanBody's own memo of a cut (`sUf.Cut` / `NoRetry`) lasts `kNoRetryMs` = 1500 ms; the repeats come minutes apart.
- houseboatgangwayrescue marks a Sim only from a recorded or answered leg, so it never fires for these two Sims: they stay
  stranded and the cycle (GoHome fails, autonomy picks GoHome again, the leg runs again) goes on all session.

## 3. The fix (HouseboatLegMemo.cs `HlmPost` / `HlmPre`, HouseboatLegMemoCore.cs `Decide`)

- With `houseboatlegcut` on (and houseboatlegmemo on), a cut no-path leg with no Sim or vehicle blocker is recorded like an
  uncut one, flagged `Cut`, for the same `kHouseboatLegMemoHours` window and the same key (router, start 0.5 m, goal 0.5 m).
- A repeat is answered with `FailedBecauseNoPathToDestination`: the result EA already gets for the cut leg now. EA's
  `EnterHouseboatThroughGangway` / `EnterHouseboatThroughBoat` read only `Succeeded()`, so the outer route ends as before.
- An answer that stands for a cut entry also does what UfPlanBody's cut path did for the plan (`UfNotAFailure`'s key): it
  drops the backoff and failrepeat entries of (router, destination). For kind 2 nothing else of that path is read.
- houseboatgangwayrescue sees the recorded and answered cut leg as it sees an uncut one (`HgrNote`): the existing, shipped
  rescue may then place the unseen NPC on its Docked houseboat after its GoHome fails (EA's `PlaceSimAtEntrance`, all of
  docs/853 §3's limits). That is the rescue's designed case; the cut only hid it.
- Switch off: `Decide` returns `kSkipCut`: the leg is skipped as before, only counter 6943 counts it (the off arm sees the
  bucket). Household, selected and unknown-scope routers stay exempt (`HouseholdExempt`); a cut exists only for an unseen NPC.
  No hh variant: no household Sim is ever cut or recorded.
- No hook: the code runs in UfPlan's existing kind-2 path; `ShortcutOn("houseboatlegcut")` is read per leg.

Counters: [6941] cut legs recorded, [6942] answers that stand for a cut entry (also in [1379]), [6943] cut legs left
unrecorded with the switch off. Log: `houseboatlegmemo: recorded, ... leg N ms cut`, `answered, ..., stands for N ms (cut)`.

## 4. Pre-mortem (how this could go wrong)

1. **The cut leg would have found a path.** The memo would then hide a working leg for 2 sim-hours. Against it: the cut
   result is already the no path EA acts on today, every repeat is cut the same way (143 of 143 in the logs), and the uncut leg
   from Rubisel Ichtaca's spot was measured as no path (docs/853 §1). The key needs the same start (0.5 m) and goal (0.5 m),
   so a Sim that moved, or a houseboat that sailed, misses the entry.
2. **The rescue now fires for these Sims.** Intended (docs/853 §3's case), but it is a placement: only unseen NPCs, only
   after EA's GoHome failed, at most once per Sim per sim-hour, within 40 m of a Docked houseboat. A seen Sim never had the cut.
3. **The world changes inside the window** (a dock or path built): as for uncut entries; the window is EA's houseboatlegmemo
   value, not a new number.
4. **Missed side effects of the cut path**: `sUf.Cut` (1.5 s no-retry) and `UfGuardNote` (a log line) are not run for an
   answer. The no-retry window only stops repeats within 1.5 s, which the memo answers anyway.
5. **Switch read once at load?** No: read per leg, so both arms of a runtime A/B are valid.

## 5. Static review

- HlmPost's early return for a non-no-path result and its log text for a skipped leg are unchanged; only the cut branch is new.
- Record keeps its old 10-argument overload (uncut), so callers and the existing selftest are unchanged.
- An entry replaced by a newer record takes the new record's flag (selftest).
- Counter slots 6941-6943 are below `kCounterSlots` (8720), reserved through `tools/registry.ts` (`fixes-6941`).

## 6. Tests

### 6.1 Offline (done)
`node tools/selftest/houseboatlegmemo/run.ts` (Decide truth table, cut flag kept, cleared on replacement, window). Hand
mutants, each caught: blocker ignored, switch ignored, flag dropped, old overload marks cut, uncut legs skipped. build-fixes
(refs-resolve 0).

### 6.2 Held A/B on the Deck: `~/dev/ts3-runs/spool-hold/hblegcut1211.job.json` (not run)
Isla Paradiso natural soak, ts3fixes built with `--on houseboatlegcut`, runtime switch A/B. Pass: on arm `houseboatlegcut_recorded
>= 1`, `houseboatlegcut_answered >= 1`; off arm `houseboatlegcut_skipped >= 1` and 0 recorded; on arm fewer
`houseboatlegmemo: skip record .* cut` lines and fewer `sync plan .* IC PlanFromPoint` hitches with a houseboat leg; no script
errors; npcstallend and standwait timeout counts not above the off arm.

Slot note: the held jobs `hblegcut1211on` / `hblegcut1211off` use the proof package `ts3fixes.package.hblegcut-on-1211` (commit bfbc8f429), built with the old slots 6920-6922; their `reflect_get` steps read 6920-6922. Read those runs' counters at the old numbers (6920 recorded, 6921 answered, 6922 skipped; career-1204 is not in that package). Behaviour is the same; only the slot numbers moved.

### 6.3 Held A/B result (2026-12-11, Deck, one 38-min Isla Paradiso soak per arm, no crash)
Off arm: proof package of 018bcb695 (slots 6920-6922). On arm: rebuilt at e3cd706b9 (slots 6941-6943, only the slots moved),
because the job preflight refused the older package after the slot commit.

| | off | on |
|---|---|---|
| sync PlanFromPoint >= 150 ms, all / houseboat gangway leg | 4 / 1 (234 ms) | 3 / 2 (449 ms) |
| houseboat cut legs by Sim | Ferdinand Felipe 1 (FollowCelebrity, at Rubisel Ichtaca's spot 736.8,1114.4, no home gangway) | Akoni Kahale 2 (573.5,1447.1, 22.2 m, Docked) |
| recorded / answered / skipped (cut) | 0 / 0 / 1 | 2 / 0 / 0 |
| houseboatlegmemo recorded / answered (1378 / 1379) | 0 / 0 | 2 / 0 |
| houseboatgangwayrescue marked / rescued (1382 / 1383) | 0 / 0 | 2 / 0 (Akoni Kahale, Sea Spirit) |
| sim-cpu frames >= 500 ms in play, max | 2, 822 ms | 3, 644 ms |
| hitch_watch over_500 / max | 0 / 478 ms | 4 / 665 ms |
| npcstallend lines | 34 | 28 |
| script errors | none (NRaas ErrorTrap load correction log only) | same |

Reading: the switch works as designed (cut legs recorded, rescue now marks Akoni Kahale), but this pair has no answered
repeat: Akoni Kahale's two legs came ~7 sim-h apart (ticks 575717 / 592297), past the 2 sim-h memo window, so the second leg was
planned and recorded again. The natural case was rarer than in the 12-04..12-10 logs (1-2 legs per arm, not 4-9), so the
hitch saving is not shown; rescue marked twice and rescued 0 by the soak's end. Proof status: switch fires in game; hitch
effect not shown.
