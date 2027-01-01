# 12680. The one that was picked cannot do it, another could (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2393a, solo-2393b). Sources `mods/ts3fixes/src/SecondPick.cs` and `SecondPickChecks.cs`. No tuning file changes, nothing new in a save.
Six bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `askawake` | on | 122130-122132: a sleeper was chosen (off) / chosen again, or nobody is awake (on) / errors |
| `freestation` | on | 122140-122142: a taken station although one is free (off) / sent to the free one (on) / errors |
| `freepethouse` | on | 122150-122152: a taken pet house although one is free (off) / sent to the free one (on) / errors |
| `coolnesspets` | on | 122160-122162: pets offered (off) / left out (on) / errors |
| `cakelittleones` | on | 122170-122172: looks at a wait for nobody (off) / waits ended (on) / errors |
| `caughtworker` | on | 122180-122182: caught with a partner who is not visiting (off) / the step ran to its message (on) / errors |

## What happens

- **Ask Permission to Ride** (Pets, `AskForPermissionToRideHorse.GetClosestSimInHorseHousehold`): the nearest teen or older of the horse's family is asked. If that one sleeps the talk is refused and the order ends without a word, although somebody else of the family is awake beside him.
- **Makeover by the salon's stylist** (Ambitions, `StylingStation.GetNpcStylistMakeover`): ordered on the stylist herself, the game takes the station nearest to her. That is often the one she works at. The Sim walks there, sees that it is in use, and gives up in silence, also when another one is free.
- **Pets in a pet house** (Pets, `SocialCallback.OnPetWoohooAccepted`): the nearest house is taken, whoever lies in it. The two shake their heads and wander off.
- **Ask to Endorse Coolness** (University, `AskToEndorseCoolness.Definition`): friends of the other Sim are offered by age only, so grown dogs, cats and horses are in the list. The other Sim rings up the animal. The entry also shows when an animal is all there is.
- **The wedding cake** (`WeddingCake.SetPreWeddingCakeSituation`, `CutWeddingCake.CutCakeDelegate`): everybody on the lot is counted as a guest, also those for whom the game refuses the order to come. With only a baby or toddler there, the couple stands at the cake for 15 minutes.
- **Caught in a building** (`RabbitHole.VisitRabbitHoleBase<T>.LoopDel`): a Sim on a visit may pick a partner who works or studies there. When the two are caught, the step expects a visit of the partner too and breaks off with a script error: the visitor is undressed and embarrassed, without the message, the run outside and the dressing again.

## The fix

- `askawake`: when the chosen one sleeps, the nearest who neither sleeps nor swims is asked. Nobody awake: the game's own grey entry "nobody around to ask". `borrowhorse` (#2006) hooks the same method for a swimmer. Both pass on a choice that is fine, so the order in which they are installed does not matter.
- `freestation`: when the nearest station is taken, the nearest free one. When it is taken once the Sim stands there, the order goes on to a free one, once. Only for the order on the stylist herself, where the game chooses; a station the player clicked on is kept.
- `freepethouse`: the nearest house without another pet in it. All taken: as before.
- `coolnesspets`: animals are left out of the list and of the test for the entry.
- `cakelittleones`: once the partner is there, the wait goes on only when somebody on the lot is coming or could come, by the game's own test. A Sim who films the wedding is not a guest, as in the game's call. The hook sits in the wait and not in the call of the guests, because `cakecutterfirst` (#2103) replaces that call; so both work together, whichever is installed first. Pets never counted: the game's list of Sims on a lot has people only. The tuning lets teens and older be guests, so a child alone is not waited for either.
- `caughtworker`: the method sits in a generic class and is not patched. The steps before and after the error are ordinary methods of `Sim`: undressing (`SwitchToOutfitWithoutSpin(OutfitCategories)`) and the message (`ShowTNSIfSelectable` with four arguments, the form this step calls). At the undressing the partner gets his embarrassed moodlet and is set aside, so the game skips its part about his visit; at the message he is back. Nothing waits in between. Should an error come between the two, he is given back at the next undressing or message of anybody; if the message hook is not in, nobody is set aside. He is not undressed and not sent out, he goes on working.

Not covered: a family member who falls asleep while the rider walks to him. A makeover ordered on the stylist still waits at most half an hour for her when she is busy at the other station. A third pet who enters the free house first.

## Test

`askawake-force`, `freestation-force`, `freepethouse-force`, `coolnesspets-force`, `cakelittleones-force` and `caughtworker-force`, with Sims, animals and things of their own that are taken away again. The game's own methods are called; who sleeps, who sits where, who is whose friend and who works is set up by hand for that step. Only in `freestation` a Sim really walks. A guest who films is not part of the check of `cakelittleones`. In `caughtworker` one step of the visit runs, not the way out of the building. The two open changes named above are not in this build, so working together with them is read from the code.

## Result (2027-01-01, runs solo-2393a, solo-2393b)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `askawake` | A rider asks a family whose nearest member is asleep, then all of them | The sleeping one is asked both times | The other one, who is awake, is asked; with all asleep the entry is greyed out |
| `freestation` | The salon's nearest station is taken, or is taken during the walk | The customer is sent to the taken one, or gives up there | The free one is used both times |
| `freepethouse` | A third dog lies in the nearest pet house | The two dogs are sent there | They are sent to the free house; with both taken, the nearest as before |
| `coolnesspets` | A woman whose friends are a dog, then a dog and a woman | The dog is offered both times | Nothing is offered, then only the woman |
| `cakelittleones` | At the wedding cake only a toddler is left to wait for | The couple waits | The couple cuts the cake; with a grown guest it waits as before |
| `caughtworker` | Caught at WooHoo in a building where the partner works | The game's step breaks off with an error | It runs to its end; the partner is embarrassed, dressed again and stays at work |

Forced. Not seen in a natural run.
