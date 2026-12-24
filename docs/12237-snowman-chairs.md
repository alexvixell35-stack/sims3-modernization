# 12237. Snowmen built by two, and chairs at three parties (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Snowman2.cs`, checks in `Snowman2Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `snowtogether` | on | 114830 / 114831 / 114832 | an invited Sim who reaches the snowman first waits for the one who asked |
| `snowhelper` | on | 114833 / 114834 / 114835 | both builders of a snowman are recorded and know its kind |
| `partychairs` | on | 114836 / 114837 / 114838 | chairs on the lot give the bonus at a tailgate, victory party or masquerade ball |

114839-114859 are spare.

**Where the numbers come from.** The fixes add none of their own. The waiting limit is EA's general limit for a Sim who waits for the partner of a linked action, `InteractionInstance.kNumMinToWaitOnSyncStart`, shipped 45 sim minutes (30 in the code). EA has no limit written for snowmen; that this general one is the fitting one is our choice. The bonus is `kObjectsOnLotBonus` of each party, shipped 10.

## snowtogether

- `Snowman.PushMakeSnowmanOnSims` makes a snowman that cannot be seen yet and gives an order to the asker (builder) and to the friend (helper, fixed beforehand). In `MakeSnowman.LoopCallback` a helper who is alone at the snowman takes that as "my partner has left". After his first minute he stops and orders himself to go on alone; `Cleanup` then removes the snowman, because nobody has begun it and nobody is at it. The order just given and the asker's walk lose their goal. No snowman, no message.
- Fix: the helper waits while the asker is on the way: his order runs without a reason to stop, or it is the next one in his queue. Checked again every sim minute, so when the asker gives up, is cancelled or gets something else in front, EA's ending comes at the next check. After EA's 45 minutes it comes too.
- `Cleanup`: a helper who leaves (a player's order, a need, the end of the wait) no longer removes the snowman under the asker who is walking to it. The asker's own cleanup still removes it when he gives up.
- Left as EA has it: the asker begins, stops before the first ball is done, and the helper's order to go on is lost with the snowman. That is EA's ending for an asker who stops.
- Not handled: a third Sim who joins during the wait counts as "somebody is there" in EA's test, so if the asker then gives up, both helpers wait until a need or an order ends it. EA has the same gap in its first minute.
- The "fixed" counter goes up once per sim minute of waiting and once per snowman kept, not once per snowman.

## snowhelper

- The helper's id is written only when his own callback sees the finished snowman. But the builder's callback first gives everybody the reason to stop, then plays the last animation, and only that animation finishes the snowman. `DoLoop` looks at the reason to stop before each callback, so the helper's line is not reached.
- EA uses the id in three places: a builder does not wreck his own snowman on his own (except with the Insane trait), a builder who sees it wrecked gets angry and loses 10 points of liking for the culprit (shipped), and Sims who dislike a builder go for his snowman more often (the helper counts there only when the builder no longer exists).
- Fix: `SendBuildEvents` runs once, right after EA has recorded the builder, and goes through everybody else at the snowman for the wish "build a snowman with". The same Sim is written into EA's own field there.
- The kind: each builder learns the kind of the snowman after his last animation, if the snowman is finished by then. Whether the helper's animation is shorter than the builder's was not measured [open]. When the snowman becomes finished, the recorded helper is now given the kind with EA's own method; doing it twice changes nothing.
- **Saved?** Yes: `mMakerSimID` and `mHelperSimID` are ordinary fields of the snowman without a "do not save" mark, so EA's save keeps them [inferred from the field, not tested with a save]. Nothing new is written into a save. A snowman from an older save has the builder and 0 as its helper; nobody can tell who helped, so it stays as it is until it melts.

## partychairs

- `TailgatingParty`, `VictoryParty` and `MasqueradeBall` count the objects on the lot whose instance name EQUALS an entry of `kObjectsNeededForParty` (shipped in all three: `chair`) and give the bonus when the count equals the number of entries.
- All 10732 object entries in the shipped packages (base game, expansions and stuff packs; store objects not included) were searched: none is named exactly `chair`. So the bonus never comes.
- **Why on by default.** EA's own data say what was meant: the shipped comment is "Instance Names (comma separated) of the items needed to be on lot to increase party score for this type of party", the only entry is `chair`, and EA names its chairs `chairDining...`, `chairLiving...`, `chairLounge...`, `chairSectional...`, `chairRocking...`, among them `chairDiningUnivTailgate` (University Life).
- Fix: the entry is read as the beginning of the instance name, upper and lower case alike, and one object per entry is enough. That is our reading of "needed to be on lot". High chairs, potty chairs and tattoo chairs do not begin with `chair` and do not count; sofas, benches and bar stools do not either. The bonus is given once, not per chair. If EA's own count fits, nothing is added.
- The parties of townies are subclasses and get it too. It is worth 10 points; the verdict limits are 65, 90, 120 and 150.

## Not built

Party Drink: the text promises more fun, but neither text nor tuning gives a number, so nothing was built.

## Repros

`<switch>-force`, queues `force-<switch>-1223`, agent steps `<switch>_force` (`ForceSnowman2Handlers.cs`). Off must read `verdict: BROKEN`, on
`verdict: FIXED`, errors 0. Seasons is needed for the first two.

The first run (2026-12-23) gave no verdict for the snow repros, and it says nothing about the fixes. Both steps chose the place badly: beside a
resident who may stand indoors, where there is no room or no snow, and on a lot where the asker was not greeted. The save is in spring, and EA has a check for
enough snow on the ground (the level that the snowman's tuning asks for was not read). Now the snowman stands in the open, both Sims are greeted on its lot, and `snowtogether-force` makes
winter with deep snow through EA's own season manager (`test_env`) and goes back to spring and no snow at the end. `snowhelper-force` needs no
snow: it calls the last step of the building directly. If the order is still refused, the error names EA's reason; that is no verdict.
Which of the reasons stopped the first run was not logged [inferred from the code].

Run r34-big01 (2026-12-24), switch off: the invited Sim gave up while the other one was on the way (the bug), but the snowman was still found in the same moment in
which EA's cleanup had removed it. The leaving is a step of its own now and is read a second later (likely cause: the game takes a destroyed object away at the end of the turn).

They do not cover a whole walk with snow on the ground, the wrecking of a
snowman, or a save and load.
