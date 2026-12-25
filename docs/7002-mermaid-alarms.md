# 7002. Mermaid timers and the NPC mermaid household (2026-12-22)

Status: built from code; of the forced tests only `mermaidreact-force` has shown both results in the game (see the end). Source `mods/ts3fixes/src/MermaidAlarms.cs`, checks in `MermaidAlarmsChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified,
decompiled] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `mermaidrefill` | `kMermaidRefill` | on | 59040 / 59041 / 59042 |
| `mermaidteenalarm` | `kMermaidTeenAlarm` | on | 59043 / 59044 / 59045 |
| `mermaidreact` | `kMermaidReact` | on | 59046 / 59047 / 59048 |

59049-59059 are spare.

A mermaid has one alarm of 48 hours (EA's data). When it ends without an ocean swim or a dive she gets Diving Deficiency (24 h), then
Adapting to Land (24 h), then she turns human. Each swim or dive starts it again.

## mermaidrefill

`Household.MermaidHousehold` holds the NPC mermaids that `NPCMermaidManager` sends to dive lots: 4 on Isla Paradiso, 1 elsewhere. Two
mistakes work together:

- `OccultMermaid.AddDivingDeficiencyBuff` does not ask who the mermaid is. One of these NPCs who stays in the world for four days turns
  human.
- `RefreshMermaidHousehold` (daily, 17:00) compares the number of members with the wanted number. A human member still fills the place, and
  `GetValidMermaidVisitors` skips her. In time dive lots get no mermaids [inferred].

Fix: for Sims of that household the alarm starts again instead of giving the moodlet, and a running Adapting to Land ends the same way.
The refill also adds one mermaid a day, made with EA's own steps, while the household is full by EA's count but has too few mermaids. Members
who already turned human stay in the household as they are.

**With `mermaidtimer` (docs/2036, #1110).** That fix keeps the alarm's remaining time over a load, where EA starts 48 hours again. Without
this fix it makes NPC mermaids turn human more often. The two swap different methods (`SetupSimHandlers` there, `AddDivingDeficiencyBuff`,
`OnTimeout` and the refill here), so the merge order does not matter: the kept alarm ends, and for this household it starts again.
`mermaidtimer` needs no change.

Resident NPC mermaids still turn human when they never swim. EA fills their numbers with the `AddMermaids` story action, and
`lovestoswimdraw` (#1468) gives them the wish to swim. Not changed.

The alien household has the same member count, but no timer takes the alien state away. Not changed.

## mermaidteenalarm

At a toddler or teen birthday `AgeUp` adds the mermaid occult again. The new `OccultMermaid` starts its own alarm in `SetupSimHandlers`.
Then `MergeOccultData` copies the old object's handle over it. The new alarm still runs, and nothing can stop it: 48 hours after the birthday
she gets Diving Deficiency even if she swam that day. The old reaction broadcaster also keeps running next to the new one.

Fix: after the merge there is one alarm with the old time left, owned by the new object. If the old alarm was already over (a child cannot get
the moodlet), the new object's own alarm counts. The old broadcaster is ended. `mermaidtimer` recognises an alarm by its owner, so it can keep
this one over a load too.

**The vampire twin is not a bug.** `AgeUp` adds the vampire occult again at a toddler and a young adult birthday.
`OccultVampire.SetupSimHandlers` and the broadcaster are for young adults and older only, so the old object of a baby or teen has no alarm and
no broadcaster to leave behind. `npcageoccult` (#1111) uses the same two birthdays. No other code adds the occult to a Sim who has it.

## mermaidreact

The occult object belongs to the Sim's description and outlives the Sim in the world. `StartMermaidReactionBroadcaster` makes a broadcaster only
when the field is null. After she leaves and returns, the field still holds the one of her old Sim object, so nobody reacts to her scales until
the tail goes on and off once. Fix: `SetupInstantiatedSim` drops a broadcaster that is not for this Sim. Vampire, mummy and SimBot always make
a new one.

## Read, not changed

- The daily refill makes a Sim with all its outfits in one frame. It runs at most once a day until the household is full, and with this fix
  the household stays full. EA's `AddOccultType` holds nearly all of the work and cannot be split from outside.
- The scale broadcaster searches for Sims once a minute, like every other broadcaster in the game.

## Forced repros

| Repro | What it does | Off | On |
|---|---|---|---|
| `mermaidrefill-force` | EA's daily refill of a full household without a mermaid | none | one |
| `mermaidteenalarm-force` | The occult added again, as at a teen birthday | 2 alarms | 1 alarm |
| `mermaidreact-force` | Simulated, one command: EA's setup with an occult object whose old broadcaster ended | none for her | a new one |

`mermaidreact-force` gave both results in the game (r43-ip21) in its first form, which made an NPC a mermaid. Turning her human again then
threw inside EA's `OnRemoval` and left her with part of the mermaid state for that session. Now the NPC is never made a mermaid. The new form
has not run in the game yet. The undo of the other two tests finishes the removal itself when EA's code throws.
