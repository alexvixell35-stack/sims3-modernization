# 10000. Talks and the orders of the player (2026-12-22)

Status: built from code; every switch has passed its check in game, `drinkinpeace` on 2 Jan 2027 (run multi-26a). Source `mods/ts3fixes/src/TalkOrders.cs`, checks in `TalkOrdersChecks.cs` and `DrinkPeaceChecks.cs`. The swaps of
`socialorders` and `hugkeepsgroup` are installed, with an original stub, only when the switch is on at load; the one that `petjoinstalk` and
`drinkinpeace` share is always there and asks for each switch when it runs. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

The rule of `socialorders` is the one of docs/9000 (`queueorders1222`): the event first, the player's orders after it, in the place of the first order that EA would have thrown out. That branch covers events that clear the whole queue and actions with a high priority; this path deletes the orders one by one and is not reached by it.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `socialorders` | on | 87000 / 87001 / 87002 | a social from another Sim goes in front of the socials the player queued, it does not delete them |
| `petjoinstalk` | on | 87003 / 87004 / 87005 | an animal waits with its own socials until the person has finished talking |
| `drinkinpeace` | on | 125330 / 125331 / 125332 | nobody begins to talk to a drinking horse by his own choice |
| `hugkeepsgroup` | on | 87006 / 87007 / 87008 | a hug or handshake in a group no longer sends everybody else away |

87009-87059 and 125333-125339 are spare.

## socialorders

- Cause: when a Sim sets off to talk to somebody, EA cancels every social that person was going to start himself, whoever it was for and whoever ordered it (`SocialInteraction.CancelNonBSocialInteractionsFromQueue`).
- When: Queue three talks for the second Sim of the family, then let the first one say something to him: the three orders are gone without a message.
- Fix: socials with the player's order flag stay in the queue; everything else is cancelled as before. The answer to the other Sim goes in front of the first order that EA would have deleted, also before an order that only waits at the head of the queue. So the other Sim is served as soon as in EA's game, two Sims who are to talk to each other never wait for each other, and both are free for the orders afterwards. Orders for something else that stood further ahead keep their place, as in EA's game. When the other Sim comes by his own choice, or an order is more urgent than the social, his social waits behind the orders. If one of these orders is for that very Sim, his social ends instead (EA's own answer when an action is more urgent), and he is free for the order: otherwise his action still ran when the order started, and EA ended the order at once (`InteractionInstance.SafeToSync`; read in the code, not tried in the game). Only Sims of the player; NPCs are unchanged.

## petjoinstalk

- Cause: an animal that joins a talk throws everybody out of it except the one it came for (`SocialComponent.JoinConversationWith`), and nothing keeps it from choosing somebody who is talking.
- When: Two people talk, also by order of the player. The dog comes to be petted: the other one is out of the talk, and when the dog is done, so is the first one. The player has to start again.
- Fix: an animal's own choice to socialize is refused while the person is talking to somebody else. It asks again later, and other people are open to it meanwhile. EA has the same rule for hugs in groups. A hungry animal does not wait with "Beg for Food" or "Beg for Harvestable": below EA's own line for "considered hungry" (shipped -35, `kHungerLevelUnderWhichPetIsConsideredHungry`) both stay open, so an empty bowl is not overlooked during a long talk. An order of the player to the animal still works at once, and an animal that is already on its way is not stopped.

## drinkinpeace

- Cause: EA lets nobody begin a talk by his own choice with somebody who is eating, because the other one's half of the talk is more urgent than the meal and would end it (`SocialInteraction.CreateSocialB`, `InteractionQueue.RemoveLowerPriorityInteractions`). The test (`SocialInteractionA.Definition.CanSocializeWith`) names hunger and bladder. A horse that drinks gets `HorseThirst` from the trough and the pond, so the test lets the talk pass.
- When: A horse drinks, somebody in the family or another animal feels like talking to it, and the drink is over half way. In five long runs about half of the drinks at the trough and the pond were cut with the reason that such a talk leaves, but only 4 of 70 meals at the hay pile, where the rule holds. The log does not name who cut them, so that talks are the cause is likely, not proven; the test names the Sim.
- Fix (1 Jan 2027, proven in game on 2 Jan, run multi-26a): the same refusal, with EA's own answer, while the first action of a horse satisfies `HorseThirst`. As with eating, this begins when the horse sets off for the water. Orders of the player still work at once, and a talk already on its way is not stopped. It is asked after `petjoinstalk`, in the same hook, and changes nothing there.

## hugkeepsgroup

- Cause: after every social that needs two Sims in one place, EA makes all others in the talk leave and walks them away (`SocialInteractionA.Run`).
- When: At a party the player hugs one guest, and the other three turn round and leave.
- Fix: the others stay when the social is not romantic. EA's own group placement puts everybody in a circle again at the next thing somebody says. Romantic socials still send the others away. Free will never starts such a social between two members of a group (EA's own test), so it is mostly the player's orders that reach this; a Sim who comes from outside by himself to hug somebody in the group also no longer breaks it up.
- Why it is on: The user of this fork decided on 2026-12-23 that the game should work this way, so it is ON by default. Not tested in game: it is ON by that decision, not by a result. Read once more against EA's code: only the mark that EA reads right after this point is cleared, and nothing later in the action reads it. Who is in the talk does not change, so each Sim can still leave or be called away as after any other thing said in the group. What the player loses: a hug no longer gives the two of them a moment alone; for that they have to walk off. Other paired socials that are not romantic, a fight among them, keep the group too.

## Overlap

- #1754 (docs/9000, `QueueOrders.cs`): other methods (`InteractionQueue.AddInteraction`, `CancelAllInteractions`). This branch carries its own copy of the rule, about 30 lines, because #1754 is not in main. Merge in any order. When both are in, the helper `OrdIs` can replace the flag test here.
- simler90's core mod replaces `SocialInteractionA.Definition.CanSocializeWith` (Bonehilda and resort desk). The hook runs its body or EA's unchanged and only looks at the answer.
- `couplerules1222` (docs/10001) hooks the same method for another case, and `talkmemory1222` (docs/10002) hooks `CallProceduralEffectAfterUpdate`, too. The hooks stack in any order.

## More to measure

`hugkeepsgroup-force` also shows how the group settles: 15 game minutes after the hug it writes how many are still in the talk, how far apart they stand and how many look to the middle.

## Looked at and left alone

- Flirting next to one's own partner: nothing in EA's choice asks whether the Sim has a partner. A rule would be a choice of personality made for the player's Sims, and simler90's core mod already makes one in `Autonomy.CalculateScoreForSocial`. Documented, not built.
- "Social done" events after a talk that was broken off: EA counts a talk as done when at least one round was played (`flag || num2 > 0`), and gives liking for it, too. The events follow the same idea. Not a bug.
- The hint "he is in a bad mood" that could throw: it needs `ActionData.MoodGate`, which nothing in the game ever sets. The code is never reached.
- "Talk about the Sim in the room" is never offered: a dead topic. Its callback would tell the player about talks between strangers, so it needs more than being switched on.
- `SocialComponent.TerminateSocialsOnLeavingConversation` has no caller. Calling it would delete orders of the player.
- Actions of the other Sim that are linked to a third Sim (a dance, a game) are still cancelled by a social with the same priority: EA compares the priorities there.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. `drinkinpeace-force` has no step of its own
and no queue: it calls `DrinkInPeaceCheck` with its own horse and woman at a bought trough (others on the lot are noted first and left alone), names who cut the drink, and counts which of her orders were taken and which the rule refused. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
