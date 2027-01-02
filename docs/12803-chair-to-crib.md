# 12803. An exhausted toddler left in the high chair (2027-01-02)

Status: built. The first run (2 January 2027, switch off) stopped in the set-up of the test, before the fix was asked; the test is repaired and not yet run again. Source `mods/ts3fixes/src/ChairToCrib.cs`, check `ChairToCribChecks.cs`. No tuning file changes, nothing new in a save. A bug of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `chairtocrib` | on | 126260-126262: somebody could have been sent (off) / somebody was sent (on) / errors |

## What happens

After a meal a toddler can sit in the high chair with Energy -100 for hours, while the parents are at home and a crib is free. Seen in three of our long runs, in samples, all with the same test family: still for 343 minutes, for 1404 minutes (a fire was going on in that run too), and for 166 minutes.

| Part of the game | Why it does not help |
|---|---|
| `BuffExhausted` | queues Sleep once, when the moodlet comes, and only when the toddler stands |
| `Sleep` by free will | asks for a toddler who stands or is in a crib |
| `HighChairBase.InChairPosture` | does not let the toddler walk or stand up |
| The rule that calls a grown Sim away from leisure for a child | its Energy limit is -101, and Energy ends at -100 |
| `ReactToDisturbance` | a parent woken by the crying walks over, is angry and is done |

What is left is free will. A grown Sim may pick "Hold" on the chair or `PutChildInCrib`. The game advertises both strongly, so most toddlers are taken out in time. It needs somebody who is awake and choosing freely.

## The fix

While the moodlet is there the toddler cries every 15 minutes (`Sim.CryingBabyInLot`). After each cry the fix looks for one Sim to send, and gives that Sim the game's own `PutChildInCrib`, as an ordinary free-will action that the player can cancel. The game takes the child out of the chair, carries it to the nearest free crib and lets it sleep.

- **The toddler:** human, at home, in a `HighChair`, moodlet Exhausted, doing nothing, no bowl and no bottle, nothing burning. Not when it is very hungry or starving: the game refuses Sleep then, and feeding comes first.
- **Who goes:** one teen or older Sim of the same household on the lot; an idle one before a busy one, then the nearest. Nothing in the arms, no order of the player and nothing of that rank or above in the queue, allowed by the doors to the room of the chair and of the crib, and accepted by the game's own tests. A Plumbot only with the Robo-Nanny chip.
- **Sleepers are not woken by the fix.** One whom the game has already woken for this child may take it along.
- **Only one.** When somebody already has something to do with the child or the chair, nobody is sent.
- **Free will switched off**: nobody is sent who may not choose for himself. That is the game's own rule (`Autonomy.CanRunLocalAutonomy`). It covers the option of the player and the Sims whose free will the game has taken for a while: one who tends a bar by order of the player, the couple and the guests of a wedding, a dazed or frozen Sim. Their queue can be empty then, so the queue alone does not show it (read from the code, not seen in a run).
- **One try an hour** for each child, also when the player cancels it or the way is blocked.

For every household, as long as the game runs the needs of the toddler. It does so all the time for the played household and for Sims on the active lot or in view. Anybody else's needs follow the clock of the day, so an unplayed toddler out of sight hardly ever gets the moodlet, and nothing happens.

## Does the moodlet come in the real case?

Yes, as far as the code shows. In the long run the toddler belonged to the played household. Its energy fell to -100 by itself, and the same turn of the game that lowers the energy also gives the moodlet (`Motive.Update`, then `UpdateMotiveBuffs`). It asks again at each turn while the energy is -100, so the moodlet does not depend on the moment of the change. The age, the chair and a held need play no part; only moodlets such as Had a Nice Nap put it off. simler90's core has the same code there. The long run did not write down moodlets, so this is read from the code and not seen.

In the test of 2 January the moodlet never came because of the test. Its family is not played and its lot is out of view, and the test had taken the toddler's free will. Then the game never runs the needs at all: the energy stood at -100 for 30 minutes of the game.

## Not covered

- No free crib at home: nothing happens, as before.
- Everybody asleep as a heavy sleeper, or everybody away: nothing happens.
- A busy Sim finishes what he is doing first.
- Other places that hold a toddler:

| Place | What the game does | Here |
|---|---|---|
| In a Sim's arms, with or without a stroller | The carrier decides, and `PutChildInCrib` is open to him | left alone |
| Baby swing (Store) | The child naps in it by itself when it is tired and the swing is off | not needed |
| Walker (Store, `WalkerClassic`) | A posture without standing, so Exhausted does not queue Sleep either. Very likely the same gap | not built: the toddler rolls around with actions of its own, so it needs other conditions and its own "take out" test |
| Playpen (Store, `PlaypenClassic`) | Has a posture of its own too; not read in full | not built |
| Jumper | No such object in the code we can read | - |
| On the floor | The toddler stands, and the game's own Sleep works | not needed |

## Test

`chairtocrib-force`: a test family of two parents and a toddler moves onto an empty home lot with a high chair and a crib. The mother puts the toddler into the chair by the game's own order. Then the toddler is marked as played, so that the game runs its needs, and the check waits until its energy falls by itself. Only then is the energy set to -100, and the game gives the moodlet.

Before the cry the check asks whom the fix would send: nobody while both parents have an order of the player, while they stand idle without free will, with a bowl on the chair, with the crib taken, or with both asleep; one when they are free; the mother when the game has woken her. Then the toddler cries. The check looks whether the hour's pause is noted, takes the pause away and lets her cry again: now only the rule "somebody is going already" can hold the other parent back. Then it waits up to an hour of the game.

Off: nobody is sent and she still sits in the chair. On: one parent is sent, she sleeps in the crib and gains energy.

Simulated: the mark of a played toddler, the energy, the moment of the cries, the pause taken away, the mark of a sleeper, and the missing free will. The check takes the parents' free will in both arms, or one of them could take her out by chance; it gives it back only for the moment of the questions and of the cries. A real bar or wedding is not played. A locked door and a Plumbot are not tested.

A line that ends in SETUP or WRONG also names the world, the lot, where the chair, the crib and everybody are and what they do, whether each parent passes the tests of the fix (asked with the free will given back, as at the cry), and the toddler's needs and moodlets.
