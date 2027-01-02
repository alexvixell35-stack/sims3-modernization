# 2326. Spells and seasons with NRaas Hybrid and Tempest

Code: `mods/ts3fixes/src/ModMagic.cs`. Each part has its own switch, on by default. Without the mod a part does nothing. The mods' methods are patched
once, after the first world load. The holiday is already repaired in the newest source of Tempest; the other faults are reported to the mods as changes
to their source. These fixes stay until released versions have them.

## `spellfail`: a witch never fails, a skilled fairy always does (Hybrid)

Hybrid replaces the game's spells. Before it rolls for success it prepares the wand, and that takes the wand out of the inventory. The roll then looks for
a wand in the inventory. A witch with one wand has none there, and without a wand the spell counts as a success. So spells never fail. With a second wand
the roll works, but the backfire is rolled on a success, where nothing reads it. The fix rolls with the wand in hand and, as the game does, rolls for a
backfire only after a failure.

If the player allows fairies to cast a witch spell, the comparison of skill and level is the wrong way round: only a fairy at exactly the lowest level
succeeds.

**What changes for the player:** spells fail and backfire again, at the chances of the game.

## `spellduel`: a duel ends before it begins (Hybrid)

Hybrid asks both duelists for the level and the strength of a big spell. With a beginner or a tired witch the duel ends without a message. The game's own
duel asks only for a wand. Real spells keep the mod's rules.

## `earlyholiday`: a holiday on day 1 or 2 never comes (Tempest)

The mod subtracts 2 from the chosen day. Day 2 becomes 0, which is skipped. Day 1 becomes a day millions of years ahead. In a season of 3 days the default
falls on day 2 as well. Both days now mean the first whole day of the season. If the mod's own count gives a usable day, the fix stays out of the way.

## Test

`modmagic-force`, Steam 1.67, Bridgeport, simler90's core and NRaas mods loaded, one start of the game.

| | off | on |
|---|---|---|
| a fairy of level 5 casts a witch spell of a lower level, 20 rolls | 20 failed | 0 failed |
| a witch casts with a chance of success of 0 and of a backfire of 100 | the spell works | it backfires |
| a duel with a witch of level 1 | ends before it begins | both hold a wand and duel |
| a holiday on day 1 or 2 of a season of 7 days | never | on the first whole day |
| a holiday on day 3 and on day 5 | comes | comes |

Not run: a duel to its result, a holiday through its whole day, EA 1.69.
