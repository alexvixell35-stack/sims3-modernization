# 12765. Own children the game never hears about (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-25a). Source `mods/ts3fixes/src/OwnChildren.cs`, check `OwnChildrenChecks.cs`. No tuning file changes, nothing new in a save. A bug of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `ownchildren` | on | 125270-125272: children not announced (off) / announced (on) / errors. Up to 125299 spare |

## What happens

Wishes, lifetime points, the newspaper and others learn of a new child through events. An ordinary birth, "Create Baby With" at the hospital, adoption and the clone send them together with the child. In three other ways nobody is told which child it is:

| Child | Code | What the game sends beside the event without a child (below) |
|---|---|---|
| The alien baby a man keeps (Seasons) | `AlienUtils.MaleHaveBabyHome.GetNewBorns` | `kHadBaby`, later |
| The PlantSim baby from the forbidden fruit (University Life) | `ForbiddenFruitTree.HarvestPlantSim.GetNewBorn` | `kBornFromTheSoil` |
| The teen, young adult or elder from Try for Baby in the time machine (Ambitions) | `TimeMachine.TryForBabyAlarm.AlarmCallback` | nothing |

`Genealogy.AddChild` sends `kChildBornOrAdopted` (and `kGotChildAndAgeTransition`) for each parent, as soon as that parent has a Sim. But here the child has no Sim yet, so the event names no child. The wishes that look at the child (a boy, a girl, a child with this Sim, grandparent, aunt, uncle, a sibling) ignore it. "Have N grandchildren" only counts the family, so it comes true already without the fix. An ordinary birth sends the same event without a child first, and the one with the child afterwards.

## The fix

When the child has its Sim and is in the household, these events are sent with the child, once for each child:

| Event | Alien baby, PlantSim baby | Time machine child | Who listens |
|---|---|---|---|
| `kNewBaby` | once | not sent, it is no baby | 2500 lifetime points for every played parent, birth in the newspaper, birth gossip, the notice that the descendants have changed (Into the Future) |
| `kNewOffspring` | per parent | per parent | wishes: first child, N children, N more children |
| `kParentAdded` | per parent | per parent | the child's side of the same |
| `kChildBornOrAdopted` | once | once | wishes: a boy, a girl, a child with this Sim, grandparent, aunt, uncle, a sibling; the memory "became a grandparent"; the chance of a spring gnome |

- A parent without a Sim in town (most often the alien) gets no event.
- An alien baby that is given away is not announced. It is with the aliens until they fetch it.
- The same for every household, played or not, as with the game's ordinary births. Lifetime points go to played Sims only, by the game's own rule.
- `kHadBaby` stays as it is. So the memories and moodlets of a birth (it's a boy, twins, a sibling is born) are not given twice. The memory of a grandparent comes from `kChildBornOrAdopted` with the child and was missing.
- Each of these births brings one child, so there are no twins here.

**Beside other fixes.** `alienbabyquiet` (docs/12705) carries out the alien birth itself for fathers who are not played. Therefore the alien baby is announced in the game's next step (`AcquirePregnancyStateMachine`) and not in `GetNewBorns`. `machinebaby` (docs/12724) finds the father's time machine too, and that child is announced as well. `fertilitybuff` and `buffstate` end a fertility treatment at these events, as at any birth. The fixes for memories in docs/12754 use other events.

Not covered: children who were born before. Wishes that count the family itself include them anyway. The gossip about the mother (`kNewBabySingle`) and the "child out of wedlock" disgrace of an ordinary birth are not sent, and the midlife crisis (`MidlifeCrisisManager.OnHadChild`) does not hear of the child.

## Test

`ownchildren-force` lets the game's three makers run for a test parent in the played family and another parent from elsewhere, and counts the events that name the child with listeners of its own (the game's own event without a child is not counted). The alien baby comes twice, given away and kept. Afterwards the test family, the gossip about it and its articles for the next newspaper are taken away again.

Simulated: no walk and no birth scene. The windows are shut, so the game takes "no" for the alien baby and hands it to the alien household; for the kept one that household is the played family's during the call. The child of the time machine gets no old clothes. The wishes themselves are not tried, only the events they wait for.

## Result (2027-01-02, run multi-25a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `ownchildren` | An alien baby that is kept, a PlantSim baby and a time machine child: no event names the child, no lifetime points | Each event comes once for each child, and the alien and the PlantSim baby bring their points. An alien baby that is given away is still not announced |

Forced: the game's own methods that make these children were called by the check, without the scenes around them. The check counts the events and the points; that a real wish comes true was not played.
