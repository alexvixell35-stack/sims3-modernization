# 11001. Box stalls (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PetStall.cs`, checks in `PetStallChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `stallsleeper` | on | 97030 / 97031 / 97032 | by their own choice nobody cleans a stall while the horse in it sleeps or follows an order |
| `stallcleanfirst` | on | 97033 / 97034 / 97035 | the family leads a tired horse into a clean stall, not into a dirty one that it refuses |
| `foalstallhungry` | on | 97036 / 97037 / 97038 | a hungry foal alone in a stall may look for food outside at "Hungry", not only at "Very Hungry" |

97039-97059 are spare.

## stallsleeper

- Cause: who cleans a stall sends the horse out first and waits until it has left, without a limit. The test never asks who is inside. Meanwhile the stall counts as "being cleaned" and no horse may enter.
- When: At night the horse sleeps in the stall and somebody of the family or the maid comes to clean: they stand there for hours, or the horse is woken, leaves, and sleeps outside.
- Fix: an autonomous cleaner (family, maid, butler and others) does not get "Clean" while a horse in that stall sleeps or has an order of the player in its queue. It is asked again later. An order of the player to clean works as before. The mark "being cleaned" is not touched.

## stallcleanfirst

- Cause: the choice takes the favourite stall or any empty one and does not ask whether it is dirty. A horse that is put into a dirty stall refuses it.
- When: Shipped: dirty from 7 points (`kPointsBeforeDirtyLow`), the family cleans from 8 (`kPointsBeforeAutonomousClean`). A tired horse (energy below -50, `kEnergyThreshold`) is led to the gate, shakes its head and stays outside, again and again.
- Fix: when EA's choice is dirty and the horse is not a Piggy one, an empty clean stall at home is taken; with none, the horse is not led anywhere, as when all stalls are taken. Orders of the player are not touched, and the two numbers stay as they are (the comment of the tunable asks for the gap).

## foalstallhungry

- Cause: the line that lets a hungry foal out asks for the "Hungry" moodlet of people. Animals have one of their own.
- When: A foal is shut in without its mother: from hunger -36 to -60 it stands there, and only "Very Hungry" lets it choose the hay outside.
- Fix: the animals' "Hungry" moodlet counts too. A foal with its mother in the stall stays, as EA has it.

## Overlap

- `stallgateportal` and `stallleader` (docs/8900) and `boxstallwait` in the main branch change other methods of the stall.

## Looked at and left alone

- "Put in Stall", "Let Out" and "Call Pet" also wait for an action at the end of somebody's queue. They are orders and can be cancelled.
- "Collect Fertilizer" in a self-cleaning stall sends the horses out in the same way, but nobody chooses it on his own (no pull in the shipped tuning).

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
