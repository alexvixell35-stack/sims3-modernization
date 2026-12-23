# 12234. Upgrades of objects in use stay in the menu (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/UpgradeWait.cs`, checks in `UpgradeWaitChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**When the wait ends.** The object is free; the player cancels; another exit reason comes that EA's lines react to (`ExitReason.Default`); a need gets critical; the object breaks or gets this upgrade from somebody else; or the limit is over. At the limit the Sim shakes his head with a picture of the user, as in EA's lines.

**Critical needs.** Once a minute EA's own `Motives.StressExitCheck` is asked, the check with which EA's orders end when a need gets critical, and the order ends with EA's reason for it. EA applies it only to orders with a mark in their tuning; the wait always applies it.

**The limit.** The juice keg has its own: 15 sim-minutes in the shipped XML. Jukebox, karaoke machine and dartboard have none. For them the dishwasher's is used, 20 in the shipped XML (code default 15), because the dishwasher has both a line and upgrades. That it applies to these three is our choice, not EA's. Both are read from the game when they are needed. No number of our own is added. A long dart game can last longer; then the order ends and has to be given again.

**Why not EA's line itself.** `SimQueue.WaitForTurn` waits for the Sim in front in the line. The users of these objects never join one (only the keg has a line at all), so it would let the Sim through at once. The wait repeats its inner loop with its own distances (1.2 to 3) and its interval (1 minute). `SimQueue` is not hooked here.

**Nobody is sent away.** No exit reason is set on another Sim, and no place in a line is taken. If somebody else starts to use the object while the Sim walks the last steps, EA's order ends as it does today.

**Free will.** A Sim's own choice and Sims who are not played get EA's answer unchanged, so there are no new upgrades on their own.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `upgradewait` | on | 114730 / 114731 / 114732 | upgrades of an object in use stay in the menu; the Sim waits beside it |

114733 counts entries shown greyed out, 114734 waits that ended at the limit. 114735-114759 are spare.

## upgradewait

- Cause: the menu test of these upgrades says no without a reason while anybody uses the object, so the entry is gone. Other upgrades (computer, bathtub) are offered all the time, and dishwasher and nectar maker show a greyed entry with a reason.
- When: A Sim sings, throws darts, sets a playlist, draws from the keg, cooks or bowls, and the player looks for the upgrade.
- Fix: for the player's order EA's other conditions are asked one by one (not broken, not upgraded yet, the right model or skill), and when only "in use" was in the way:
    - Jukebox, karaoke machine (both upgrades), dartboard and juice keg: the entry stays. When the order's turn comes and the object is in use, the Sim walks to it, stands at the distance EA's lines keep, and looks once a minute. When it is free, EA's own order runs from its start.
    - Stove (all three upgrades) and bowling lane: the entry is greyed out with EA's text "This object is in use". The stove's order never asks whether somebody cooks, and the lane's order closes the lane before the Sim walks there, so neither may start while it is in use.

## Overlap

- simler90's core mod replaces none of the methods swapped here (docs/data/mod-method-diff.csv has no upgrade method).
- `evictwait`, `cookwait` and `cookotherstove` (#1879) work on lines and on cooking. #1879 hooks `SimQueue.WaitForTurn`; this branch neither hooks nor calls it. No method in common.
- `bowlinglane` swaps other methods of the lane. No method in common.

## Looked at and left alone

- **Electro dance sphere.** Its three upgrade orders never ask whether the sphere is in use when the Sim arrives. They stay hidden, as today.
- **Wardrobe** (the witch's upgrade) stays hidden while in use.
- **Tinker** is one generic class for all objects and cannot be swapped. It stays hidden while the object is in use.
- **TV** hides its upgrades while anybody watches, through a different test. Not touched.
- Computer and bathtub are offered while in use, but the order ends when they are still in use at its turn. Not touched here.
- A bowling lane that is being upgraded already keeps the entry hidden.
- **What the repro does not cover.** It runs the jukebox's order only. The other objects have hooks of their own with the same wait and no repro. The greyed entries, the limit and the cancel are not tested.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
