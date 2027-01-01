# 12232. Prom, kissing booth, bachelor party, celebrity invitation (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/EventRest.cs`, checks in `EventRestChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**The hook of the scoring function (12-23, `boothflirty`).** Installed from `Fixes.Apply`, always, with the switch read per call. Before that it was installed at app startup and refused in game ("already compiled"), because EA builds its delegates for the scoring functions at app startup [the refusal is verified, the reason inferred]. So this part did nothing. `Check run` now says UNEXPECTED when this hook is missing. Not run in game since.

Switches 3 and 4 share one hook of our own, `BachelorParty.CleanUp`.

What goes into the save:

- `bachelorretry` sets EA's saved flag `HadBachelorParty` back to "no". Nothing new is stored. Without the mod the Sim simply can plan the party.
- `celebinvitelost` notes the invitation as an alarm that calls EA's own daily party roll. No type of ours is saved. Without the mod the alarm runs once, asks for one more roll of that day's party and is gone. Its running time of 28 days is a number of our own: EA has none for this. An invitation is normally used within days, and the note is written again at a daily roll that finds it missing.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `promdateage` | on | 114650 / 114651 / 114652 | a prom date is no date while one of the two is a teen and the other is not |
| `boothflirty` | on | 114653 / 114654 / 114655 | a flirting, attractive Sim draws with the larger of the two values |
| `bachelorleft` | on | 114656 / 114657 / 114658 | a bachelor party that is cut short takes costume and party mood off its guests |
| `bachelorretry` | on | 114659 / 114660 / 114661 | a bachelor party cancelled before it began can be planned again |
| `celebinvitelost` | on | 114662 / 114663 / 114664 | the invitation to a celebrity's party waits until such a party exists, also over a load |

114665-114699 are spare.

## promdateage

- Cause: the prom remembers its couples and looks only whether the date is still alive, not whether he is still a teen. First kiss and going steady then take him without a look at the age.
- When: One of a prom couple has a birthday in the days between the question and the prom.
- Fix: `PromSituation.GetPromDate` answers "no date" while one of the two is a teen and the other is not. Every path of the prom asks there: first kiss, going steady, the prom picture, the visit before the prom, and whether somebody can still be asked. The teen counts as without a date and can find a new one. The only other romance of the prom picks among the Sims present with EA's `CanHaveRomanceWith`, which keeps teens and adults apart already. Two who both grew up stay a pair.

## boothflirty

- Cause: the value for an attractive Sim (1.3) is written over the value for a flirting one (4) instead of only when it is larger.
- When: A vampire or a Sim with Great Kisser, Hopeless Romantic or Attractive runs the booth and uses "Be Flirty": it changes nothing, and a plain Sim who flirts draws three times better.
- Fix: when both apply, the larger of EA's two shipped values counts (4), never the product. Each value alone stays as it is.

## bachelorleft

- Cause: the end of the party cleans up the host and his housemates only. A guest is cleaned up on his way home, and when the party is cut short nobody is sent home.
- When: Guests are there and the household is switched, the host moves out or is deleted.
- Fix: before EA's clean-up, guests who are still on the list and have the party's topic get EA's own step for leaving guests: topic and romance bonus off, everyday clothes on, costume removed. At a normal end the list is empty and nothing is added.

## bachelorretry

- Cause: the party is marked as used up when it is planned on the phone, and only a new partner takes the mark away.
- When: The party is planned, and the household is switched or moves before it begins. The phone does not offer the party again for this engagement.
- Fix: when the party ends before it has begun, EA's mark is taken off again. A party that began stays used up, also when nobody came: that is how EA has it.

## celebinvitelost

- Cause: the request is a single value that belongs to the next party. The end of any other NPC party sets it to 0, the daily roll sets it to 0 before it has found a host, and it is not saved.
- When: A great party with a celebrity among the guests earns the invitation, and then another NPC party ends in the same night, no host fits the next day, or the game is saved and loaded.
- Fix: the end of another party leaves the request alone, and a daily roll that finds no host puts it back. It is cleared once a party exists. It is also noted in the save and read back at a load; without a note, a request left over from the save played before is dropped. A request made at home waits in the home world while the household is away.
- Repaired: the note was not found while another fix hooks EA's daily roll (`holidayparty` does), because a hooked method answers to the class of its hook. The note was saved, but at the load the invitation was dropped as if there were none, and every daily roll and party end added one more note. The note is now known by the method itself, and surplus notes are removed (1 Jan 2027, proven in game, run multi-09b and multi-10a).
- Check: `CelebinvitelostCheck hooked` notes an invitation, lets the daily roll answer to another class, starts a new session and looks for the invitation again. `celebinvitelost-saveload` does it with a real save and load; it shows the hooked case only in a build that holds a fix hooking the roll, and says which class the roll answers to. With this branch alone it proves only the way without a hook, which the code before the repair passes too. The cause was traced in code; it is not confirmed that the build of the failed run held such a hook.
- After the test: `celebinvitelost_force undo` and `CelebinvitelostCheck clean` put the party, the request and the note back, before or after the load (1 Jan 2027, proven in game, run multi-09b and multi-10a).

## Overlap

- simler90's core mod replaces none of the methods swapped here. It changes `PromSituation.HasNoDateOrDateIsNotPartner`, which asks `GetPromDate` and so gets the corrected answer.
- `partybuffstay` (branch `fix/dateparty1223`) deals with the moodlets of a party that is cut short. No hook is shared: this branch hooks `BachelorParty.CleanUp` and `NpcParty.CleanUp`, that one hooks `HostedSituation.CleanUp`, which EA runs as the last step of both.
- `ghostalive` hooks `PromSituation.GetPromDate` too (ghosts as dates), and `npcpartystatic` (#1389) and `kegleftover` (#1296) hook `NpcParty.CleanUp`. Each calls the body it found, so they chain in any order. `npcpartystatic` keeps the request only when the party that ends is not the linked one.
- `promsteal` (#1301) hooks another step of the same prom event. `hostleftscore` (#1298) sends guests home when all hosts leave; then this branch finds none left.

## Looked at and left alone

- Flirty and Hopeless Romantic Sims lose their trait's romance bonus after a bachelor party. `traitsocialeff` (#1086) hooks `SocialComponent.RemoveIncreasedEffectiveness`, which the party calls, so it covers this already.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
