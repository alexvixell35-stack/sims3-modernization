# 12564. A guest can compliment the host's garden (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/VisitMourn.cs`, check in `VisitMournChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`VisitSituation`, `SocialTest`, `ActiveTopic`); simler90's core has the same test. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `gardenpraise` | on | 120553 / 120554 / 120555 | a guest who arrives outdoors can compliment the garden of a host who lives there |

## Cause

- When a visit begins and the guest stands outdoors, EA gives him the topic "Compliment Garden" with the guest himself as its parameter.
- `SocialTest.TestComplimentGarden` allows the social only when the target lives in the home of the parameter's Sim, so in the guest's own home. A host lives somewhere else, so the answer is always no.
- EA never looks whether there is a garden.

## Fix

One hook on `SocialTest.TestComplimentGarden`. EA's test runs first, and its yes stays a yes. After a no the answer is yes when all of this holds:

- the topic names the guest himself, as EA's visit sets it
- the target lives on the lot where the guest is
- a living plant stands on that lot

It holds for every Sim, on player orders and on autonomy. EA's other conditions of the social (relationship, mood, the topic's life time) are not touched.

## Not covered

- A guest who comes in at the door gets no topic, as in EA's game.
- A plant indoors on that lot counts as garden too.

## Test

Repro `gardenpraise-force` (Baseline-BP-Spring). The test gives: a townsperson placed outdoors on the played home, the topic (EA's own line for such a guest), and a tomato plant if no living plant is there. EA's test is then called with the townsperson as guest and the selected Sim as host. The social itself and its menu entry are not played.

- off: can praise False: `verdict: BROKEN`
- on: can praise True: `verdict: FIXED`
- control in both arms, on a home without a plant: can praise False: `verdict: OK`

`op undo` puts the townsperson back and removes the planted plant.
