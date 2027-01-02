# 12760. Asking somebody who cannot answer, again and again (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-24b). Source `mods/ts3fixes/src/TalkMemo.cs`, check `TalkMemoChecks.cs`. No tuning file changes, nothing new in a save. Two bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `emptytalk` | on | 125150-125154: choices that lead to no talk, let through (off) / left out (on) / errors / empty looks for a talk noted / left out because the partner's action counts as sleep |
| `nursesleep` | on | 125160-125162: a foal's wish to nurse from a mother who refuses, let through (off) / left out (on) / errors |

## What happens

**A talk that does not exist** (`Sim.SocializeWith`). A Sim first chooses a partner, then looks for a talk. The choice calls `CanSocializeWith` without the name of a talk, so every rule that belongs to a talk is skipped. The look for a talk then finds none, and the action ends without an exit reason. The block time of the game needs one, so the score stays and the same partner is chosen again. Cases found in the code and in the shipped list of talks:

- One of the two holds an umbrella and one is an animal. Of the talks a person may start alone with a dog only one allows an umbrella, with a horse, a foal or a cat none.
- The partner's action counts as sleep but the partner does not sleep: a Plumbot that recharges by its own choice, a child that is read to.
- Shorter: an animal and a person with a glass in the hand.

In one recorded run a teenager with an umbrella stood still for an hour near a neighbour's dog: 95 of her 111 actions were this one, without a talk. That the dog was the partner was not in the log. Another Sim with 137 such actions had no umbrella and stays unexplained.

Not every short `SocializeWith` is a fault. A good one also ends at once, because the talk is a separate action behind it. In the last recorded week 198 of these stood against 186 talks, so about 20 led to nothing.

**A mother who sleeps** (`Sim.FoalNurse`). The test asks only whether the target is a female parent. The foal goes to her, into her box stall first, and `BeginSocialInteraction` refuses without an exit reason while she sleeps. The foal stays hungry and tries again.

## The fix

- After a look that found no talk, the pair (who, with whom) is noted for 30 game minutes, and that partner is left out when this Sim chooses by free will. Other partners stay, and so does the same partner for somebody else. At most 64 pairs, in memory only, cleared when the world is left.
- A partner whose present action counts as sleep is left out of the choice at once, as the game's own rule for every single talk does. Not when the partner is the selected Sim or at work in a service: there the list can hold things that are not talks, and only the note counts.
- Scripts of the game that push this action (going inside on a visit, an audition) are not touched.
- A foal does not choose its mother by itself while she sleeps or is in a car. An order of the player stays as it is. A mare that gives birth is not covered: the labour moodlet of a human, which would show it, is never given to an animal.

Why not at the root: the umbrella rule depends on the talk, and a few talks with animals do allow it, so the choice cannot know it beforehand. Marking a charging Plumbot as asleep would change the night speed and its chances to be woken.

Works with `streettalk` (its extra partners pass the same test), `venuetalk`, `talkjoin`, `petjoinstalk` and `foallabour` in either order.

## Test

`emptytalk-force` and `nursesleep-force`, with test Sims in the garden of the played home.

- A woman, her dog, a friend and a child. She holds a real umbrella and may choose the dog five times; each time the game's own action runs. Then her friend, the dog by the friend, the dog by a script, and the dog 31 minutes later (the note is moved, not the clock). Last the child, with "be read to" first in its queue for a few calls.
- A mare and her foal: awake, asleep with the game's own nursing run once, awake again.

Before each test the Sims leave what others have begun with them. If one of them is still busy or in a talk, the answer is SETUP with the name and the reason.

The mother in a car is not in the test. The Plumbot on its charger is not in the test either. It takes the same path as the child.

## Result (2027-01-02, run multi-24b)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `emptytalk` | With an umbrella in her hand a Sim chooses her dog five times out of five, and no talk follows. A child that is read to is chosen too | She chooses the dog once. Then it is left out for her, while her friend stays open, and so does the dog for others, for a script of the game and for her 31 minutes later. The child is not chosen |
| `nursesleep` | A hungry foal wants to nurse by itself although its mother sleeps and refuses | It does not while she sleeps. An order still goes through, and once she is awake it wants to again |

Forced: the choices were asked for by the check. Sleep is only the mark of a sleeping mare. Not played: a Plumbot on its charger and a mother in a car. `emptytalk` passed twice (multi-24a and multi-24b). `nursesleep` was not reached in the first run, because the test foal was a stranger on the lot; the check was corrected, the fix was not changed.
