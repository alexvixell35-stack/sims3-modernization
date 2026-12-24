# 8303. Orders that end before they began (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/QueuedCleanup.cs`, checks in `QueuedCleanupChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `cprqueued` | on | 70090 / 70091 / 70092 | a lifeguard whose waiting CPR order is cancelled does not change clothes or stop on the way out of the pool |
| `competitionqueued` | on | 70093 / 70094 / 70095 | a waiting competition entry that is cancelled does not end the panel and the state of the Sim who competes |
| `hottubqueued` | on | 70096 / 70097 / 70098 | a second repair order does not open a hot tub that is being repaired |
| `turnqueued` | on | 70099 / 70100 / 70101 | the same for the dance sphere, violin, massage table, chocolate fountain, anatomy skeleton, sleep pod and birthday cake |

70102-70119 are spare.

## cprqueued

- Cause: EA runs Cleanup for every action that leaves the queue, also for one that never ran, and GiveCPR.Cleanup always changes into work clothes, or cancels the way out of the pool.
- When: Cancel "Give CPR" while the lifeguard does something else: she spins into her work clothes at once, or stays in the water because her "Get Out" is cancelled too.
- Fix: when the order never ran, only the base class cleans up. A CPR that began, or a rescue that needed none, still ends with the change into work clothes.

## competitionqueued

- Cause: EA runs Cleanup for every action that leaves the queue, also for one that never ran, and the Cleanup of the two competitions (Equestrian Center, Bot Arena) hides the panel and clears the mark that somebody competes.
- When: One Sim competes, a second one is on her way or has it in the queue and cancels: the panel of the running competition goes away, the arena falls silent, and the building may close.
- Fix: when this entry never got to the competition and another Sim competes in the same building, only the base class cleans up. The panel, the arena sounds and the mark stay with the Sim who competes.

## hottubqueued

- Cause: EA runs Cleanup for every action that leaves the queue, also for one that never ran, and four hot tub actions clear "being worked on" there.
- When: Two Sims are sent to a broken tub. The second finds it in use and gives up; from then on others get in while the first still works on it.
- Fix: the same rule for repair, Prevent Breakage, Improve Jets and Tinker: while one of them is at work on the tub, an order that never got to work leaves the mark alone.

## turnqueued

- Cause: EA runs Cleanup for every action that leaves the queue, also for one that never ran, and these classes clear who is on the object there.
- When: The watchers of a dance sphere lose their rider and a second Sim is offered the ride; tips for a violin player go nowhere; the candles of a running massage go out; a skeleton used from the inventory is left on the lot; a second Sim can start to age up at a cake in use; the sleep waves and the "Zzz" of a Sim in the sleep pod (Store) stop when another order to sleep or nap there is cancelled.
- Fix: the same rule for the dance sphere, violin, massage table, chocolate fountain, anatomy skeleton and sleep pod (Super Sleep and Super Nap count as one kind). At the birthday cake EA's Cleanup also frees things of its own, so it runs and only the shared mark is put back.

## Overlap

- simler90's core mod changes `Lifeguard+GiveCPR.Cleanup` (branches or constants, calls unchanged; docs/data/mod-method-diff.csv). `cprqueued` leaves that body out only for an order that never ran, and calls it in every other case. The table lists none of the other methods swapped here.
- `horsecompfreeze` (open) also swaps the Cleanup of the horse competition to give the motives back. The swaps stack: `competitionqueued` leaves the body out only for an entry that never began, and nothing was frozen then.
- `violinsoundstop` (open) also swaps `Violin+Play.Cleanup`; it stops the sound of a player who was cut off, this one acts only for orders that never got to play. `plumbotfixes` reads the Bot Arena mark, it does not swap this method.

## Looked at and left alone

- The mechanical bull: `bullridercleanup` has the same fix. The waterski order: `waterskiqueued` (docs/8300).
- About 60 `Cleanup` bodies that only call `EnableLookAts()`: a plain on/off value, harmless.
- `FootMassageChair` (one seat), `FishBowlBase`, `ArcheryRange`, `ServoBotPedestal`, `ChemistryLab`: a look or an autonomy hint that the next step sets again.

- Karaoke: `karaokeother` (docs/8602, open) has this rule for both ways to sing. The computer asks for its use count itself. The alchemy station: `alchcandlekeep` (open).
- The dream pod (Into the Future): its `Cleanup` bodies stop the effects of the order itself and act on its own Sim. `FinishDreaming`, which one of them calls, was not read.
- An order that ran and is put in the queue again: EA runs its `Cleanup` before it goes back, so it holds nothing while it waits.
- Known gap, massage table: from the start of the walk-up until both are in place the order has set "in use" but does not count as at work yet; another order cancelled in that time still clears the mark.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `cprqueued-force` calls EA's Cleanup of an
order that never began on a Sim with work clothes; the off arm counts the change of clothes as soon as it has begun, because EA waits
for the clothes and the spin.
