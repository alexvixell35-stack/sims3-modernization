# 12547. Insult texts go to friends, and a phone comes out for nobody (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/InsultText.cs`, checks in `InsultTextChecks.cs`.
Code claims are [verified, decompiled] (`Phone.SendTextBase.GetDialBehavior`, `Phone.SendInsultText`, `Phone.Call.CallDefinition.Test`, `GetAllValidCallees`, `GetAllValidTextees`). Mutation run: skipped (small fix).

| Switch | Default | Counters | What it does |
|---|---|---|---|
| `insulttextfoe` | on | would 120526, fixed 120527, errors 120528 | on his own a Sim sends an insult text only to somebody he dislikes |
| `phonenodial` | on | would 120529, fixed 120530, errors 120531 | on his own a Sim takes the phone out only when there is somebody to call or text |

## Cause

- Every text chooses its receiver with the friendly chat's lower limit, `kLTRThresholdForChatMin` (liking -25). `SendInsultText` overrides nothing, so the insult text uses it too. A Sim on his own insults a random friend, partner or relative (liking -5 each time) without looking at mood or trait, and an enemy below -25 is never chosen. Senders with the Party Animal trait are the exception: for them EA has no limit.
- The test for a call or text on his own is content with any Sim who can be called. The list of receivers then also asks for the liking limit and leaves the played household out. A Sim who knows only enemies, or only the played household, takes the phone out and puts it away.

That friends get insults without a reason and enemies never do is certain. That EA meant it otherwise is likely, not certain: nothing in the code says so.

## Fix

- `insulttextfoe`: on his own a Sim insults only Sims with a liking below 0, without a lower limit. With nobody like that, the test says no. EA's list lets housemates and Sims on the same lot through for texts while EA's test refuses them; for this one case the list now follows the test.
- `phonenodial`: the test asks what the list asks: liking limit, Party Animal, no played household, and EA's own `SimCanTextWithActor` (no children; the secret admirer text wants a possible romance). For calls EA's Blizzard exception counts as well. It covers the chat call and the chat, insult and secret admirer texts.
- With `insulttextfoe` on, the test of the insult text follows that switch, also with `phonenodial` off.
- Hooks: `Phone.TestPerPhone` and the override in `PhoneCell`, the first step of EA's test (the test itself sits in a generic class, which we do not swap), and `GetAllValidTextees`, on top of `phonelistfast` (docs/3608).
- The liking limits are EA's; no tuning is changed.

## The player

An order keeps its test. The window for the insult text loses the lower limit, so it now offers enemies below -25 too; nobody is taken off it. Chat texts and calls are EA's.

## Not covered

- `CallChatForeign` (its own list of foreign Sims), and calls that come with a fixed receiver.
- Texts from the relationship panel, which set the receiver themselves.
- Whether the other Sim is asleep or at work: EA does not ask for calls on his own.

## Test

Repros `insulttextfoe-force` and `phonenodial-force`, queue `tools/harness/queues/force-insulttext-1227.json` (Baseline-BP-Spring). A townsperson with a phone gets a table of relationships made for one command: a friend at +60, an enemy at -60, a Sim of the played household. EA's test and EA's choice of the receiver run; the text itself never does. The game's own table is set aside and put back in the same command.

- `insulttextfoe` off: the insult goes to the friend: `verdict: BROKEN`. On: to the enemy, and with only a friend known the test says no: `verdict: FIXED`.
- `phonenodial` off: with only the enemy, or only the played household, the test passes and nobody is dialled: `verdict: BROKEN`. On: the test says no, and with a friend known it passes: `verdict: FIXED`.
- In both arms a chat text goes to the friend, and the player's order passes the test.
