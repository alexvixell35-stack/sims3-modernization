# 2073: a hired performer whose show could not start still bills the household and says "all done"

2026-12-16. Static: decompiled game code. Run in game 2026-12-16 (below): PASS.

Switches (default on): `performernoshow` + `performernoshowhh` (EA bug; only the active household is ever charged, so the hh twin does the real work: it decides when the lot's `EffectiveHousehold` is the active one, the base switch for every other lot, where only the notice is suppressed). Code:
`mods/ts3fixes/src/PerformerFix1216.cs`, rule in `PerformerFix1216Core.cs`, self-check `tools/selftest/pnsfix1216`, status op `PerformerFix1216Check`. Statics `sPns*`.

1. **performernoshow** [verified]. `PerformerSituation.ShowSituation.Init` forces the `StartShow` interaction with callbacks `Arrived` / `Failed`. `private void Failed(Sim s, float x)` does
   `Parent.SetState(new LeaveLot<PerformerSituation>(Parent));`. `LeaveLot.Init` calls `parent.ChargeForService(OnServiceDone)`, which bills the household the full `Cost` (450) when `!mbHasCharged`
   (and `Lot.EffectiveHousehold.IsActive`); the ShowSituation's CleanUp calls `Parent.CleanUpShow()` -> `NPCLeavingMessage(LeavingReason.NPCJobDone)`, the "Looks like I'm all done here. That'll be X" notice.
   So a DJ / singer / magician / performance artist who could not start the show (StartShow failed) still charges the player and claims the job is done.
   Hook: `Failed`: when the switch applies, set the parent's private `ServiceSituation.mbHasCharged` and `mbTriggeredLeavingMessage` to true, count it, then EA's body. `ChargeForService` sets
   `mbHasCharged` itself and still invokes its callback when it skips the charge, so the performer leaves normally; `NPCLeavingMessage` shows nothing once the flag is set. Switch off: EA's body only.

Also checked, nothing added: other services' failure paths do not bill. Maid / repairman / bartender `TimeToRoute` is the normal end after the job (the charge is owed). `RouteToLot` route failure only exits, no charge.
The EP4 dancer's stereo failure shows `CantReachObject` and does not go to `LeaveLot`.

Save safety: nothing saved; counters 24560-24563 (would / skipped npc / skipped hh / errors). The two flags are runtime fields of a situation.

**In game** (2026-12-16, local run bp-forced-fx-l53, Bridgeport, the full local build): `performernoshow` PASS. A failed show start is hard to get on demand, so the check builds the state `Failed` runs in: a `PerformerSituation` made without its constructor (Magician, the active household's home lot, `Cost` 450, no worker) and a `ShowSituation` under it. Then EA's `ShowSituation.Failed` runs on it, once with the switch off and once on. Off: the household paid 450 and the leaving-notice flag stayed unset (so the "all done" notice would show). On: it paid nothing, both flags were set by the hook. In both arms EA's `LeaveLot` callback then threw on the missing worker, after the charge step; the funds were put back after each arm.

**Forced repro** `performernoshow-force`, queue `tools/harness/queues/force-pr1154-1221.json`. The agent step `performernoshow_force`
runs EA's `ShowSituation.Failed` on a performer situation for the active home (Cost 450, no worker), off then on, and gives the bill back.
Counters 24560-24563: off must show `would` 24560 counting up, on `fixed` 24562 (active household), errors 24563 at 0;
`PerformerFix1216Check result` logs that line. Built from code, not yet run in game.
