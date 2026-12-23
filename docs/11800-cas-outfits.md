# 11800. Outfits in Create a Sim, on the pedestal and from the time machine (2026-12-22)

Status: `casdeletefirst` and `pedestaloutfits` proven in game 2026-12-23 (off BROKEN, on FIXED, errors 0) and on by default since then; they were off because the faults were only read in the code. The results of the other switches are in the PR. Source `mods/ts3fixes/src/CasOutfits.cs`, checks in `CasOutfitsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Why nobody seems to report `casdeletefirst`.** The failed step has been taken off the work list before it runs, so Create a Sim should simply go on at its next tick and nothing visible happens [inferred: what the game does with the script error is native code]. The second press on the button then deletes the outfit, because the stored number is -1 and the step before it is skipped. "Accept" puts the outfit back in front. It looks like a missed click. The repro shows it with the call of the delete button itself, in Create a Sim, on a copy that is not saved.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `casdeletefirst` | on | 105000 / 105001 / 105002 | the first of several outfits can be deleted at the dresser |
| `pedestaloutfits` | on | 105003 / 105004 / 105005 | an outfit that a clothing pedestal goes on using is not released |
| `timeoutfitcap` | on | 105006 / 105007 / 105008 | a costume from the time machine goes to the wardrobe when all three places at the dresser are taken |
| `randomundo` | on | 105009 / 105010 / 105011 | undo of a random name or a random unicorn shows and restores what was there before |
| `breedlistkeep` | on | 105012 / 105013 / 105014 | a random pet does not take a breed off the list |

105015-105029 are spare.

## casdeletefirst

- Cause: to delete the shown outfit the game first selects the one before it. For the first outfit that is number -1: there is no such outfit, the next line reads it and fails with a script error before anything is deleted.
- When: A Sim with two or three outfits of a kind, the first one shown (the dresser always opens on it), its delete button: nothing is deleted (seen in the game 2026-12-23: 2 outfits before, 2 after; with the switch 1, and undo brings it back). A second press does delete it, but the number stays -1, so the next change or "accept" finds no old outfit and puts the deleted one back in front.
- Fix: the second outfit is shown first, then the first one is deleted, and the shown one gets number 0. Undo needs its own correction: EA puts the outfit back and then stores the shown one under its old number, which is the place of the one just put back, so that would be lost. The shown outfit's number moves up by one before EA's last line runs. While a Sim wears pregnancy clothes the game answers number -1 correctly, so EA's step runs.

## pedestaloutfits

- Cause: the pedestal hands its own outfit objects to the Sim in Create a Sim. Afterwards it releases every outfit it holds and then takes the outfits of that Sim. After a cancel they are the same ones, just released. A copy made with the clone tool shares them too.
- When: Plan an outfit, open the planner again and cancel; or copy the pedestal and plan on one of the two. The game no longer has the outfit after the cancel, although the pedestal still lists it (seen in the game 2026-12-23); how the release works inside is native code: EA itself checks for other users before it releases (SafeUncacheOutfit).
- Fix: outfits that the pedestal takes back, or that another pedestal shows as well, leave the list before EA releases the rest. Read back: the game still has each of them. A copied pedestal needs no copies of its own then.

## timeoutfitcap

- Cause: the costume is put in front of the everyday outfits, with no limit. The dresser shows three and refuses to add a fourth.
- When: Every trip can bring one (shipped chance 0.1). From the fourth on the player's own outfits slip off the dresser and can be neither worn on order nor deleted.
- Fix: with three everyday outfits the costume goes into the wardrobe only, where EA puts it as well. With one or two it stays as it is: EA adds it on purpose as the first outfit and changes the Sim into it. The dynamite dig (`DrillHole`) uses the same method and is covered. Nothing is deleted.

## randomundo

- Cause: the undo gives the Sim his old name back and then tells the panels the new one. The undo of a random horse takes back the colours of mane, hooves and tail, and leaves out the beard of a unicorn.
- When: Press the random name button, then undo.
- Fix: after EA's undo the panels are told the old name, and the beard colours are read from the restored horse as EA does for mane, hooves and tail.

## breedlistkeep

- Cause: when a random pure-breed pet draws the entry for the player's own mix, the game takes that entry out of the shared list and draws again. It never puts it back.
- When: A stray, a pet for adoption or the random button draws it: the choice is missing from the breed list of Create a Pet for the rest of the session (until the list is read from the file again).
- Fix: the breed list is compared before and after; an entry that was taken out is put back in its old place. The draw itself is EA's.

## Overlap

- `outfitidxsync` (#1200) repairs the outfit number of the Sim in the world after Create a Sim, only for a number that is too high. It does not touch this step.
- `pedestalcancel` (#1761) is about the purchase at the pedestal and hooks another method.
- `timemachinepast` (#1151) is about the changed past and hooks another method of the time machine.
- simler90's core mod changes none of these methods. In `CASLogic` it replaces only `PropagatePhysicalProperties`.

## Looked at and left alone

- `CASLogic.IsProcessing` answers "no" while an order still waits. A stricter answer could lock up a loop that runs inside Create a Sim's own task, so it stays.
- The other calls that remove an outfit take the new number from the caller and are right. `CASUnderwear` removes the last outfit, not the first.
- The time machine costume as the new default outfit: EA asks for exactly that (`isDefault: true`), so it stays the default while there is room.
- Outfits that Plant Sims and Imaginary Friends add: part of their transformation, not of a trip.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
