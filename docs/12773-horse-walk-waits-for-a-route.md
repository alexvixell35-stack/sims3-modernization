# 12773. A large animal or boat that starts to walk waits less for somebody else's route (2027-01-02)

Status: `[Discourage] DeferPrivateFp` ON (ran in 568 game runs, all of them with `DeferPrivateFpAdd` on too; the shipped
pair, remove on and add off, ran on 2 January 2027, section 7); `[Discourage] PrivateFpNoLot` new, OFF, ran the same day, little gain;
`DeferPrivateFpAdd` stays off. Source `native/ts3native/discourage.cpp`. Native only, no new
hook site, no new address row, nothing in a save. Mutation run: skipped.

## 1. The wait

"Large animal" here is EA's `Sim.IsLargeAnimal`: every horse, every deer and every full-size dog that is no puppy.

When a horse, a deer, a large dog or a boat starts or ends a walk, the script switches its dynamic footprint (`DynamicSimFootprint.Enabled`): the
discourage footprint, which is queued while a route plan runs, and then the "private" one, the turning shape only the animal's own route
looks at (`Route.RemovePrivateFootprint` / `AddPrivateFootprint`). The private calls first applied the animal's queued records and took the
routing lock `+0x918`. Both wait until the running plan, somebody else's, is done. Measured: one session of 24 minutes with horses waited
268 times, 3.0 s in all, the longest 0.16 s.

## 2. The remove: `DeferPrivateFp=1`

Built 2026-10-24 (docs/89 §14) and off only because every new switch started off; docs/680 §2 has it as proven. No fault was ever noted
against it. Last counter line of each game run that had it on, added up (568 runs, 20 Nov to 2 Dec 2026, in builds of that time; the code of the remove has not changed since):

| removes | while a plan ran | queued | applied | object gone, its key swept | dropped | queue full | applied during a plan |
|---|---|---|---|---|---|---|---|
| 248,313 | 52,543 | 52,561 | 49,330 | 3,220 | 0 | 0 | 0 |

**What these runs do not show.** All had `DeferPrivateFpAdd` on as well (1; a single log has 2, probe only), so their
boat adds were queued. With the shipped pair a boat add after
a queued remove applies the boat's records first and waits for the plan, as it does without this change. In those runs only the flag 0 adds
(14,532) took that path. The counters of the remove itself hold for both.

No log line of these runs names a crash in the remove, the add or the sweep. (The 11 records missing to the sum were still queued at the last line.)

What is the same and what is not: the same removes in the same order per object, later by the rest of the running plan. `RemovalFirst=1`
(docs/89 §18) holds back a new route while a removal is queued, so no background route plans past one. That has a price: until now a private removal was never
queued, so it held nobody back. Now another Sim's route (not one known to be unseen) that starts in that time waits until the removal is
applied, at the next poll without a job or at the forced drain after 250 ms. The game does not stop for it. A route planned directly on the
simulation thread can still see the old turning shape of its own animal for that time; that was so in all the runs above.

## 3. The add that does nothing: `PrivateFpNoLot=1` (off until arm B of §6 has run clean)

The script passes "allow placement in world" only for boats. For a horse, a deer or a large dog the flag is 0, and `0x831BA0` does this
[verified disassembly, Steam 1.67]:

| address | what |
|---|---|
| `0x831BEF` | takes `+0x918` (the wait) |
| `0x831BF9..0x831C0B` | no world manager `[0x11ECBC4]`: release, 0 |
| `0x831C38` | the object's lot id `0xB03750(obj, 0, out)`; `out` is used only further down |
| `0x831C44..0x831C55` | id 0, or the id of the lot `0xC88FD0` returns = `[[0x11ECBC4]+0xB0]`, the **world lot** (docs/25, docs/122 §14.26; older texts say "active lot") |
| `0x831C57..0x831C6E` | flag byte 0: release the lock, return 0 |

Nothing was read from the points, no older footprint removed (`0x635700` comes later), nothing written. So an animal that stands off every
lot waited for a plan only to be told "no", and the script throws that answer away.

`PfwLook` asks the same question without the lock. `0xB03750` is, as far as its return value goes [verified `0xB0376C..0xB037C0`,
`0xB03886`]: the transform component `0x935770(obj, [0x11E9158])`, none = 0; its position `0x959000`; the lot at x, z
`0xC68990([0x11ECBC4])`, none = 0; the lot's id `+0x48/+0x4C`. Why this needs no `+0x918`:

- The object and its transform belong to the simulation thread, which is the caller; the script call holds a reference to the object.
- The lot index is rebuilt inside the lookup when `+0x1CC` is set. Then we do not look (`not looked up`) and the game is asked as before. The
  rebuild clears the byte as its last step (`0xC6888F`), so a clean byte means a finished index; the plan worker starts no job on a dirty one.
- A position that hangs on a parent object (`component+0x30`) is worked out from that parent: not looked up either.
- Nothing is kept: no record, no pointer. So a destroyed object, a lot that unloads, a save, a travel or a quit after the answer has nothing
  to meet. Inside a job callback, a drain, under the lock, in another world or while closing, the game is asked as before.

