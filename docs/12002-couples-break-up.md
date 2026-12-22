# 12002. Couples of the town can break up (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SplitCouple.cs`, checks in `SplitCoupleChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

What to expect, from the shipped values: a quarrel sets the liking to 0 to 40 (`Friend` 40, less up to `kMaxRelationshipChange` 40). EA's limits (`StoryProgressionExit`) are 10 for steady couples, 30 for engaged ones and -30 for married ones. So about one quarrel in four ends a steady couple and three in four an engaged one. Married couples practically stay together, as EA's limit has it; only traits that make losses larger can take one below -30.

Nobody moves out: EA's branch does not do that. Two who live together go on living together as exes until the story progression moves one of them.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `spcouplesplit` | on | 107080 / 107081 / 107082 | a quarrel in EA's story progression can end a couple, by EA's own branch and limits |

107083-107089 are spare.

## spcouplesplit

- Cause: the branch for a break-up is the "else" of a test that is true for every couple, so it never runs. What runs in its place can only move the couple one step up, by chance.
- When: Every couple of the town. EA's story progression picks two partners for "Antagonize", their liking falls, and nothing follows. Couples only ever get closer, so over the months the town has no singles left.
- Fix: a quarrel between two partners goes through EA's own branch: the liking falls as before, and when it is below EA's limit for the state, the couple becomes "Ex" or "Ex Spouse". Above the limit nothing happens; a quarrel no longer brings a couple closer. The anniversary goes as with a divorce by the player. **Never near the player:** a couple with a Sim of the played household, or with somebody who is romantically tied to one, is left to EA's method as today.

## Overlap

- **simler90's core mod** replaces this method and has its own break-ups. The switch is not patched beside it (one line in the applied log); the repro reads NOBUG in both arms there.
- NRaas StoryProgression replaces EA's story progression as a whole, so this never runs with it.
- `sprecheck` (docs/588) hooks the caller. No other fix of ours hooks this method.

## Looked at and left alone

- Raising the limit for married couples: that would be tuning.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
