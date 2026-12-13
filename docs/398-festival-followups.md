# 398. Festival follow-ups (2026-12-09, `bugfix/clouded-festival-followups-1209`, built, NOT RUN)

Follow-ups of docs/370 §164 (festival lots cloud outside their window, `kCloudedFestivalLots`, default off). Same switch, no new switch;
both changes only act while it is on. Counters 6111-6112 (registry `fixes-6111`). Ledger docs/51 §751.

## 1. Speed-aware page-in lead (decided by Rodney)
The window rule (`CloudedFestivalCore.InWindow`) pages a festival lot in 1 sim hour before its opening. A page-in takes the same real
time at every game speed, a sim hour passes faster at Double / Triple / Ultra, so a fixed 1 h lead can end after the opening at high
speed. `CloudedFestivalCore.Lead(base, speed)` = base x speed (1 normal / paused, 2 double, 3 triple, 4 ultra, the factor
`CloudedSliced.SpiEtaMs` uses; clamped 1..4). `FlLead()` reads `Gameflow.CurrentGameSpeed`; used by the re-cloud refusal (`FlRefusal`), the live
rule (`FlDue`) and the `festival-state` read-back, so the page-out refusal and the page-in rule agree. Only ever earlier (a wider
window): a household / selected / unknown lot is unaffected (RecloudDecide refuses those before, the window only holds a lot loaded).
Counter 6112 counts page-ins that were due only through the widened lead (none of kick, job, base-lead window). Cost: at Ultra a lot
stays loaded up to 3 more sim hours around the opening; no exactness change (a loaded lot is vanilla).

## 2. Late kick in a yielding context (I-742-6)
EA's `SeasonalLotMarker.SetSeason` resets Sims and intersecting objects (`SetObjectToReset`, `Simulator.Sleep(0)` x2) and regenerates the
imposter (`World.RegenImposter`) only when `Simulator.CheckYieldingContext(false)` is true [verified, SeasonalLotMarker.cs 812, 853, 1010].
The page-in replay's kick (`SmKick` from `FlMarkerReplay`) ran in whatever context the page-in came from. `CloudedFestivalCore.KickRoute`:
unknown scope = skip (unchanged: alarms only), yielding = kick now, else the kick goes to a one-shot task (`FlKickTask`, a `Task`: its `Simulate`
yields). The task drops itself when the world shuts down, the active household is unknown, or the lot no longer has exactly one marker (lot
re-clouded meanwhile: the next page-in replays from its logged season). Counter 6111 counts deferred kicks. Lines:
`festival-kick lot= deferred yielding=1` (ok), `deferred dropped` / `deferred yielding=0` / `festival deferred kick threw` (forbidden in the queue).
Whether the existing page-in path was already yielding (the born task `CbTask` is) is not proven statically; the route makes it independent of that.

## 3. Festival hours from data: already so (no code)
`FlHours` reads the marker's `kTimeToTurnOnSearchLights` / `kTimeToTurnOffSearchLights` (reflection, EA's own constants) and, when
`kUseVenueTuningForLights`, the venue's `MetaAutonomyTuning.HourOpen / HourClose` through `MetaAutonomyManager.GetTuning` at runtime
[verified, SeasonalLotMarker.cs 333-356 + CloudedFestivalLots.cs FlHours]. 8-23 is only the fallback when the field or the tuning is absent. The EP8 venue
XML is not in game-copy, so the values EA's tuning gives stay unread offline; the `festival-out ... open= close=` line records them at the first run. Nothing to change.

## 4. EA 1.69 mapping: not done here
EA laptop work (no decompiled 1.69 copy on this machine); the hooked methods are plain `Lot` methods mapped by name at patch time.

## Quality
`tools/selftest/festivalcloud`: 78/78 asserts; `covmut.ts` condition coverage 94/94 outcomes (47 conditions), hand mutants 45/45 killed
(7 new: no widening, no clamp high, clamp 3, zero speed, unknown kicks, always now, always defer). Glue (speed read, `FlKickTask`) is game-only,
covered by the queue lines.
Queue `clouded-festival-followups-1209` (CORRECTNESS, same two repros as `clouded-festival-1209`, NOT chained). Builds
`ts3fixes.package.clouded-festival-followups-1209` (switch off, 1208o tunings key by key) and `-on` (+ SeasonReplay, AlarmCarry, AlarmCarryAll, FestivalLots).
Not checked live: speed read at Skip (maps to 4 like the ETA), deferred task order against the page-in finish.
