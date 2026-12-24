# 12292: skipped school and skipped work, smoke, a shock, a swallowed toy, a dig site, a raccoon

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/OldLeads.cs`, checks `OldLeadsChecks.cs`,
repros `ForceOldLeadsHandlers.cs`. No tuning value changes, no numbers of our own in the fixes. Counters are would / fixed / errors.
The hooks go in at load, and only for switches that are on then.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `skipwishsplit` | on | 116293 / 116294 / 116295 | a skipped school day does not grant the wish "Skip work", a skipped work day not "Skip school" |
| `repairsmoke` | on | 116296 / 116297 / 116298 | karaoke machine and dance sphere keep smoking after a repair that was broken off |
| `nectarshock` | on | 116299 / 116300 / 116301 | no electric shock is shown when a repair of the nectar maker is broken off |
| `chewcancel` | on | 116302 / 116303 / 116304 | a pet that stops chewing early does not swallow the toy |
| `digsitelast` | **off** | 116305 / 116306 / 116307 | two Sims at one dig site do not both get the last find |
| `raccoonwish` | on | 116308 / 116309 / 116310 | "Play with a Raccoon" also counts when the raccoon began the chase |

116311-116322 are spare.

## skipwishsplit

- Cause: `School` and `Career` both send `kSkippedWork` at the end of a skipped day. Neither wish has a test of its own, so each is
  granted by the other's day.
- Fix: while EA's end-of-day handler runs, the career whose day ends is kept. A wish of the other kind is not granted by it and stays.
- The handler can be held up by a dialog. So the career must belong to the Sim of the event; otherwise EA's answer stands.
- University sends no such event. Senders we do not know stay as EA has them.

## repairsmoke

- Cause: both repairs turn the smoke off after the loop without asking how it ended. The object is still broken and no longer shows it.
- Fix: EA's `StopBrokenVfx` / `StopBrokenVFX` does nothing while the object is still broken. A finished repair has cleared that before the
  call; a fairy's repair makes the call only when the object is repaired.
- Not looked up: whether EA lets a broken machine smoke again after a load.

## nectarshock

- Cause: `NectarMaker.Repair.Run` plays the electric shock whenever the machine is still broken after the loop, also when the Sim was only
  called away. Nobody is hurt by it; it is the picture alone.
- Fix: the picture asks whether the loop was finished. A real shock at the start of the repair stays as it is, and so does EA's picture
  for a loop that ran to its end with the machine still broken.
- The hook repeats EA's `Run` step by step.

## chewcancel

- Cause: `CatToy.Chew.Run` rolls for swallowing even when the chewing was broken off. The toy is then deleted.
- EA's intent: two lines below, the wear of the toy asks for a finished chew. The roll does not.
- Fix: the roll asks for it too. Any early end counts, also when the pet's need is full.
- The hook repeats EA's `Run` step by step.

## digsitelast (off by default)

- Cause: each Sim's find comes at the end of his own animation. When the last find is taken by another Sim during it, EA still gives one
  and counts to -1.
- Fix: with nothing left, no find is given. **The second Sim plays "found something" and gets nothing.** There is no replacement.
- Why it is off: the switch takes a small gain from the player, and what EA wanted is open. EA shows that animation with nothing found
  only for townspeople who pretend to dig, never for a dig of the player's.
- EA's statistic "dig sites excavated" goes to the Sim with the last real find, as before.

## raccoonwish

- Cause: after a chase in play each of the two is told he played with the other, but the second event names the chased Sim twice. The wish
  looks at whom the event names, so it never sees the raccoon that began the chase.
- Fix: the right event is sent after EA's. Nothing else that ships listens to it.
- **The case is narrower than it looks.** A chase has up to 5 more rounds, and in each the two swap roles with 50 % (both code defaults;
  the shipped values were not looked up). When the Sim becomes the chaser in a later round, EA grants the wish anyway. So it is missed only
  when the roles never swap or the chase stops first.
- EA pays the wish once: its listener is gone after that.

## Saves

None of the six stores anything of its own. `chewcancel` leaves the toy in the world where EA deletes it.

## Test

Repros `<switch>-force`, queues `force-<switch>-1223`; off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. Lines with "setup:" are no
verdict, "control:" is a real result.

- `skipwishsplit-force` moves the clock on to an hour when a school day and a work day are over, then calls EA's own end-of-day handlers for two
  Sims with both wishes listening. The wishes are taken out before they are paid. Nobody really stays away.
- `repairsmoke-force`: the active Sim really repairs a karaoke machine and is stopped. The dance sphere gets only the call its repair makes.
- `nectarshock-force`: a real repair that is stopped. The shock is seen when its animation state is entered. The Sim gets the Handy trait for it.
- `chewcancel-force`: a real chew that is stopped. EA's chance of swallowing is set to 100 % for the test.
- `digsitelast-force` needs a package with `kDigsitelast` on (`build-fixes.ts --on kDigsitelast`): the hook goes in at load. EA's find call runs
  until a site with two finds is empty, then once more. One Sim stands for both; nobody digs. EA's own count of the finds picked is read:
  ancient coins and trash piles never reach the inventory.
- `raccoonwish-force`: a raccoon really chases the active Sim. Only the round it began is read.
- `oldleads-save` (queue `oldleads-save-1223`): a repair is stopped with the fix on, the world is saved and loaded. The machine has to be there, broken
  and free. The other five have no save test.
- The waiting times (120 s, 240 s for the chase) and the catalogue names "karaoke", "nectar", "toy" and "dance" are guesses.
