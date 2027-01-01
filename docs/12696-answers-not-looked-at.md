# 12696. Four answers nobody looked at (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2415a and solo-2415b). Source `mods/ts3fixes/src/RightPay.cs` (checks: `RightPayChecks.cs`). No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `fineistaken` | on | 122850-122852: fines announced but not taken (off) / taken (on) / errors |
| `raidskill` | on | 122860-122862: skills below the maximum left out (off) / counted (on) / errors |
| `petcalled` | on | 122870-122872: talks refused (off) / another one ordered (on) / errors |
| `sculptwatch` | on | 122890-122892: Sims who watch nobody (off) / sent on (on) / errors |

`would` counts in both arms, `done` only with the switch on. 122880-122889 are not used.

## What happens

- **The fine** (`CaughtSituation`). A Sim caught streaking or making street art away from home is arrested, driven home and lectured, and `PresentFine.Finished` takes the money. When the arrest is refused, `MakeArrest.ArrestFailure` goes straight to `RideOffIntoTheSunset`, whose `Init` always shows the notice "You're being fined". No money is taken (500 for streaking, 1000 for street art in the shipped files).
  This happens whenever the police reach a teen away from home for making street art: the shipped files allow street art from teen on, but the arrest only from young adult on. Teens cannot be caught streaking, which starts at young adult. The rarer case is a grown Sim who is in a building or a car when the police come.
- **The raid on the criminal hideout** (`Hideout.RaidCriminals.UpdateSuccessScore`). Level / maximum is a division of whole numbers, so Athletic and Logic count 0 below level 10. The score runs from 0 to 3, with 0.5 for the small and 1.7 for the big reward. The mood gives (mood + 100) / 250 (shipped: lowest mood -100, top of the bar 150).

| Athletic, Logic | Mood | Game | With the fix |
|---|---|---|---|
| 9, 9 | 0 | 0.4, nothing | 2.2, 1500 |
| 9, 9 | 50 | 0.6, 350 | 2.4, 1500 |
| 5, 5 | 50 | 0.6, 350 | 1.6, 350 |
| 10, 10 | 0 | 2.4, 1500 | 2.4, 1500 |

  The random result of the game (15 %) comes on top, as before.
- **Calling a pet over** (`Sim.CallPet.Run`). A coin chooses between "PraisePet" and "Pet On Floor Auto Accept". The second is not allowed on kittens and puppies. The first is refused while the pet has a deed that can be praised or scolded (`SocialTest.PraiseScoldTest`). A refused talk has no second choice, so the pet comes and nothing happens.
  The same praise is ordered after a trick done for a Sim (`PerformTrick`) and after a cat saved a Sim from death (`GrimReaperSituation.PostPetSave.PushPetSocial`).
- **The body sculptor** (`ChangeShapeOtherSim`), a lifetime reward of the base game. After the talk the other Sim is sent to the machine and the asker watches. When the other Sim fails before both have started, `DoIt.Fail` does not end the situation, and the watch has no end of its own.

## The fix

- `fineistaken`: the failed arrest (so every one of a teen) takes the fine in the same step as the notice, with the game's own `ModifyFunds`, which stops at 0. Taking it is nearer to the game than hiding the notice: the lecture at home has one and the same answer for "done" and "failed", and both take the money. The other ways out of the situation show no notice and take nothing. They are left alone.
- `raidskill`: for levels 1 to one below the maximum, level / maximum is added as a fraction. Thresholds and rewards stay.
- `petcalled`: when no talk with the pet was ordered, the three talks are tried in turn: praise, petting, then plain "Pet On Floor". The game's own tests decide each time. Nothing is ordered when the player cancelled, or when an order of the player waits.
- `sculptwatch`: when the other Sim fails, the asker's watch ends the way the game does it in the case it thought of, and the situation is over.

## Not covered

- A pet that follows its Sim and complains: the shipped files name other talks there than praise, so that bug is not there.
- The asker who cancels his own watch first: the situation stays open in the background, nothing of it is seen.
- The space simulator (`SpaceSimulator.RideWith`): its rider can wait for a partner whose order was refused, but no object of the installed packs uses that class, so no player can meet it. Left alone.

## Test

`fineistaken-force`, `raidskill-force`, `petcalled-force` and `sculptwatch-force`. Forced: the officer stands there at once and arrests the teen of the family. Without a teen it is a child, who stands for the same refusal: the game's own test wants a young adult. The raid itself is not run, only its score. The talk before the body sculptor is left out. The praise after a dog's trick has no check.

## Result (2027-01-01, runs solo-2415a and solo-2415b)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Off | On |
|---|---|---|
| `fineistaken` | The police refuse to arrest a teen or child: the notice is shown, 0 taken | 500 taken; a family with 200 pays 200. The fine after a lecture at home is 500 in both |
| `raidskill` | Athletic 9 and Logic 9 count 0.0: the raid fails at mood 0 | They count 1.8: big success at mood 0. Level 10 and 10 count 2.0 in both, no skills 0.0 in both |
| `petcalled` | The kitten comes, nothing is ordered | The Sim pets the kitten, also after a rescue from death |
| `sculptwatch` | The asker is sent to watch and stays, although the other Sim never starts | The asker isn't sent, or stops when the other gives up. With a free machine the asker still watches |

Forced: the game's own steps were called directly with test Sims, and the kitten was called with a real order. No whole arrest or raid was played. Not seen in a natural run.
