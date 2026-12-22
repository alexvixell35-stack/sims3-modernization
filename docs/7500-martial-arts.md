# 7500. Martial arts (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MartialFixes.cs`, checks in `MartialFixesChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled]
unless marked otherwise. All switches are on by default.

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `boardgems` | `kBoardGems` | 64000 / 64001 / 64002 |
| `sparwinkeep` | `kSparWinKeep` | 64003 / 64004 / 64005 |
| `sparwatchend` | `kSparWatchEnd` | 64006 / 64007 / 64008 |
| `sparpregnant` | `kSparPregnant` | 64009 / 64010 / 64011 |
| `boardwatch` | `kBoardWatch` | 64012 / 64013 / 64014 |
| `dummytrainers` | `kDummyTrainers` | 64015 / 64016 / 64017 |
| `dummycancel` | `kDummyCancel` | 64018 / 64019 / 64020 |
| `zenfocuskeep` | `kZenFocusKeep` | 64021 / 64022 / 64023 |
| `giage` | `kGiAge` | 64024 / 64025 / 64026 |
| `catacombsafe` | `kCatacombSafe` | 64027 / 64028 / 64029 |
| `toyplayrate` | `kToyPlayRate` | 64030 / 64031 / 64032 |

64033-64039 are spare. The error slots are reserved; no hook here swallows an error.

## boardgems

An advanced board breaker who breaks a space rock gets "a random number of gems between 1 and this number" (EA's comment on
`kMaximumNumberOfGemsAwarded`, 3). `UpdateBoardBreakerStatisticsAndProvideRewards` rolls that often but returns only the last result. The
gems before it were created out of the world and stay there: the Sim loses them and the save keeps them. When the last roll is "no gem", the
Sim gets nothing.

Fix: EA rolls as before. The hook on `GetGemInPriceRange` notes the gems created during the roll, and `SpawnGemAroundMe` puts down the
returned gem and then each noted one, once. EA's own code destroys a gem for which there is no room. Gems lost before the fix are not
brought back.

## sparwinkeep

After the match EA plays the exit animation and then asks whether somebody cancelled. A cancel during that animation overwrites the result,
so the winner loses the tournament win, the rank progress and an "in a row" wish. Fix: the question is skipped when the match has a winner.
A cancel before that ends the match as before, with the same winner as before.

## sparwatchend

Only a match with a winner tells its spectators that it is over. After an interruption they stay until `kWatchSparTimeOut` (180 minutes) or
until they have had enough. Fix: the watch loop ends when neither of the two is sparring. That is the test EA uses when a Sim starts to watch.

## sparpregnant

`TestSpar` refuses a visibly pregnant Sim, `TestChallengeSpar` does not, and the tuning of `Spar` has `DisallowedIfPregnant`. The challenge
is offered and the match is then refused [the refusal is inferred from the tuning]. Fix: the same test for both. No forced repro: it needs
China, a tournament opponent and a visible pregnancy at once.

## boardwatch

`BoardBreaker.Watch.Run` reads the first user of the board breaker right after the walk. When the breaker has left by then, the read throws
and the watcher is reset. Fix: the interaction ends quietly. Only this exception is caught, only before the interaction has begun and only
when nobody uses the board breaker.

## dummytrainers

A second Sim can start to train somebody who already has a trainer. The practice then knows only the second one. When it ends, the first
goes on coaching an empty dummy, and while both are there the trainee has both boosts. Fix: "Train" is not offered while another Sim trains
the trainee (the same rule as EA's xylophone and peg box), and the coaching ends when the trainee no longer practises there or somebody else
has taken over. An order that is already queued still runs.

## dummycancel

After a fall EA always queues the training again as a must-run follow-up. A cancel during the fall is lost. Fix: when the player has
cancelled the practice, that follow-up is taken out of the queue. A practice that the player queued himself is a different one and stays.

Sweep: every continuation that repeats its own interaction was listed. `HopscotchCourt`, `HorseshoeCourt`, `BarAdvanced`, `HorseJump` and
`TakePhotoOfObject` test the exit reasons or the result first. `PoolLounger` queues the next step before the actual use, not a repeat.

## zenfocuskeep

The spot of a Zeniport is tested again on landing. When something stands there by then, the Sim stays where he is and still loses the whole
Meditative Focus moodlet. Fix: the moodlet is kept, and EA's `Run` lets it count down again.

## giage

On a birthday EA rebuilds the martial arts outfits with the uniforms for the next age, but `GetSimUniforms` ignores its age argument and
takes the current one. A teen keeps teen uniforms on an adult body. Fix: the argument is used. What the wrong outfit looks like has not been
seen in game.

**Not repaired:** outfits made before the fix. The next birthday repairs them, except for elders. They cannot be told from outfits that the
player has changed in Create-a-Sim, so there is no automatic rebuild.

## catacombsafe

EA's skill data unlocks `UnlockCatacombImmunity` at level 6, the skill stores it (`ImmuneToBadCatacombEvents`), and nothing reads it. The
only bad event in `Mausoleum.Explore` is the bear (horrified or mauled). Fix: for an immune Sim that event passes without effect and the
exploration goes on. **EA's text for level 6 does not mention this perk**, so EA may have dropped it on purpose. It is on by the owner's
decision to make finished but unwired EA features work.

## toyplayrate (sibling found next to dummytrainers)

`Xylophone.PlayWith` and `ToyPegBox.PlayWith` set `mbHasRun` before the last test and give the toddler the learning boost after it. `Cleanup`
takes the boost back whenever `mbHasRun` is set. An exit in between lowers the rate for good. Fix: nothing is taken back when the
interaction had not begun. Rare.

## What "fixed" counts

`fixed` goes up only after the hook has read the changed state back. When it is not there, `errors` goes up instead. Read back: every extra gem lies in the world
(EA destroys one it finds no place for), the queue no longer has the practice, the exit reason is set, at least one uniform was made, the
boost is no longer taken back. The other switches change an answer only.

## Repros

`<switch>-force` for ten switches (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected:
off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. `boardwatch-force` allows one script error: the one of its off arm. The object names
the steps create (`BoardBreaker`, `TrainingDummy`, `Xylophone`) are guesses; without them the steps take an object that stands in town.

Load of 2026-12-22: seven switches BROKEN off and FIXED on. No verdict for three, all because of their steps (corrected, not run since):
`boardgems` looked for the new gems in the same script tick, in which the game does not list them yet; `zenfocuskeep` added a moodlet that has a
delay of 10 sim-minutes in EA's data; `boardwatch` waited 45 s, and by then the game had taken the watcher away.
