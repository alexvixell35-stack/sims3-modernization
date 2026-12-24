# 8200. Sculptures and the sculpting station (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Sculpture.cs`, checks in `SculptureChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `sculptopppay` | on | 69000 / 69001 / 69002 | an opportunity that wants sculptures pays 1.25 times the value of every piece handed in, whatever object it is |
| `sculptfinishedkeep` | on | 69003 / 69004 / 69005 | a sculpture that went through a trip, the library or the bin is still finished: it can be viewed, named and sold |
| `icemeltkeep` | on | 69006 / 69007 / 69008 | an ice sculpture that was melting goes on melting after a trip |
| `sculptstuckdone` | on | 69009 / 69010 / 69011 | a sculpture whose Sim was reset in the last seconds is finished, and the station is free again |
| `sculptclockreset` | on | 69012 / 69013 / 69014 | a new sculpture starts with a full first stage of its own material |
| `npcsculptsell` | on | 69015 / 69016 / 69017 | an NPC who finishes a sculpture on a community station sells it, as NPC painters do at an easel |

69018-69029 are spare.

## sculptopppay

- Cause: CalculateSculptureReward counts only objects of class Sculpture, but the hand-in test takes every object with a SculptureComponent; the statue on the base of a sculpted Sim is looked for in the wrong list; and the pieces are destroyed before their value is read, which falls back to the catalog price.
- When: At least 54 of the 96 pieces in the shipped SculptingData are chairs, stools, tables, toilets, an easel, a gnome and so on. They are taken and pay nothing. A sculpted Sim counts only its base, which is worth 0. Players reported both. 11 opportunities use this reward.
- Fix: when EA collects the pieces for the hand-in, their values are added up, with the statue on a base. The reward is EA's multiplier (1.25) on that sum. EA's own result stays when it is higher or when the list is another one.

## sculptfinishedkeep

- Cause: SculptureComponent exports every field but mIsFinished.
- When: After a trip nobody can view the piece and its maker cannot name it. Put back on a sculpting station, its menu is switched off, so it cannot be sold and blocks the station.
- Fix: the flag is exported under a key of its own (EA's reader skips unknown keys) and read back. A piece without the key counts as finished, because an unfinished one only exists on a station. Pieces an earlier trip broke are repaired only when it is certain: not on a station and with their menu on, or on a station that holds no work. Work that was exported together with its station starts again at the first stage, so it can be continued or scrapped.

## icemeltkeep

- Cause: the melting alarm of an ice sculpture is not exported and nothing starts it again.
- When: An ice sculpture taken on a trip, or from the library, never melts. The sculptor with the Ice Personality challenge still makes ice that lasts.
- Fix: "was melting" is exported with the piece. A second after the import EA's melting alarm starts with EA's full time. Ice from before the fix is left as it is, because nothing tells whether it should melt.

## sculptstuckdone

- Cause: the station leaves its last stage only in FinishSculpture, which runs after the last animations; the loop of Continue does nothing in that stage.
- When: A reset in between leaves the station in EntirelyGone. Continue then sculpts forever, and no new piece can be started until the player scraps it.
- Fix: after a reset of the station, and once after a load, a station that is not in use and stands in that stage gets EA's `FinishSculpture` one second later (real time). The sculptor gets the credit; no notice.

## sculptclockreset

- Cause: only GoToState sets the clock of a stage; a new sculpture begins in stage Untouched with whatever the last piece left.
- When: Scrap a piece a minute before a stage ends and the first stage of the next one lasts a minute; start metal after ice and it has the time of ice.
- Fix: the clock of a new sculpture is set to EA's own `TimePerStage`, as `GoToState` does for every later stage.

## npcsculptsell

- Cause: Easel+Paint sells the canvas of an NPC when it is done; the sculpting station has no such step.
- When: The piece stays on the station, and Create is gone for every Sim until a player sells it.
- Fix: after EA's `FinishSculpture`, an NPC on a community lot gets EA's own Sell interaction as the next action. Homes are left alone. The player's Sims never sell by themselves.

## Overlap

No other ts3fixes switch swaps these methods. #1671 (`loopsoundreset`) swaps `Run` of Continue Sculpture and Sculpt Sim, which this branch does not touch. #1151 fixes the cost of Sculpt Sim. docs/data/mod-method-diff.csv lists none of these methods, so simler90's core mod does not replace them as far as that list shows.

## Looked at and left alone

- `ContinueSculpture.Run` always reports failure (an earlier lead). Nothing the player sees was found.
- Create Sculpture spends one stage more than Continue and Sculpt Sim, and its progress bar starts below zero: it does not call `GoToNextState` after the first swap, the other two do. Making it equal would shorten every sculpture by a quarter, so this is left for the maintainers to decide.
- Unfinished work of an NPC that blocks a community easel or station: a separate lead.
- Paintings, photos, nectar, inventions, scrap and spirits: their rewards read a value that survives the destruction, with the right type. Clean.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

## Install order of the pay hook (2026-12-23)

EA's `RewardsManager` binds `OpportunitiesVariableRewardFunctions.CalculateSculptureReward` to a delegate during the start-up event [verified,
decompiled], and EA's handler for that event runs before ours. From `ApplyTuned` `Patch` refused the hook as "already compiled", so
sculptopppay changed nothing: a hand-in of several pieces still paid EA's sum. The hook now goes in from `Apply`. It acts only on a list that
`CollectHook` has noted, so with the switch off at load it is EA's method. Not run in game since this change; the applied log must say
`OpportunitiesVariableRewardFunctions.CalculateSculptureReward: ok`.
