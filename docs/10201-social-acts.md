# 10201. What a social leads to (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SocialActs.cs`, checks in `SocialActsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `sketchbookback` | on | 89030 / 89031 / 89032 | a "Sketch You" that is broken off gives the sketchbook back |
| `fetchjigroom` | on | 89033 / 89034 / 89035 | a game of fetch that finds no room leaves no invisible object behind, and the werewolf versions say why |
| `botfavfood` | on | 89036 / 89037 / 89038 | a Plumbot asked to cook, or cooking by itself, makes the favourite food instead of something random |
| `practiceskill` | on | 89039 / 89040 / 89041 | "Practice Your Skills" takes a random skill and not always the first one |
| `daresims` | on | 89042 / 89043 / 89044 | a dare offers only those for whom the dared social can happen |
| `inviteallguests` | on | 89045 / 89046 / 89047 | "Invite Everyone In" leaves out photographers, imaginary friends and daycare children |
| `darerefuse` | on | 89048 / 89049 / 89050 | refusing to rant about death shows a balloon with a picture |
| `darerant` | off | 89051 / 89052 / 89053 | the dare to rant about death leads to EA's rant with a megaphone |

89054-89059 are spare.

## sketchbookback

- Cause: the step before the social takes the sketchbook out of the inventory and marks it as used by both Sims; only the nude version also sets a clean-up that gives it back.
- When: When the social is cancelled before its first loop, reset, or the other Sim is gone, the step after the social is skipped and the book is lost to the Sim.
- Fix: EA's own clean-up of the nude version is also set for the clothed one. It runs whenever the social is cleaned up, also after a reset, and puts the book back. When the social ends normally, EA's step after it does that and takes the clean-up off again. A sketchbook that is already lost cannot be brought back. The counter shows the sketches that are now covered, not the ones that were broken off.

## fetchjigroom

- Cause: the helper object of the game is made first and removed only when the game cannot be queued, not when it finds no place.
- When: Each try indoors or on a small lot leaves one invisible object. The two werewolf versions do nothing at all, although their notice is in the game.
- Fix: an object that found no place is removed. The werewolf versions show EA's own notice for it, which the game already uses later in the same activity. Objects left behind in old saves are not searched for.

## botfavfood

- Cause: EA hands the fridge the translated name of the recipe; the fridge looks for the key, finds nothing and takes a random recipe.
- When: In English 42 of the 53 favourite foods never match, in other languages nearly none does. Without a favourite food the call stops with an error.
- Fix: the fridge gets the key. It is used only when the cook knows the recipe; else EA's choice stays. When this kitchen cannot make the dish (no stove or grill for it), the cook makes any dish, as in EA's game. A Sim without a favourite food gets EA's free choice instead of an error. This covers "Ask to Cook Meal" and the Plumbot that cooks by itself for a hungry member of the household, with the priority EA gives them (`botownchoice`, docs/11400, gives the second one the rank of the bot's own choice, in any order of the hooks). When several are hungry, the dish is that of the last one who is here, awake and able to eat it; only without such a Sim that of the last one in the list, as EA has it.

## practiceskill

- Cause: the first skill in the order of learning for which there is something to do is taken, also when it is finished.
- When: A teen told to practice does the same thing every time.
- Fix: the same skills are asked in random order with EA's own shuffle, finished ones last. EA's test of what there is to do is unchanged.

## daresims

- Cause: the list of Sims for a dare takes everybody on the lot and never asks whether the dared social is possible with him.
- When: A Sim can be picked with whom the dared social is not possible; it then fails without a word.
- Animals never were on the list: `Lot.GetSims` returns people only (an earlier version of this page said otherwise).
- Fix: the test of the dared social is asked for each Sim, and only those who pass are offered. When nobody passes, everybody stays on the list as before, so a dare never loses its choice. The keg stand has no social and keeps everybody.

## inviteallguests

- Cause: "Ask Everyone to Leave" passes over photographers, imaginary friends and daycare children; "Invite Everyone In" does not.
- When: The paparazzi outside are asked in with the guests. Animals are not: `Lot.GetSims` returns people only (an earlier version of this page said otherwise).
- Fix: those three groups are passed over. When none of them is there, EA's own code runs.

## darerefuse

- Cause: the callback for a refused dare has no case for this one, so the balloon gets an empty picture name.
- When: The other ten dares show what was refused.
- Fix: the same notice, and the picture EA uses for a rant about death.

## darerant

- Cause: the callback for an accepted dare to rant about death is empty; the other ten dares lead to something.
- When: The Sim accepts and does nothing.
- Fix: OFF by default. When the player ordered the dare and the dared Sim is a grown-up with a megaphone in the inventory or on the lot, EA's "Rant About Death" is queued next. EA offers this topic to no teen, so a teen still does nothing. Without a megaphone nothing happens, because EA has no text for that case. A dare a Sim makes by himself never leads to it.

## Overlap

- "Trade Kitchen Secrets" and "Ask for Recipe" teaching recipes the other Sim does not know: already built as `recipeteach` and `recipeteachhh` (#1114, docs/2039, off by default), with exactly this rule. Not built again.
- `fix/talkorders1222` (docs/10000) hooks other methods. No merge order is needed.
- The horse version of the left-behind object is `horsedigjig` (#1621).
- simler90's core mod does not change any of these methods.

## Looked at and left alone

- "Invite In" with a university mascot who is not on his first visit might throw; not traced to a real case.
- About 30 other activities place a helper object like this one. They were listed, not all read.
- The pickers of the phone and of parties have their own rules and were not part of this.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
