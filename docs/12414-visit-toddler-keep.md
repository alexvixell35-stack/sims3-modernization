# 12414. A visiting toddler vanishes when the hosts go out (2026-12-25, decompiled + IL, built, NOT RUN)

`visittoddlerkeep`, default ON (EA bug). No tuning value changes. Code and check `VisitToddlerKeep.cs`, counters 120001-120005.

## EA

- When the last teen or adult of a family nobody plays leaves home, `CaregiverRoutingMonitor.AlarmCallbackInternal` starts `DematerializeChildren`: babies and toddlers on the lot are replaced by a stand-in (`ChildPlaceholder`) until one of their family is on that lot again.
- The method takes every Sim of that age on the lot. It never asks for the household; the count that leads there (`CountBabiesToddlersAndCaregivers`) does.
- So a visiting toddler is put away beside his own parent. If the parent stays, the stand-in's alarm (every 5 minutes) brings him back; if not, he is away until a teen or older of his family is on that lot, his family is switched to, or it moves.

## Now

- A child of another household stays while a teen or older of his own household is on the lot. That is the question EA's stand-in asks before it brings a child back.
- The hosts' own children and a guest without family there are put away as before.
- Without a guest who stays EA's method runs untouched. With one, the others go through EA's `CreatePlaceholder` and `RunDematerialize`: the same stand-in, one EA task per child instead of one after the other. The hook never waits, so none of its frames can be saved.
- (1 Jan 2027, proven in game, run multi-02a) The family's own child stays away while only a Plumbot without the Nanny chip is at home. EA's count leaves such a Plumbot out, its stand-in did not: the child came back after 5 minutes and was put away again. A teen, an adult or a Plumbot with the chip brings him back as before. Homes only, never the played family; a child who has grown past toddler comes back under EA's rule. A family of nothing but such Plumbots has its child away until then. Counter 120005.
- A guest who is being carried by his parent stays in the parent's arms: EA's end of the interaction and reset doesn't reach him.

## Other code on this class

- simler90's core changes `CountBabiesToddlersAndCaregivers` only (docs/data/mod-method-diff.csv). It decides whether the step runs, not whom it takes.
- #1526 (`StartMonitoring`) and #1527 (`CountBabiesToddlersAndCaregivers`): other methods, same reason. `placeholderunseen` hooks the way back (`CheckForCaregiver`); the Plumbot rule sits in the same hook, before it, and needs only `visittoddlerkeep`.

## Not fixed: children who are away already

A save can hold a stand-in on a neighbour's lot. A load alone doesn't bring the child back: the alarm is saved and goes on asking for his family on that lot. This switch only prevents new cases.

## Proof

Queue `visittoddler-1225`, repro `visittoddlerkeep-force`, simulated, one command: an empty lot is lent to a test family, EA's own method runs on test Sims, everything is removed in the same call. Op `bot` (1 Jan 2027, proven in game, run multi-02a): the same lent home with a toddler and a Plumbot; the stand-in's own question is run with the Plumbot alone, then with the mother there as control.
