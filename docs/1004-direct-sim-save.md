# 1004. Direct Sim save: keep far-held NPCs in the save without building their Sims (2026-12-11)

Status: static analysis and design. Nothing built, nothing run. Steam 1.67 decompiled scripts and `game-copy/bin/TS3W.exe`.
EA 1.69 not checked. Base: branch `bugfix/desimsave-1211` (the fallback, `DesimSave.cs`). Ledger: docs/51 §835.
Save format: docs/26 §1, docs/344 §4, docs/353 (only referenced here). Alarms: docs/346.

## 0. Answer

**Do not write the Sim at all. Write one of EA's own one-shot alarms per held NPC, and EA makes the Sim after the load.**

EA has a public method with no arguments and no result, `SimDescription.SendSimHome` (SimDescription.cs:5234). With no Sim and a
home lot it makes the Sim at the home and moves it inside the door. That is exactly the shape of an alarm callback
(`AlarmTimerCallback`). Alarms of type `AlwaysPersisted` in the world's alarm manager are part of every EA save [verified].
So, just before the write, each held NPC gets a world alarm "in about 2 sim-minutes: send this Sim home"; after the write the
alarms are removed. The file holds only EA classes. Without our mod, EA fires the alarms and every NPC is back.

EA does the same thing itself: the passport return is an `AlwaysPersisted` world alarm, owned by the SimDescription, whose
callback is a method of that SimDescription that makes the Sim (SimDescription.cs:5316 and :5337) [verified].

Why this is safest: nothing is captured, so nothing can be stale; no object id, row or index is invented; EA's writer and reader do
everything. The result after a load is the same as the fallback's: a Sim freshly made from its SimDescription.

## 1. What EA writes for one Sim, and what is the minimum

| Part | Where | Note |
|---|---|---|
| Native row | the lot's object list `0x4D1A5589`, written by `0xC6F520` / `0x939220`: object id, three resource keys, component data | one component holds the **index** of the Sim's script record [verified, docs/26 §1.2, docs/344 §4] |
| Script record | the one global OBJS stream (`0x06B981ED`): the `Sim` instance and all it reaches (interaction queue, inventory component, buffs, motives, posture, routing) | indexes are handed out per save, so bytes of one save mean nothing in the next [verified, docs/26 §1.3, §4] |
| Task stack | `TaskStateCollection`, for a running script of that Sim | with method checksums [verified, docs/26] |
| SimDescription side | household, home, career, skills, traits, outfits, relationships, pregnancy | lives on the SimDescription, saved whether or not there is a Sim [verified: desimsave handoff 2] |

On load the native row makes the object with its id, then binds the script record to it. A script record with no native row has no
proxy; a row with no record has no Sim. Both halves must agree.

