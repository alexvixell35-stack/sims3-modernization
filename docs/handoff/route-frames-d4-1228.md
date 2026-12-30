# route-frames group D4 (branch bugfix/route-frames-d4-1228, base 73326d37b)

Goal: no class, struct, closure or delegate of ours in a frame during a route plan. Plans stay asynchronous (not open60.md "fix A").
Fix forms per method: route1228 scratch notes open60.md and open60-c.md.

Fixed. Tests (2026-12-28, after PeBreak and fire): builds 1.67 and EA 1.69, waitinglocals, saveaudit, householdexempt, fireclip, farfire, firecount, fireleftover, firedoorkeep, firenre PASS; woohoosnap, socialjigclip, bunkmakebed, sinkfree, stairnear PASS earlier. hookbodies FAIL only on RouteBackoffHook rows (from the base branch; group B has the allow lines). Game not run.

Fixed:
- WhsBegin: token overload plus WhsNear; frozen callers keep the 3-argument wrapper.
- SjcBegin2: both plans; case read again in SjcIgnore / SjcMoreJig / SjcPlanned.
- SnfTryJoin: SnfJoined / SnfAdd helpers.
- SnrAfterPlan: SnrNearRoute helper.
- BkRoute: already fixed before this lane (live BkRouteHook.RouteHook and BkRouteT hold a token; BkRoute(BkCase) runs only from the frozen RouteHook_v035). Strict entries added as a guard.

- PeBreakHook.RunHook: `PeNoteLock` (never sleeps) holds the PeLock; RunHook keeps only `this`. Two allow lines added (hookbodies), two no-sleep lines dropped (waitinglocals).
- FrPlan / FrNear / FrSteps / FcpPickTile: cherry-pick of route-frames-d3 7b9992a18 (SaveHold number; sort in `FcpTiles`). Its group C STRICT block was left out (not on this base); the four names are in this lane's list. Merging d3 will conflict in waitinglocals/run.ts: keep d3's block.
- DsRepair closure: NO FIX. Every path is a save or a plain task: DsBeforeSave (CloudedSaveBarrier.cs:587) reaches it at DesimSave.cs:1135, via DsHouseholdSave (:1102, :1111; then :360, HhbSave :408) and via DsShortSave (:1168 to :649, DsShortRepair :742); DsPetTick (PetStock.cs:52) runs only from DsResumeTick (DesimSave.cs:1304, not during a save), from UdTick (UnloadDesim.cs:639), from CbStep (CloudedBorn.cs:2840, :2952) inside CbTask.Simulate (:2941). No Sim's own task, so it is never written.
- Strict list on the 73326d37b bodies fails on types held: WhsBegin (BuRec, BuSlots, WhsCase), SjcBegin2 (SjcCase), SnfTryJoin (SnfPend), SnrAfterPlan (BuRec), PeBreakHook.RunHook (PeLock), FrPlan (FireReachPolicy argument), FrNear, FrSteps, FcpPickTile (FireReachPolicy, sort closure). Script: route1228 scratch `d4-oldcheck/strict-old.ts`.

Left:
- hookbodies allow lines for the RouteBackoffHook rows: group B carries them.
- Callers one level up: checked only JigStart/JigBegin (clean) and UseStart (still has its BuCase local `k` across no sleep of ours; BuBegin belongs to another lane). Not checked for SnfTryJoin, SnrAfterPlan, WhsBegin beyond UseStart.
