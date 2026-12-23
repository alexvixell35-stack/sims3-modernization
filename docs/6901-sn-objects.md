# 6901. Supernatural objects and their siblings (nine switches, 2026-12-22)

Status: built from code, no full in-game proof yet (see below). Source `mods/ts3fixes/src/SnObjects.cs`, checks in `SnObjectsChecks.cs`. Each fix has its own
switch, all ON (EA bugs, or what EA's own tunable or neighbouring code says). Swaps are installed, with original stubs, only when on at
load. No tuning value changes. All code claims are [verified, decompiled]; in-game effects are inferred from the code.

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `whackreset` | `kWhackReset` | 58030 / 58031 / 58032 |
| `loopsoundreset` | `kLoopSoundReset` | 58033 / 58034 / 58035 |
| `pottygainstop` | `kPottyGainStop` | 58036 / 58037 / 58038 |
| `mirrormakeover` | `kMirrorMakeover` | 58039 / 58040 / 58041 |
| `mirrorgossip` | `kMirrorGossip` | 58042 / 58043 / 58044 |
| `fortuneadded` | `kFortuneAdded` | 58045 / 58046 / 58047 |
| `fortuneexport` | `kFortuneExport` | 58048 / 58049 / 58050 |
| `moodlampownerless` | `kMoodLampOwnerless` | 58051 / 58052 / 58053 |
| `caravangift` | `kCaravanGift` | 58054 / 58055 / 58056 |

58057-58059 are spare.

## Resets: whackreset, loopsoundreset, pottygainstop

- **Whack-a-Supernatural:** the looped song, the watch broadcaster and the score alarm end only at the bottom of `Run`. The machine is reset
  together with the Sim that uses it, but `DoReset` stops none of them. It also sets the unsigned flash count to 0; the next alarm callback
  counts down to 4 billion and the score board flashes for good. Fix: `DoReset` ends a game that was running.
- **Loop sounds:** the mechanical bull, both sculpting interactions without a Cleanup (continue a sculpture, sculpt a Sim) and the Store slot
  machine stop their loop only from an animation event. `CreateSculpture.Cleanup` has the missing stop. Fix: the same stop after a cut-off run.
- **Potty training:** the lesson stops the toddler's skill gain at the end of `Run` only. A reset helps the Sim that is reset (its skill
  manager stops all gains), which is the carer. Fix: Cleanup stops the toddler's gain when it still runs.

## Magic Mirror: mirrormakeover, mirrorgossip

`MagicalMakeover.Run` passes "is the Sim an occult" as the success value. The shipped tuning gives Fun +25 and Social +50 only on success, so
a human gets nothing from any makeover, and an occult gets it even when its look is locked. Fix: success means an outfit was prepared and
the Sim has no transformation moodlet. EA's steps run in our body.

The gossip notice is shown for any Sim, so a visitor at a mirror pops a quote at the player. EA can also pick a relationship whose Sim is not
in the world; with recent gossip around, the next line works on an empty Sim. Fix: no text for a Sim the player does not control, nor
about nobody. The two Sims still get their relationship entry.

## Fortune cookie maker: fortuneadded, fortuneexport

"Write Fortune" builds its notice and drops it; "Clear Fortunes" shows its own. `ExportContent` writes the number of cookies but not the
written fortunes, so they are lost when the machine is exported with a lot or household. Fix: show it; write the three lists under our own
keys, which EA's reader ignores without the mod.

## moodlampownerless

The two-hour alarm turns the lamp off through the Sim that lit it. If that Sim is not in the world, nothing happens and the alarm is not set
again: the lamp keeps burning and handing out its mood. Fix: the lines of EA's Turn Off.

## caravangift

Fish and elixirs from the fortune teller come without a notice, because their name stays empty. The insect chance (10% in the shipped
tuning, "Percent chance for random insect") has no code at all. Fix: the new item is named, and the empty roll gives an insect, picked as
EA picks its seeds a few lines above: the rarity first, each equally likely, then the kind. No nanites and no insects of another world.

## Checked and not built

| Lead | Result |
|---|---|
| Skill gain runs on after a reset (Whack-a-Supernatural, TV games, Conjure Apple) | False. `Sim.DoReset` calls `SkillManager.DoReset`, which ends every gain. |
| Other bare notices (hospital, science lab, stage, mailbox, singer, firefighter and others) | Player-only by their tests or tuning, or already tied to the active household. The two hospital admissions may run by themselves, but need moodlets a townie does not get in normal play. |
| Claw-foot tub | Clean: it has no code of its own. |

## Works with

- `gypsyfishpick` (docs/926) swaps `GypsyCaravan.GetRandomItem` too. The swaps chain.
- `moodlampwait` (#1640) and `bcastdispose` (#1275) work on other mood lamp methods.
- A8's flavour-line alarm in the caravan belongs to another branch.

## What "fixed" counts

`fixed` goes up only after the hook has read the changed state back. When it is not there, `errors` goes up instead. Read back: the broadcaster and flash alarm are
gone, the skill gain is 0, the notice exists, the lamp is off, the gift is in the inventory and has a name. **Only tried:** `loopsoundreset`,
and the sound of `whackreset`: the game does not say whether a sound still plays. `fortuneexport` counts when the stream has taken every
text; the force step reads them back by importing. `mirrorgossip` changes an answer only. `caravangift` leaves NPCs out: they get no notice,
and an NPC's inventory destroys the gift.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force` (`ForceSnObjectsHandlers.cs`). Off
must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `loopsoundreset` (the bull only) and
`fortuneadded` are judged by their counters. `undo` takes every test change back.

`mirrormakeover` in game on 2026-12-23, switch off: `would` 1 (clothes changed, EA's success value False), but no verdict. The step read
Social a minute after the order, and by then the Sim had left the mirror and gone to work, which pays Social too. EA's code and the shipped
tuning leave no doubt: Fun and Social are paid at once at the end, only on success, and success is "is an occult". The step now looks at Social
every tick while the makeover runs and takes the largest step (EA pays 50), with the same Sim in both arms. Made by the test: the mirror,
Social at -20 (put back by `undo`) and the order. This form has not been run yet.
