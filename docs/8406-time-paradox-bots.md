# 8406. Time paradox and bots (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FutureSims.cs`, checks in `FutureSimsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `traveldeathvisible` | on | 71190 / 71191 / 71192 | a Sim whom the time paradox cannot kill where he stands does not stay invisible |
| `chipchallengenotice` | on | 71193 / 71194 / 71195 | the "Chipping In" challenge is noticed when the last schematic is learned |
| `botbuypay` | on | 71196 / 71197 / 71198 | a bought Plumbot is paid for also when it is slow to step off the pedestal |

71199-71219 are spare.

## traveldeathvisible

- Cause: DeathFromTravelSickness fades the Sim out and asks for his death; Sim.Kill refuses on the street, for a pregnant Sim and for an NPC with no Sim of the player on the lot, and the result is not looked at.
- When: The moodlet "Do I Even Exist?" runs out while the Sim walks down a street: he lives on and is invisible until something else fades him in. The same step ends families of descendants that EA removes.
- Fix: when the Sim is not dying after EA's step, he is faded in again. Whether he can die there stays EA's decision.

## chipchallengenotice

- Cause: BotBuildingSkill looks for new challenges after a nanite and after a tune-up, but not after a schematic, on which this challenge counts.
- When: The discount of the challenge works at once, but the notice comes only with the next nanite or tune-up, perhaps days later.
- Fix: EA's own test for new challenges runs when the schematic that meets this one is learned. It shows the notice and sends the event for skill challenges.

## botbuypay

- Cause: the bot joins the household first; the price is taken after a wait of 40 minutes for it, and the event comes after a second wait. When a wait fails, EA returns, and the bot stays.
- When: The bot is held up or its first action is cancelled: it is free, and the wish and the quest step "buy a Plumbot" do not count.
- Fix: the funds of the buyer are watched during the purchase. If the bot is in the household and the price was not taken, it is taken now (EA's price), and the event is sent. If only the event was missing, only the event is sent.

## Overlap

- fix/plumbotfixes repairs the same shape for a bot that is built (`newbotcredit`) and the check for a pedestal in use (`botstationinuse`). No shared method with `botbuypay`.
- fix/lifeoppnotice does for eleven other skill methods what `chipchallengenotice` does here; the Bot Building skill is not among them.
- `BotArenaCareer` builds its prices for trait chips before EA's tuning file is read: already in fix/tunecctor.
- simler90's core mod changes none of these methods (docs/data/mod-method-diff.csv).

## Looked at and left alone

- Two buyers at one bot pedestal: already in fix/plumbotfixes.
- `HoloDiscManager` walks its whole list each tick to find one thirtieth of it: cheap comparisons, not measured, and the task is saved with its place in the method. Not worth the risk.
- Clothing pedestal: "Purchase Custom Outfit" sends the event "bought an outfit" also when the player cancels, so a quest step and a wish can be met for nothing. Low, and a fix needs a copy of the whole trip through Create a Sim. Left as a follow-up. The same test for a deleted outfit is off by one in five places (`CurrentOutfitIndex > GetOutfitCount`): follow-up.
- The Unstable trait can start an episode when the Sim travels alone, not with "Travel With": it cannot be told from the code whether EA wanted that.
- `BotBuildingSkill`, `BotArenaCareer`, the moodlets of the time paradox, the High-Tech Collector and More Than a Machine wishes: read, nothing else found. The other future wishes were not read.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
