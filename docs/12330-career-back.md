# 12330: what a career level gives comes back after a demotion and a new promotion

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/CareerBack.cs`, checks `CareerBackChecks.cs`, repros
`ForceCareerBackHandlers.cs`. No tuning value and no career data changes. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `raidback` | on | 117221 / 117222 / 117223 | an International Super Spy who reaches level 10 again may raid the Criminal Hideout again |
| `newsstoryagent` | on | 117224 / 117225 / 117226 | the Special Agent (levels 8 to 10) gets the social "Tell Intriguing News Story" |
| `newsstorykeep` | on | 117227 / 117228 / 117229 | that social comes back when newer topics pushed it out, and after a new promotion |

117230-117260 are spare.

## raidback

- Cause: `LawEnforcement.OnPromoteDemote` clears the raid flag when level 10 is left. Only the level's reward sets it, and
  `Career.GivePromotionRewardObjectsIfShould` gives a reward only above the highest level ever reached.
- Fix: the flag is set again when the current level's own reward is `RaidCriminals` and the flag is missing: after a promotion, when a
  save is loaded, and at the start of a work day. So a Sim who lost it in an existing save gets it back.
- EA's gate for rewards is not touched: no object, no bonus and no second police car. No extra notice either: EA's promotion text for the
  level is shown as always.

## Siblings

Every class that overrides `OnPromoteDemote`, and every one that gives level rewards or sets things in `SetLevel`, was read. Only Law Enforcement has the fault.

| Class | What a demotion takes | Back at the next promotion? |
|---|---|---|
| Business | "Hold meeting" at the workplaces | yes: it overrides the gate (the model for this fix) |
| Criminal | the aura of the evil branch | yes: `SetLevel` makes it |
| Fortune Teller | the aura of the mystic branch | yes: `SetLevel` makes it |
| Journalism | nothing in the hook, but the topic's test fails below level 10 | no: `newsstorykeep` |
| Medical | the pager outside its levels | yes: `SetLevel` |
| Pro Sports, Music, Political, Education | chat topics | yes: `SetLevel` adds them |
| Astronomer, Bot Arena | nothing: unlocked holo pets stay | - |
| Game Developer | nothing; EA gives another laptop each time the level is reached | - (left alone) |
| Sports Agent, Science, Film, Military | nothing: objects, awards and the hidden salute trait stay | - |

## newsstoryagent

- Cause: the reward of level 8, `ImpressiveStorySocial`, adds the chat topic "Career Journalism". Its test, `HasCareerJournalismTopic`,
  accepts only the Star News Anchor's reward name, so the topic is thrown out at the first chat.
- Fix: the test also says yes for a Sim in Law Enforcement whose current level has that reward or follows it in the same branch.
- **Our choice, not EA's: levels 8 to 10.** EA's rule reads the current level's reward only, so it would stop at level 9.
- The intent rests on the shipped level row and the code written for it: no text of the game promises the social to the agent.
- A Sim who became Special Agent before this fix gets the topic when the save is loaded.

## newsstorykeep

- Cause: EA adds the topic once, at the first promotion to the level. It is one that can be forgotten, in a list of 8, and the reward is
  not given a second time. Doctors, athletes and musicians get theirs again.
- Fix: the topic is added again when it is missing: after a promotion, when a save is loaded, and at the start of a work day. It holds for
  the agent too when `newsstoryagent` is on.
- Between two work days it can still be missing for a while. How often it gets pushed out in play was not measured.
- Downside: in a full list the topic takes the place of the oldest one.

## Saves

Nothing of our own is saved. The raid flag and the chat topic are EA's fields, with values EA writes too. Without the mod the flag stays
as it is, and the agent's topic is thrown out at the next chat.

## Other PRs

#1867 (docs/11801) hooks `LawEnforcement.GivePromotionRewardObjects` and `Journalism.GivePromotionRewardObjects` (a Sim out of the world,
notices about strangers). Here neither is hooked, so both work alone and together, in any order. It skips the topic for a Sim out of the
world; `newsstorykeep` gives it back at his next work day.

## Repros

`raidback-force`, `newsstoryagent-force`, `newsstorykeep-force` (off BROKEN, on FIXED, the first promotion as control; raidback also counts
objects, money and police cars), queues `force-<switch>-1223`. `careerback-saveload`: the state of an old save is saved with the
switches off and loaded with them on. Not covered by a repro: the start of a real work day, and choosing the social or the raid itself.
