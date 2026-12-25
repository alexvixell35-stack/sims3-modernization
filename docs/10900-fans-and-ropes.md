# 10900. Fans of a star, and friends at the velvet ropes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FansAndRopes.cs`, checks in `FansAndRopesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

EA's own tests beside these: the photo with the star is pushed only when the fan has at most one action and no order (`DoPositiveReaction`); the autograph has no such test. Shipped values: autographs from celebrity level 4 (`kMinCelebrityLevelForReactionToCelebrity` 4, 2, 3, 3), weight 1 of 10 (`kReactionToCelebrityRelativeWeights` 1, 5, 3, 1), cooldown 8 hours.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `fanwaits` | on | 96000 / 96001 / 96002 | a fan who wants an autograph or a photo with the star waits until the orders of the player are done |
| `fanagain` | on | 96003 / 96004 / 96005 | a fan who could not react to a star can do it another time |
| `ropesgroup` | on | 96006 / 96007 / 96008 | a friend who is stopped at the velvet ropes stays with the player's Sim |

96009-96029 are spare.

## fanwaits

- Cause: a fan asks for an autograph with the priority High, and the star's side of the talk takes that over: what the player ordered him to do ends.
- When: From celebrity level 4 on, in a full club several times a night: the star dances or orders a drink, a fan comes, and he stops. The other way round, a Sim of the household who passes a star of the town drops his order and runs for an autograph.
- Fix: while the star or the fan is a Sim of the player and has an order that runs or waits, the request is put aside. Every minute it is asked whether both are done. Then EA's own push runs, with EA's own tests. Several fans come one after the other. The request is forgotten when the two are not on the same lot any more, or in the street further apart than EA's distance for noticing a star; the fan is then free to react the next time. The same holds for the photo with the star, which is pushed with the rank of an order. An order that never ends by itself (dancing) keeps the fans waiting until the player ends it.

## fanagain

- Cause: a Sim who notices a star is put on a list and stays there when his photo or his wave was not possible; on the list he never reacts again.
- When: EA does not even try the photo with the star when the fan has two things in his queue. The list is saved, so in an old save more and more people do not notice the star any more.
- Fix: when a Sim comes near a star, before and after EA's own step, he is taken off the list if nothing in his queue has to do with it (no reaction, nothing with this star as its target).
- Neighbour: `celebwaitreact` (docs/701, on) already does this for an NPC and an NPC star when he comes near again; `fanagain` adds the pairs with a Sim of the player and the moment right after the refusal.

## ropesgroup

- Cause: the velvet ropes send every NPC home at once who may not enter, also when he is out with a Sim of the player.
- When: The player goes to a club above his level with two friends. The friends are on their way home while he still talks to the bouncer; a bribe would have let in all three.
- Fix: an NPC who is in a group with a Sim of the player on the same lot is not sent home at the ropes; he stays there and EA's rules for groups decide when he leaves. When one member gets in, the others may enter (EA's own rule in `CanSimEnter`). NPCs without the player go home as before.

## Overlap

- #1754 `ordersfirst` keeps the orders that wait and says that the running one still stops. This is the missing part. `ropesresume` (#1754) gives the player's own order again when he is in; `ropesgroup` keeps his friends there until then.
- #1784 `socialorders` sorts a social of another Sim in front of the orders. A fan who waits has no social yet, so the two do not meet.
- simler90's core mod (version 242) replaces `VelvetRopes.EmergencyExit.Run` with a random chance. The hook only stands around the method and calls whatever is installed. It does not change the other methods.

## Looked at and left alone

- Other reactions that EA pushes with the priority High: burglars, mummies, ghosts, the UFO, the panic of a ghost hunter, a birthday and a fire. These are dangers or big events, so they come first. The bar fight is in the PR for the bar.
- `StinkJuicePotion`, `BuffSnuckIn`, `Homework.CopyingReactionCallback`, `RepomanSituation`: they use `AddNext` with High for something small. Low; `ordersfirst` keeps the queue there.
- A household Sim who finds the bouncer busy is told "no" without having asked. The bouncer's answer would be the same (EA: no below 75 liking), so nothing is lost.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
