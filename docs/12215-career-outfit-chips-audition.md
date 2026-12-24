# 12215. Career outfit number, Plumbot trait chips and the audition crowd (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CareerOutfitIndex.cs`, checks in `CareerOutfitIndexChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**No numbers of our own.** The fixes use EA's counts and lists only. The `3` auditions in the forced repro are a test value.

**Saves.** Nothing of ours goes into a save. `careeroutfitindex` writes 0 into EA's own saved outfit number. Chips that stay in a Plumbot are saved by EA as always.

**Chips on the next body** [verified, decompiled]. EA adds the chips again whenever a Plumbot gets a body (`ResetAllInstalledChips`). A trait that is there is not added again, a chip skill replaces the one before it, and a motive is made only if it is missing. So nothing is counted twice.

**A chip slot after a move** [verified, decompiled]. When a Plumbot moves in, EA puts in a new "ability to learn" chip without clearing the slot of an old one. That slot then stays taken. It happens today when a Plumbot moves with its chips; with `chipsbodygone` it can also happen in a move that used to destroy them. #1147 (`botmovechip`) fixes it, so the two belong together.

**What cannot be restored.** Chips that were destroyed before this fix are gone.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `careeroutfitindex` | on | 113306 / 113307 / 113308 | a career outfit number outside the list is set back to the first outfit |
| `chipsbodygone` | on | 113309 / 113310 / 113311 | a Plumbot keeps its trait chips when only its body is removed |
| `auditioncrowd` | on | 113312 / 113313 / 113314 | an audition or movie promotion calls no replacements while its owner is not there |

113315-113329 are spare.

## careeroutfitindex

- Cause: the career outfit a Sim wears is a saved number. Nothing lowers it when career outfits are removed, so it can point behind the end of the list. The clothes change then finds no outfit, throws, and the Sim is reset. A visibly pregnant Sim without any career outfit gets there too, because EA makes a missing outfit for everybody else only.
- When: Setting up a stage, a sing-a-gram, a gig, going to work: everything that puts the career outfit on. Players have reported Sims that are reset beside the stage.
- Fix: before EA picks the outfit, a number outside the list is set to 0, the first career outfit. During a pregnancy the number is left alone, because EA takes the first maternity outfit whatever the number is. For a visibly pregnant Sim with no career outfit at all, the outfit is made with the same steps EA uses for every other Sim. The forced repro tests both parts in one call, on an NPC who is only marked as visibly pregnant. With simler90's core mod installed it tests the pregnancy part alone.

## chipsbodygone

- Cause: EA destroys all installed chips when the body of a Plumbot is removed, although the Plumbot lives on and gets a new body later.
- When: Service and role Plumbots that leave, a household that is picked up or placed, boarding school, passport visits, the early way home from a trip. Players have reported Plumbots without their chips.
- Fix: the chips stay in the Plumbot when its body goes. They are not moved to the family inventory, because the Plumbot lives on and would come back without them. When the Plumbot itself is deleted, EA destroys the chips in another place, and that is unchanged.

## auditioncrowd

- Cause: every guest who leaves the lot of an audition or movie promotion is replaced by a new one at once, also while the Sim whose job it is is somewhere else.
- When: The film career jobs "Hold Audition" and the two "Promote Movie" jobs, when the Sim leaves before all are done. Players have reported that townies kept coming long after he went home.
- Fix: a replacement is called only while the owner of the job is on the lot and something is still needed. When he comes to the lot, the missing guests are called then, by EA's own count. EA's first call, made while he is still on the way, stays. The job itself stays open as before.

## Overlap

- simler90's core mod repairs the outfit number and keeps the chips itself. With it, `chipsbodygone` is not installed and `careeroutfitindex` does only the pregnancy part. A test run on 2026-12-24 showed both with his mod: a number one past the end still found an outfit, and the chip stayed when the body went. His mod does not make the missing outfit of a visibly pregnant Sim [verified, decompiled]. So `chipsbodygone-force` needs a game without his mod and says so. His mod does not change the audition class, so `auditioncrowd` works there too.
- #1706 (`filmextracount`) and #1769 (`filmguests`) correct how many guests are counted as on the way in the same film jobs. They do not look at where the owner is. `auditioncrowd` leaves the counting to them; the hooks stack.
- #1843 (`coatback`) and #1548 hook the same outfit method for other reasons; the hooks stack.
- #1147 (`botmovechip`) is about a chip slot that stays taken after a move. See "A chip slot after a move".

## Looked at and left alone

- How many guests EA calls at once (the full number instead of what is still needed): #1706.
- Create a Sim also reads the outfit number when it opens on the career outfit. Not traced further.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
