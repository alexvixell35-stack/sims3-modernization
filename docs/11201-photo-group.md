# 11201. The family photo (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PhotoGroup.cs`, checks in `PhotoGroupChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Shipped values [verified, tuning XML]:

- `kTimeOutInMinutes` 120 for the booths and for the buildings: "The maximum amount of time, in sim minutes, to spend in the photo booth before leaving".
- The photo itself is tuned for the ages B,P,C,T,Y,A,E: humans only.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `photogroup` | on | 99020 / 99021 / 99022 | when a Sim drops out of a group photo, it is taken with those who are there |
| `photopets` | on | 99023 / 99024 / 99025 | pets are not offered for a group photo |

99026-99029 are spare.

## photogroup

- Cause: EA asks "are all here?" only at the moment a Sim arrives. A Sim who cancels or cannot get there is taken off the list, but nobody asks again.
- When: A family of five goes to city hall for the greeting card. One is stopped on the way. The others stand inside for two hours, come out, and there is no photo.
- Fix: the Sims who wait inside look at the list again each time EA lets them look for the photo.

  - Whoever no longer has the order is left out: he cancelled, was refused, was reset. A baby or toddler stays on the list while the Sim who carries him does.
  - As soon as all who still come are inside, EA's own photo is taken.
  - When EA's time limit is up and somebody is still on his way, the photo is taken with those inside. The late one finds it done and goes on. No order is cancelled.

## photopets

- Cause: the list of Sims for the photo asks only whether they know each other, so dogs, cats and horses are on it. The photo itself is tuned for humans, so a pet never comes.
- When: The player picks the whole family with the dog. The family waits two hours for the dog.
- Fix: EA's list keeps its own rule, and leaves out Sims who are not human. The menu greys out with EA's text "need Sims on the lot" when only pets are there.

## Overlap

- `photosession` (released, docs/508) keeps the list of expected Sims right and frees a booth that stays "in use". It acts when a Sim leaves or arrives; the Sims already inside did not look again. This fix adds that. It works without it too.
- docs/data/mod-method-diff.csv: simler90's core mod changes none of these methods. Its players see the same.

## Looked at and left alone

- Who is missing: EA has texts only for small children ("because they're being held by a Sim that has not selected to be in the photo", "because not enough older Sims were selected"). None fits a Sim who dropped out, so there is no message.
- A card that does not fit into the inventory: a Sim's inventory has no limit (`mMaxInventoryCapacity` 0), so it cannot happen.
- A Sim reset while the picture is taken: `photosession` already ends that session.
- The same shape, "count is equal" asked only on arrival, is in the trick-or-treat group: `treatgroup` (branch `fix/fallouting1222`). Gift piles and hopscotch have their own way out.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
