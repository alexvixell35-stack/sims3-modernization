# Handoff: generic object cloud build (docs/376 GC-1..GC-3), 2026-12-05

Branch `gaps/generic-cloud-1205` (from `gaps/clouded-integ-1205b` 9196a2430), worktree `.claude/worktrees/generic-cloud-1205`.
Rule: docs/376 §11 "clouded = away" (merged to master d068b8f1e). Ledger §670.

## Done (GC-1)
- `CloudedCore.cs`: `GenericLift` (static, never set yet, so no behaviour change), `HookResult.Foreign` (a non-catalogue
  hook pin dropped under the lift; identity rules H1-H9 still apply), pure `BehaviourOf(BehaviourFacts)` with buckets
  HOUSEHOLD, BUSY, UNREADABLE, LISTENER, TASK, STATIC-REF (re-cloud only), TIMED-OUT, TIMED-LOCAL (pins until GC-9),
  TIMED-KNOWN (clouds only with catch-up on), STATIC; `BehaviourLine`; M3 list `LotLocalEvent`.
- Selftest `tools/selftest/cloudedcensus` `Generic()`: every bucket, fail-closed, lift off/on, identity under lift.

## Next (GC-2 + GC-3), Sonnet, ~1.5 h
1. Counters: `tools/registry.ts reserve fixes` is BROKEN for this range: it handed out 1994-1999 (used by unseenoutfitdefer
   kOd=1981..1999, now reserved as `registry-fix-1205`) and then 2000-2005 over dalexlol-pr153's 2000-2001 (`release
   fixes-2000` then released his row; restored by hand in the main checkout's registry-reservations.json). Reserve, then grep
   `mods/ts3fixes/src` for the slots before using them; fix the allocator's overlap check on a harness branch.
2. Switch `[Tunable] public static bool kCloudedGenericClass = false;` in `Instantiator.cs` next to kCloudedFutureReplays;
   `CgOn() = ShortcutOn("cloudedborn") && Instantiator.kCloudedGenericClass`; set `CloudedCore.GenericLift = CgOn()` in
   `CbMark` beside `FutureReplaysLift` (CloudedBorn.cs ~276); add bit `1 << 11` for it in `CldHooksReset`'s ctx.
3. New `CloudedGeneric.cs` (partial Fixes), facts per object g on lot L:
   - Household: `IsPlayerSim` of any Sim in `g.ActorsUsingMe`, `ReferenceList`, `RoutingReferenceList`, parent/inventory owner;
     lot facts already keep household lots loaded. Busy: `g.InUse`, parent is a Sim, inventory owner is a Sim.
   - Alarms B1: `Lot.AlarmManager` and `AlarmManager.Global` `mGameObjectIndex.TryGetValue(g)` (live, per object); B2: one walk
     of `mTimers` per mark (reuse `CxReflect()` fields `sCxTimers`, `sCxCb`, `sCxOwner` in CloudedCatchUp.cs) mapping
     `CallBack.Target` -> timers. Per timer: `CxAllowed(cb) != null` = Known; target == g or an `ObjectComponent` whose
     `Owner` is on L = Local; static target or anything else = Out; unreadable = Unreadable.
   - Listeners B3: walk `EventTracker.mListeners` once (field via reflection, see Batch582bLogic.cs:627); match
     `EventListener.Key == g.ObjectId.Value`, `TargetObject == g`, `DelegateListener.mProcessEvent.Target == g`.
   - World events B4: every static delegate field of `typeof(World)` (public and private `s*EventHandler`), `GetInvocationList`
     targets == g (or its component) and `!CloudedCore.LotLocalEvent(field.Name)` -> WorldEvent.
   - Task B5: instance fields of non-catalogue chain levels whose value is non-null, not a GameObject, and an `IScriptLogic`.
   - Static ref (GC-3 M4): a `RecloudCore.FieldScan` over non-catalogue assemblies, fields of GameObject / IGameObject type or
     IEnumerable of them; ids -> field name; re-cloud only.
4. Wire: `CldHookPin` (CloudedCensus.cs ~283): `if (!h.Pins && h.Foreign && CloudedCore.GenericLift)` -> facts -> BehaviourOf;
   pin = "generic " + why, key = "generic " + BucketName; log `BehaviourLine` once per type and per pinned object.
   `CldPinOf` unknown-scope line: skip when `sCldLiftWb >= 0 && CloudedCore.GenericLift` (else every foreign class logs
   "disagree"). `RcObjectsRefusal` (CloudedRecloud.cs:450): under CgOn, foreign objects go through BehaviourOf with
   Recloud=true instead of the class refusal. `RcBuildStatics` (:649): all assemblies under CgOn (M4 page naming).
   Leave `CbKeepKind` (kept rabbit holes / role givers stay catalogue-only, fail closed).
5. Build ts3fixes (repo build script), register `ts3fixes.generic-cloud-1205` in builds.json with sha256.
6. Queue `tools/harness/queues/generic-cloud-1205.json` (correctness, NOT armed): copy `clouded-integ-1205b`'s job shape;
   jobs: Dragon Valley (eggs), Monte Vista (wood-fire oven), Lucky Palms (wishing well), Sunlit Tides (sauna), one heavy-CC lot
   on the player baseline; switches kCloudedBorn + kCloudedGenericClass read back (regex with regexCases), logRequire
   `^cloudedgeneric: type=\S+ asm=\S+ bucket=`, scriptErrorsMax 0, household-untouched check, BP 10 min. Dry-run it.
7. docs/376 §11.5 state column + PLAN line + ledger I-670-12 (lot-local placed-in-lot filter) in the same commit.

## Risks
- Under the lift the class-name cross-check no longer covers foreign classes; the only guard is BehaviourOf + fail-closed.
- B1 per object is live, B2 is a per-mark snapshot: an alarm targeting g added between mark start and g's lot is missed [I].

## Done (GC-2 + GC-3, 12-05)
- `kCloudedGenericClass` (default off) + `CloudedGeneric.cs` + the sites (docs/376 §11.6). No new counters (log lines only), so no
  registry slots taken. Lot-local list trimmed (I-670-12, docs/51 §670 cont.).
- Build `ts3fixes.generic-cloud-1205` (sha256 3e59a36541dd, tuning fce434a77dda, commit b863fa390; `game-copy/ts3fixes.package.generic-cloud-1205`, `build-fixes.ts --name
  ts3fixes-generic-cloud-1205 --on` the c1205b2 clouded set + kCloudedGenericClass); native and agent unchanged (c1205b).
- Store census repros dv/mv/lp/st/mh copied from master into this branch's repros.json (identical entries: take master's at merge).
- Queue `tools/harness/queues/generic-cloud-1205.json` (7 jobs, dry-run clean, NOT armed). Arm after `clouded-integ-1205b`.
- Master merge into this branch aborted: 11 conflicts (branch carries the unmerged clouded-integ chain); merger's job.

## Next
GC-9 (alarm end or park): until then every TIMED-LOCAL / TIMED-OUT store object pins (expected in the queue's lines).