**Minimum that loads as a normal Sim without our mod: no Sim data at all, plus one trigger.** `SimDescription.Instantiate`
rebuilds the rest: object, outfit, rig, routing, inventory component, interactions, starter items, occult set-up, and the career's
work-day alarms (`CareerManager.OnLoadFixup` from the Sim's creation, Sim.cs:51953) [verified]. What it does not rebuild was
already lost when the Sim was removed (motives, buffs, queue, spot), and the fallback loses the same.

## 2. The ways compared

| Way | Verdict |
|---|---|
| a. Capture the Sim's rows, put them back at save | **No.** Rows hold per-save indexes, so captured bytes point at the wrong records; a wrong index loads silently as another object (docs/26 §4, V-827-8). Needs our own OBJS writer, and the data goes stale |
| b. Managed Sim instance only, EA's writer | **No.** EA's writer would write the instance, but no native row binds to it (the row is written from a live native object). It loads as a Sim with no object, and `CreatedSim` set, so EA never makes the real one: worse than nothing [inferred from the bind path] |
| c. Edit the finished file | **No.** Same index problem, plus a hand-made OBJS writer |
| d. Parked hidden object | Safe, EA writes it normally, no save cost. But it keeps the memory the clouding removes, and a parked Sim on the home lot blocks the lot's page-out. Right for a Sim that must not be rebuilt; wrong for all. **Same save speed as (e), slightly lower save risk, but it gives up what clouding is for** |
| **e. EA's own persisted alarm** | **Chosen.** EA's serializer, EA classes only, microseconds per NPC, no stale data |
| f. Fallback: make each Sim before the save | Stays as the safety net |

## 3. Design

Switch `kDirectSimSave` (ts3fixes tuning, default False). Code in `DesimSave.cs`; no new save hook.

1. `SbRun` (both static save forwarders) calls `DsBeforeSave` as today. With the switch on, each NPC that `DsDecide` accepts is
   sorted: **direct** or **make**. Make = anything in doubt: pregnant, plumbot, pending promotion or demotion, stashed
   inventory that EA would not grant again, `SendSimHome` not found or patched by someone, alarm add or read-back failed.
   Fades in flight are destroyed first, exactly as the fallback does (EA's fade alarm is itself persisted).
2. Direct: hand the far career back first (pay, EA's alarms re-armed, no Sim needed unless a level change is pending); then
   `AlarmManager.Global.AddAlarm(2 min + i * 0.25 min, SendSimHome of that description, AlwaysPersisted, owner = the
   description)`, then `AlarmWillYield(handle)` so EA runs it as its own task. Owner = the description, so EA deletes the alarm
   itself when the description is disposed (SimDescription.cs:4041).
3. Read back: every direct NPC has one live alarm, no Sim, a home lot, still not player scope. A miss goes to Make.
4. EA writes. In `finally`: `RemoveAlarm` for every handle, success or not. NPCs go on held; no resume step, no page-in, no build.
5. **Load with our mod, switch on or off:** one pass at world load finds these alarms (world manager, callback `SendSimHome`,
   target = owner = a SimDescription; EA and NRaas never make such an alarm [verified by search]), takes each NPC into the
   "Sim-less by us" table **first**, then removes its alarm, then makes the Sims a few per second on the footpath and hands them to
   the normal far take. An NPC still in the table at the next save gets an alarm again, so an early save cannot lose it.
   A household, selected or unknown-scope Sim: alarm removed only if the Sim exists, else EA's alarm is left to do its job.
6. **Load without our mod:** EA fires the alarms over the first minutes.

## 4. Verification before the old save is replaced

EA already writes to a working copy (`CurrentGame.sims3`), closes it (`0xAB12FD`), and only then copies it over the save
(call `0xAB1363` to `0xAB0E80`). A false result from that call goes to EA's own failure path `0xAB1375`: error code 0x10, working
copy kept as `<name>.sims3.bad`, **the old save not touched** [verified, disassembly]. That call is a place for our check:
read the closed `.nhd`, and return false on any doubt. It is reached by every normal save, also the first one.
EA's `.backup` of the old save is made one step earlier (`0xAB134E`).

The check (native, independent of EA's writer; `tools/harness/save-sources.ts` already parses the same layout offline):
DBPF index sound; exactly one OBJS record, unpacks to its stated size; record offsets rise and stay inside; every reference in the
records we follow is below the record count; exactly N alarm records whose callback is `SimDescription.SendSimHome`; N different
targets, all SimDescriptions, whose ids equal the list handed over by `DsBeforeSave`; no Sim record for those descriptions.

On failure `SaveGame` returns an error to `SbRun`: remove alarms, **make all Sims (fallback), write once more**; second failure =
EA's save error, old save kept (retry, then refuse). Travel saves skip `0xAB1319` onward and EA ignores the result, so there the
check runs after `SaveTravel` returns and a failure makes the Sims and calls it again; never refused (a refusal loses the session).

## 5. Risk register

"Make" = fallback for that NPC or that save. Every test is a queue job unless it says selftest.

| # | Risk | Solution | Detection at run time | Fallback | Test |
|---|---|---|---|---|---|
| 1 | Corrupt or unloadable save | no format work: EA's writer only | §4 check | Make all, rewrite; then refuse | flip bytes in a test copy: the check refuses, old save identical |
| 2 | Dangling or duplicate object ids | none written | §4: no Sim record for a held NPC | Make all | save-diff against the fallback's save |
| 3 | Sim exists twice (EA made it between) | `SendSimHome` never makes a second Sim: with a Sim it only sends it home | read-back: `CreatedSim` null at the write | drop that alarm | make a held NPC by phone invite, save, load: one Sim |
| 4 | An existing Sim is sent home by a left-over alarm | alarms removed in `finally` and by the load pass | counter "alarm left after save" must be 0 | remove on the next tick | two saves in a row; exception forced in the write |
| 5 | Stale data (aged, moved, married, job, died, pregnant) | no copy of anything: EA reads the live SimDescription when the alarm fires | - | - | change each in a save-load pair and read back |
| 6 | Died or deleted before it fires | owner = description: EA removes the alarm on dispose; no household = no home = the method does nothing | - | - | delete the description right after the load |
| 7 | Moved out, homeless, no home lot | not accepted by `DsDecide` ("odd"); counted | `odd` count in the log line | Make if **we** removed it and EA's pool does not own it | evict a held NPC's household, save |
| 8 | Joined the player's household since | scope test at sort, at read-back, and at the load pass | read-back | Make, or leave to EA | merge a held NPC's household, save |
| 9 | Household, selected or unknown-scope Sim included | `DsDecide` + `IsPlayerDesc` at both ends; a throw counts as household | counter must be 0 | not touched | selftest mutants + live |
| 10 | Mod removed or switched off | it is EA's alarm, EA's class, EA's method | - | - | load with no mod: every NPC exists within 30 sim-min |
| 11 | Load pass fails or an older build loads it | alarm still fires; the existing hook on making a Sim pages the home in | counter "fired with our mod on" | EA's own path | load with v0.3.4 and with the pass forced to throw |
| 12 | Saved again before the NPC is made | table first, alarm removed second; every save re-adds | load census `simless-by-us` | Make | save 1 s after the load |
| 13 | NRaas / other mods' data on the Sim, custom traits, CC outfits | nothing of the Sim is written; `Instantiate` is the path all mods already handle | - | - | NRaas job; CC outfit NPC; Overwatch on and off |
| 14 | Another mod cleans or patches alarms, or swaps `SendSimHome` | Overwatch removes only invalid-owner, empty or twin alarms; ours are none of these [read]. Install check on the method (docs/576: a delegate to a swapped method saves wrongly) | read-back; §4 counts the method by class and name | Make all | Overwatch + ErrorTrap job |
| 15 | Worlds, travel | alarms are per world file; on the return EA moves overdue ones to now | log line per kind | travel: Make and write again | travel out and back, mod on and off |
| 16 | All alarms overdue at once (return trip): one hitch | each runs as its own task; the load pass spreads them with our mod | hitch log | - | same job, 50 NPCs |
| 17 | EA 1.69 | same script package; method and alarm types checked at install, address check for the native site | install line | switch stays off | one 1.69 run before ON there |
| 18 | Crash or power cut mid-save | EA's working copy + `.backup`, unchanged by us; alarms live only in memory | - | EA's | kill the game in the write: old save loads |
| 19 | Autosave by other mods | NRaas Saver arrives at the same forwarder (docs/353 §1.3 S9) | the one log line per save | - | Saver job |
| 20 | Class layout change between our versions | none of our classes in the file | no-mod-data check (existing) | - | existing check |
| 21 | Save size, memory | about five small records per NPC; no captures | size in the log | - | save-diff |
| 22 | Career pay and alarms | hand-back before the write; pending level change = Make | existing `must0` counters | Make | save mid-shift, load, no double pay |
| 23 | NPC's carried items | `UdKeepState` puts them in the family inventory, so they are in the file and not lost. Items EA grants again would pile up by one set per save-load | count per save | `kDirectSimItems` (§8): the unused starter copy is not kept. With it off: NPC with other items = Make | 5 save-load rounds (`bp-dsave-items-r1..r5`): item count flat, not run |
| 24 | Reserved car held by our record | given back to EA's pool state before the write only if the record is made; else NPC = Make | car count | Make | NPC with a car, save, load |
| 25 | The alarm's `Instantiate` fails in a game without us | **not solved:** EA drops the alarm and the NPC stays away. Same exposure as EA's own move-in code | none | NRaas Overwatch repairs it | - |
| 26 | Player quits without playing, or plays paused | the alarm is saved again by the next save | - | - | load without mod, save paused, load |

**Not fully solved:** 25. Also 23 needs its list of items EA grants again (`Sim.AddInitialObjects`, Sim.cs:52912); until it exists,
every NPC with a stash goes to Make, which may be most of them (14 items on 2 NPCs in one run), and then the gain is small.
**Small, accepted:** without our mod, an NPC whose household becomes the player's inside those first minutes is sent home once.

## 6. Build plan

| Stage | Work | Effort | Runs | Kill if |
|---|---|---|---|---|
| 0 | Measure the fallback: its `ms=` line, held count, stashed-item count, on Bridgeport plus the biggest save | 10 min | 2 | the make costs under 300 ms or under 5% of the save: **stop, keep the fallback**. One run had 1 held NPC and a 31.3 s save, so this is a real possibility |
| 1 | Proof without our save code: an agent command adds the alarm, save, load with no mod | 20 min | 2 | the NPC is not there, or EA logs a script error |
| 2 | Sort, alarm, read-back, remove, load pass; core rules + mutants | 50 min | 4 (normal, travel, no mod, two saves) | any NPC missing or twice after 2 fix rounds |
| 3 | File check at `0xAB1363`, rewrite on failure; check its offline twin against 20 kept saves first | 80 min | 3 (good, forced bad, travel) | a false refusal on any good save |
| 4 | Item list (23), car (24), NRaas, CC, 1.69 | 60 min | 5 | over half the NPCs still go to Make: gain gone, park it |

Default OFF until stages 1-4 pass; stage 3 before any ON. Stages 2 and 3 can be built side by side.

## 7. Open points

- `0xAB1363` is inside the range `[SaveWrite]` hooks; check the owner of the bytes and Apex Radiance before building (docs/15, docs/68).
- The load pass reads private alarm fields by reflection; check the names on 1.69.
- How EA's error path leaves the game for a second write in the same session: not read; stage 3 tests it.
- Whether the far take can adopt an NPC that never had a Sim this session (then no Sim is made after a load either): later, not needed.

## 8. Items (kDirectSimItems, default off; built, not run)

An NPC that leaves the world puts its items in its household's family inventory, which is in the save. EA gives a Sim it makes a
starter set again, so a plain return would add one set per save and load.
- With the switch on, what EA grants is noted when the Sim is made. An entry that is still the same and not in use never joins the
  family inventory. Anything else counts as the Sim's own. With it off, an NPC with stashed items is made before the save.
- Fixed on the way, switch or not: a purgeable item was destroyed on the way back; past 512 NPCs the items died with the Sim; an item
  in use died with the Sim (EA's `TryToRemove` refuses it; now `RemoveByForce`, the Sim is reset right after).

Test: queue `direct-sim-save-1211` on build 1211c. `npc_items` counts items per NPC household by type (read only; the active household and
any with a selectable Sim left out). Only households with no Sim in the world are compared, against the count after the first fade.
Rounds 1 and 5 save the NPCs as held. Rounds 2 to 4 save them in the world, then fade them: the round after shows a gained set. Any type
lower, higher, or too few households compared = FAIL.

Known limits:
- Growth [inferred]: a Sim in the world at a save comes back with its starter set as its own. Fading it later moves the set to the family
  inventory, and the next make grants another. Rounds 3 to 5 are there to FAIL on it.
- A starter item in use at the fade counts as own and is kept, so it can add one copy per load.
- With the switch off, a purgeable item stays in the family inventory, and a same-type copy in a Sim just made is still swapped.
- Still lost: an item the family inventory refuses. An item taken out of the inventory (in the hand) is not seen.
- A change made to a starter item in place, without taking it out or marking it in use, is not seen.

Static review: household, selected and unknown-scope Sims never reach `UdKeepState` (`UdPlayer` in the fade, `TakeRule` scope plus `UdPlayer`
in the far take). The forced removal runs only after EA's own removal refused.

Pre-mortem: (1) an interaction that still uses the moved item throws while the reset ends it (queue: `scriptErrorsMax: 0`); (2) NPCs that
pick up or use up an item during a round fail the exact count (the message names the type and household); (3) a household another mod
gives items to fails the same way.
