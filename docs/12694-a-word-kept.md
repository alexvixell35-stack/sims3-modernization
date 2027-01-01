# 12694. Four promises the game does not keep (2027-01-01)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/KeptWord.cs`, checks in `KeptWordChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `toadkiss` | on | 122770-122772: kisses refused for the liking (off) / ordered (on) / errors |
| `fansgreet` | on | 122780-122782: admirers who could have come over (off, without the draw) / who come (on) / errors |
| `catpresentagain` | on | 122790-122792: catches used up without a reaction (off) / that can be presented again (on) / errors |
| `giftfunds` | on | 122800-122802: gifts and donations ordered without the money (off) / stopped (on) / errors |

## What happens

- **The toad's kiss** (`SocialCallback.OnAskForToadKiss`): a Sim turned into a toad may ask for a kiss from a liking of -50 up, and the other can say yes. The ordered "Kiss the Toad" needs a liking of 10, so the queue refuses it and nobody hears of it. The toad moodlet has no end of its own.
- **Admirers** (`Celebrity.OnSimReactedPositive`): after a cheer for a Sim who is famous by career (music, politics, sports) the game rolls 80 % that the admirer comes over, for an autograph or for "Greet Friendly". It orders that greeting as the admirer's own idea. In the game's data it is marked as never done on one's own, and that mark counts as soon as one of the two is a played Sim. So nobody came. The same lines serve the friends and partners of a Sim with celebrity stars, in any career or none: they cheer in this plain way too, while strangers get the reactions made for stars.
- **The cat's catch** (`CatHuntingComponent.PresentTo.Run`): the catch is marked as presented before the game asks whether the Sim is within 5 m and has room for a reaction. With another order waiting, or when the Sim has walked off, nothing follows, and the catch can never be presented again.
- **Money** (the gift is only offered to a Sim with the Honored Philanthropist moodlet, which comes from the statue for the future fund, so it is rare) (`Sim.GiveAwaySimoleons.Run`, `CityHall.DonateToPlanTheFutureFund.InRabbitHole`): the family's funds are asked only when the menu opens. Queued several times, each gift arrives in full and raises the friendship, though the funds stop at 0. Donations to the fund for the future all count for the philanthropist's statue in the same way.

## The fix

- `toadkiss`: this one order goes without the liking test. All other tests stay: the ages the game allows for this kiss (teen to elder), not a toad oneself, awake, in the world. How the kiss ends is drawn as before.
- `fansgreet`: the draw is the game's own, with its own numbers. The game's own test for such a greeting is asked first, as for an act of the admirer's own (awake, no order of the player running, not eating or on the toilet, within 20 m, guest rights of the house). The greeting is then ordered at the game's priority for it, Autonomous. It is left out when the famous Sim is at work, in a talk, in a room somebody has taken for himself (shower and bath do that), has an order of the player waiting, or when another admirer is on the way. Nothing opens a locked door. Somebody washing at a sink can be greeted. Autographs are asked for as before. When the mark is not what stands in the way (a mod allows the greeting, say), the game's own order is given unchanged and not counted.
- `catpresentagain`: when nobody reacted to a presentation the player ordered, the mark is taken back. A cat's own presentation still counts, so that it does not bring the same thing for ever.
- `giftfunds`: the gift asks for the money when both Sims stand there, the donation when the Sim is in the city hall. Without it nothing is paid, counted or liked, and the other Sim is free at once.

## How many greetings

The game has no limit on the number of fans of a star. Its one limit is the same for stars and for the career-famous: a Sim who has reacted to a famous Sim does not react to the same one for 2 hours. `fansgreet` uses it, and lets one admirer come at a time.

The game draws for a reaction (80 %) again every 15 minutes while a townsperson stays within 8 m and in sight, until he reacts. So nearly everybody who stays does react within 2 hours. 85 % of them cheer, and 80 % of those come over: about 68 % per person in 2 hours, or 48 % when the famous Sim can sign autographs (30 % then ask for one). For ten people who all stay near, the draw gives about 7 greetings in 2 hours on average, or 5 with autographs. Fewer come in fact: one at a time, and nobody starts while he talks. Somebody who only walks past is drawn once or twice. For friends of a star the chance is higher (80 %, or 56 %), because nobody boos a star who is not publicly disgraced; for a star the draw comes every 20 minutes and only in the same room. This was worked out, not counted in the game.

## Not covered

- A donation whose money is spent during the half hour in the city hall.
- A gift cancelled or blocked on the way ends as before.
- Catches already marked in a save stay marked.

## Test

`toadkiss-force`, `fansgreet-force`, `catpresentagain-force` and `giftfunds-force`, with test Sims that are taken away again. The first two run the game's own code in one step. In the third a cat really walks, in the fourth the gifts are really carried over. The child of the first test is a test Sim too. The second also allows the greeting on its own for one cheer and looks that the game's own order still comes. The fourth writes down the liking between the two gifts. The cat's case of a Sim who has walked off uses the same lines as the busy Sim, but has no test of its own. The family's money is put back.