At the start the code checks that the host's `0x831BA0` and `0xB03750` are the code above and use the same functions and globals; on any other
code it logs `SKIP private footprint early answer` and stays off. The check was run offline against the Steam 1.67 exe: match. The EA 1.69 and
retail exes were not compared here, so it may stay off there.

One difference in time, none in the result: the animal's older queued records used to be applied before this add. Now they stay in the queue
until the next normal drain, as they do when no add follows. When they are 250 ms old by then, that drain waits for the running plan.

## 4. What still waits

- **Flag 0 on a real lot.** The add has an effect there, and its place and time matter, so it waits as before and is counted (`on a lot`).
- **Boats.** `DeferPrivateFpAdd` would queue them, but it stays 0: the footprint is then made where the boat is later. In the runs above the
  lot had changed in 1,161 of 48,402 queued adds (2.4 %), so the result is not always the same.
- In those runs 14,532 adds with flag 0 came while a plan ran, and the adds that were not queued waited 231 s in all. How many of them stood off a lot was not counted
  then; the new line tells.

- **The forced drain.** A queued record 250 ms old (`kDiscMaxAgeMs`) is applied at the next poll even if that means waiting for the plan. So with a
  long plan a part of the remove's wait only moves there.

## 5. Counters and switch

Exported block `ts3native_pfwait` (registry), `+0x00` is the runtime switch (`native_set pfnolot`): 0 off (shipped), 1 on, 2 check only (the game is
always asked; `wrong` counts a yes where we would have said "does nothing"). One line a minute, the last one is the run's total:

`private footprint waits: adds in a job N, asked the game N, waited N, N ms, longest N ms; removes in a job N, asked the game N, waited N, N ms,
longest N ms; flag 0: N, early answer mode M answered N (no lot N, world lot N, on a lot N, not looked up N), checked N wrong N`

"waited" = 1 ms or more, the flush of the animal's records included. It counts with both switches off too, so an off run gives the "before".

**The line counts only the time inside these two calls.** A queued removal, or an older record that an early answer leaves in the queue, can make the
game wait later, at a forced drain. That time is only in `route jobs sim waits: ... disc n/ms/yieldable` (two of the older runs had 0 ms in front of the
adds and still `disc` 13 waits, 198 ms and 11 waits, 315 ms; `disc` also holds the drains of all other queued footprints). So a smaller number in this line alone is no gain.
'flag 0' counts horses, deer and large dogs together.

## 6. Test

- Selftest `TestPrivateFpDefer` part 10 (fakes): no lot and world lot are answered 0 with nothing called and the queue untouched; real lot, dirty index,
  parent, job callback, other world and no job ask the game; check mode; the counts. Run here alone as a clang-cl build under Wine: pass. The full selftest runs in CI.
- Game: repro `horse-footwait`, three loads by ini (run on 2 January 2027, section 7):

| arm | DeferPrivateFp | PrivateFpNoLot | what it is |
|---|---|---|---|
| A | 0 | 0 | before |
| B | 1 | 2 | the shipped behaviour (the game is always asked) plus the check; `checked` > 0 and `wrong 0` wanted. First run of remove on, add off |
| C | 1 | 1 | the early answer on |

Compare between the arms, same town, same length. The horses are picked at random, so compare rates: the milliseconds divided by adds and removes made
during a plan, and the milliseconds of `disc` per wait. Arm B needs no lot + world lot > 0 and arm C answered > 0; otherwise the run says nothing about
`PrivateFpNoLot`.

1. `private footprint waits:` ms and longest, adds and removes.
2. `route jobs sim waits: ... disc n/ms/yieldable`. The flush inside an add or a remove is in both lines, so do not add them up: **it is a gain only when
   the private footprint waits fall and `disc` does not rise.**
3. `footprint removal first: ... parked N ... max ticks N`: other Sims' routes that were held back.

`PrivateFpNoLot` can go on by default when arm B has shown `checked` > 0 with `wrong 0` and arm C a gain.

## 7. Results (2 January 2027, Appaloosa Plains, one run per arm)

| | A, both off | B, shipped + check | C, early answer on |
|---|---|---|---|
| removes during a plan | 13 | 31 | 28 |
| ... that waited | 12, 356 ms, longest 95 ms | 0 | 0 |
| adds during a plan | 32 | 52 | 55 |
| ... that waited | 31, 584 ms | 46, 644 ms | 48, 1058 ms |
| wait per add or remove | 20.9 ms | 7.8 ms | 12.7 ms |
| `disc` n / ms, per add or remove | 48 / 1175, 26 ms | 60 / 828, 10 ms | 57 / 1245, 15 ms |
| early answers | off | checked 1, wrong 0 | 5 of 55 adds |

- The remove no longer waits. 31 and 28 were queued, all were applied, none dropped, none applied during a plan. `disc` per call fell too, so the wait did not just move.
- The horses are random and each arm ran once: that removes no longer wait is certain, the size of the gain is not.
- Adds wait as before. Nearly all were on a real lot (51 of 52 and 47 of 52), so `PrivateFpNoLot` helps little and was checked only once. It stays off.
- Boats were not tested.
