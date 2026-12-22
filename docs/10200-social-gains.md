# 10200. Skill gains that nobody ends (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SocialGains.cs`, checks in `SocialGainsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `djsocialgain` | on | 89000 / 89001 / 89002 | the three DJ socials give their skill points once instead of every minute from then on |
| `airguitargain` | on | 89003 / 89004 / 89005 | the air guitar gain ends with the song |
| `tabletworkgain` | on | 89006 / 89007 / 89008 | the homework gain ends with the homework on a tablet |
| `socialgainstop` | on | 89009 / 89010 / 89011 | a tune-up or a talk about a sprite that is broken off ends its skill gain too |

89012-89029 are spare.

## djsocialgain

- Cause: Give Track Mix, Sell Remix Album and Talk About DJ Skill start a gain per minute when the social is over, and nothing ends it; EA describes the numbers as the points awarded for the social.
- When: One such talk goes on training the hidden DJ skill until the Sim leaves a DJ booth, is reset or has learned everything. Undisturbed, one sold album is enough for level 5 in about a day and a half, and the album price and unlocks jump with it.
- Fix: the gain EA has just started is ended at once and its tuned number is added one time with EA's own method, as the DJ booth does for a good request. Money, notices and events are not touched. A minute after a world load, a DJ gain that is still running is ended for every Sim who is not at a DJ booth and has no booth in his queue; only the booth and these socials ever start one. Points earned before stay.

## airguitargain

- Cause: the song starts a gain of the hidden Air Guitar skill and never ends it.
- When: After one song the skill is full within a few days, and the game reports the Sim as practising it all the time.
- Fix: the gain is ended right after the song, in the step where EA stops listening for level-ups. A gain left running in a save is ended on load when no air guitar is in the Sim's queue.

## tabletworkgain

- Cause: homework on the store tablet starts a gain of the hidden Homework skill and never ends it; all four ways to do homework on paper end theirs.
- When: After homework on a tablet the child gets faster at homework day and night.
- Fix: the gain is ended when the homework is over, also when it is broken off. A gain left running in a save is ended on load when the child has no homework, tablet or school in the queue.

## socialgainstop

- Cause: Tune Up, Pro Tune Up and Get To Know a sprite start a gain when the social begins and end it in the callback for the end, which the game skips when the social is broken off before its first loop.
- When: A cancelled tune-up trains Bot Building, a cancelled talk about a sprite trains Advanced Technology of both Sims, until something else ends a gain of the same skill.
- Fix: the gain each Sim got from the social is noted, and what is still running when the social is cleaned up is ended. Only that share: a gain the other Sim has begun meanwhile goes on. When EA's own end has run there is nothing left to do.

## Overlap

- `hugkeepsgroup`, `socialorders` and `petjoinstalk` (docs/10000, `fix/talkorders1222`) hook other methods. The clean-up of a social is also hooked by `fightbroadcastend` (on main) and `fairygifts`; the hooks chain in any order. No merge order is needed.
- A player who cancels a tune-up after its first loop still gets the whole result, as before; `cancelnopay` (docs/10203, off) is about that.
- simler90's core mod does not change any of these methods.

## Looked at and left alone

- Gains of Bot Building and Advanced Technology left running in a save by a cancelled social are not ended on load: many objects start gains of these skills, so a stray one cannot be told apart for certain. They end with the next gain of the same skill.
- After-school activities start gains too, and the school run ends them. The practice fight of werewolves has its own start and end steps, but no shipped social uses them.
- Tutoring, teaching to walk and talk, snorkelling: each ends its gain in the clean-up.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
