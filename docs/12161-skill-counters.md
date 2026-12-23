# 12161. Skill journal counters (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SkillCounters.cs`, checks in `SkillCountersChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**EA's text for Guitar Star.** "Guitar Stars must play at 10 Parties and Venues in the town to earn their title"; bass, drums, piano and laser harp say the same. A band gig is played at a venue, so the text covers it and `gigvenues` is ON. EA's data: the band gigs (`EP3_SkillBand_*`) require `HasActiveRockBand` and no skill, and pay with `RockBandGigPay`. `RewardsManager.GiveRewards` hands their money to `RockBand.PlayedGig` and then looks for a required skill, finds none, and raises no venue count.

**EA's text for Horse Friend.** "Horse Friends have been Best Friends with at least 3 Horses". It does not ask for the skill first.

**Lost counts cannot be given back.** The skeleton keys of earlier trips and the gigs played before this fix are written nowhere per Sim and instrument. Both counts go on from what the save holds. Horse friends can be found again, because the relationship remembers them: they are counted one minute after the next load.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `skelkeycount` | on | 112500 / 112501 / 112502 | skeleton keys used survive a trip and the library |
| `gigvenues` | on | 112503 / 112504 / 112505 | a band gig played counts as a venue for the instrument each member played |
| `masterplanternotice` | on | 112506 / 112507 / 112508 | Master Planter is announced when the last kind is planted |
| `horsefriendcount` | on | 112509 / 112510 / 112511 | Horse Friend counts best friends made before the Riding skill, too |

112512-112529 are spare.

## skelkeycount

- Cause: the count of skeleton keys used is the only key count that is written neither at the export nor at the import of a Sim, and the imported object replaces the one at home.
- When: A Sim uses skeleton keys in a tomb and goes home: the Adventure Journal shows 0 for them, and "keys used" drops by the same number. Tombs are on trips only, so the number never survived.
- Fix: the count is written at the export under a key of our own and read back at the import. EA looks entries up by key, so a game without the mod skips the entry. A save or library Sim without it reads 0, as before.

## gigvenues

- Cause: the venue count of an instrument rises only when an opportunity pays money and asks for that skill. Late Night's gigs ask for a band and for no skill, so they raise the band's own gig count only.
- When: A Sim in a band plays ten paid gigs at bars and lounges: Guitar Star, Bass Star, Drum Star and Piano Star stay at 0 of 10.
- Fix: when EA completes a gig that was played on a lot, each player of that session gets one venue for the instrument in his hands, and EA's own test for a finished challenge runs. No money changes. The gig counts when it has been played for the time asked; the pay is fetched afterwards.

## masterplanternotice

- Cause: the count of kinds planted rises without the test for a finished challenge that every other gardening count makes.
- When: A gardener plants the last kind: the challenge works at once, but the message comes only at the next harvest.
- Fix: after EA's method, if the challenge is met and has not been announced, EA's own test runs. It shows the message once.

## horsefriendcount

- Cause: the count rises only at the moment a horse becomes a best friend, and only if the Sim has the Riding skill by then. That moment comes once per horse.
- When: A Sim becomes best friends with a horse by grooming and talking, and learns to ride afterwards: this horse is never counted.
- Fix: when a Sim gains a Riding level, and one minute after a load for the active household, the horses that have been best friends are counted from the relationships. The count is raised to that number if it was lower and never goes down.

## Overlap

- The Logic journal's "highest ranked opponent defeated" is already corrected in v0.3.6 by `chessdefeated` (docs/591), which the shipped tuning turns on. Nothing new here.
- `fix/lifeoppnotice-1218` adds missing notices in six skills; gardening is not among them. `fix/hobbytravel1222` hooks `RidingSkill.ImportContent`, not the method used here. `fix/bandsandgames1222` hooks `RockBand.GetBandMembers` and `IsBandFull`, not the gig.
- simler90's core changes none of the hooked methods (docs/data/mod-method-diff.csv). It changes `RidingSkill.ImportContent`, which is not hooked.

## Looked at and left alone

- Domo Arigato: tuning up the own Plumbot counts as money earned although nobody pays. Left as EA has it.
- Gigs in a rabbit hole (stadium, concert, variety show) count for the band only: nobody holds an instrument there, so the game does not say which one was played.
- Precision Sprayer and Homing Whiskers: built on `fix/challengerewards1222`.
- A library Sim shows "None" as the best chess opponent although the rank is kept: the Sim is not exported. It corrects itself at the next win against that rank or a higher one.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
