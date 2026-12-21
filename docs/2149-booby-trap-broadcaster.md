# 2149: one booby trap punished once per Sim walking in (boobytrapsnitch)

2026-12-19. Static: decompiled game code, confirmed with ilspycmd. Built, not run in game.

Switches (default off): `boobytrapsnitch`, and `boobytrapsnitchhh` for a prankster in the active household or a selectable
one. Code: `mods/ts3fixes/src/BoobyTrapSnitch.cs`, rules in `BoobyTrapSnitchCore.cs`, self-check
`tools/selftest/boobytrapsnitch`. Counters `fixes-10850` (10850-10853). Nothing saved.

## Bug [verified]

A child or teen who sets a booby trap (sink, toilet, shower, bar stool, computer: `SetBoobyTrap`, `Computer.SetBoobyTrap`)
or lights a stink bomb (`StinkJuicePotion`) calls `Punishment.OnStartSetBoobyTrap`, which starts a `ReactionBroadcaster`
around the prankster. A Sim walking into it runs `Punishment.OnEnterSetBoobyTrapBroadcaster`:

    if (ShouldApplyDeviantBehaviorFromBroadcaster(s)) {
        mOwner.AddExitReason(ExitReason.CanceledByScript);
        ApplyDeviantBehavior(DeviantBehaviorType.SetupBoobyTrap);
        if (mUsingBannedObjectBroadcaster != null) { mSetBoobyTrapBroadcaster.EndBroadcast(); mSetBoobyTrapBroadcaster = null; }
    }

The test is copied from `OnEnterUsingBannedObjectBroadcaster`, which ends its own broadcaster. Here it tests the wrong
field:

- With no banned object in use (the usual case) the set-trap broadcaster is not ended. It lives until the interaction calls
  `OnStopSetBoobyTrap`, which is after a non-looping `SetTrap` animation or the stink bomb's `LightStinkBombExit`. Every
  further Sim that walks in queues one more deviant behaviour (one more scold) and, for a snitch, one more `Snitch`
  interaction and one more relationship loss with the prankster.
- With a banned object in use, the first callback ends and nulls the field and a second callback in the same pass reads
  the null field (`NullReferenceException`).

## Fix

A prefix and a postfix around EA's body. A callback from a broadcaster that is no longer the current
`mSetBoobyTrapBroadcaster` is skipped. After EA's body, when the prankster was caught (EA set `CanceledByScript`) and the
broadcaster is still the current one, it is ended and cleared the way the banned-object sibling does it. A first catch
stays EA's: the same exit reason, deviant behaviour, snitch and relationship loss. A giggle (no punisher or snitch) leaves the
broadcast on, as EA does. If anything unexpected happens, EA's body runs as it is.

Counters: [10850] broadcasts ended after a catch, [10851] stale callbacks skipped, [10852] stale callbacks seen with the
switch off (EA applies again or throws), [10853] errors.

## Repro

A teen of the active household sets a non-looping booby trap on a sink. Two adults walk into the room during the
animation. Off: two deviant behaviours and two snitches (or scolds). On: one.

Overlap: none found in NRaas or simler90.

Forced repro (offline, 2026-12-21): `boobytrapsnitch-force` in tools/harness/repros.json, queue `tools/harness/queues/force-pr1218-1221.json` (job `force-boobytrapsnitch`). Agent step `boobytrapsnitch_force` builds a Punishment of its own for an NPC child or teen (no selectable adult on its lot, so no household scold is pushed), starts EA's set-trap broadcaster and calls EA's own enter callback twice for the active Sim. Off logs would 10852 (two punishments queued), on fixed 10850 / skipped 10851, errors 10853 = 0 (`BoobyTrapSnitchCheck result`). Built from code, not yet run in game.
