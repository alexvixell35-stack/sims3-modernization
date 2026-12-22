# 8404. Dream pods (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/DreamPodFixes.cs`, checks in `DreamPodFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `dreamanimstate` | on | 71100 / 71101 / 71102 | a steady dream keeps its animation instead of jumping between two kinds every few minutes |
| `dreamcleanupran` | on | 71103 / 71104 / 71105 | cancelling a second Sleep order does not end the dream that is running |
| `dreamskillneed` | on | 71106 / 71107 / 71108 | the 12 dreams that need a skill are offered only to a Sim who has that skill |
| `podshieldcount` | on | 71109 / 71110 / 71111 | a nap in the pod no longer upsets its shield for the next dreamers |

71112-71129 are spare.

## dreamanimstate

- Cause: RequestSleepAnimation tests "good, and not shown as good yet", else "at least normal, and not shown as normal yet", else "bad": when the right animation is already on, the first test fails and the next one passes.
- When: Every five minutes of a steady good dream the sleeper goes from the good to the normal animation and back, and in a steady normal dream from normal to a nightmare and back. The thought balloon, the moodlet and the reward are right. Each change also starts a new sleep effect over the old one.
- Fix: the kind of the dream is worked out from the score first; when it is the kind that is already shown, nothing is asked for. A change of the dream still changes the animation. A sleep effect that is still on is stopped before the next one starts.

## dreamcleanupran

- Cause: DreamPodSleep.Cleanup finishes the dream and wakes the Sim without asking whether this order ever began.
- When: Queue "Sleep" twice and take the second one back: the notice and the reward of the dream come at once, the dream is over, and the Sim, who lies on in the pod, counts as awake.
- Fix: an order that never began, while the Sim sleeps in the same pod on another one, runs only the end of EA's base class. An order that is cancelled before the first sleep begins still ends as EA wrote it.

## dreamskillneed

- Cause: the reader of EA's dream list takes the pairs "skill, level" only when the list is longer than one pair ("Length > 2"), and each of the 12 dreams has exactly one pair.
- When: Athletic, Bot Building, Charisma, Cooking, Fishing, Advanced Technology, Gardening, Guitar, Handiness, Logic, Painting and Writing dreams each need level 1 in EA's data and are offered to everyone.
- Fix: the requirement is read from EA's own list and put where EA's reader would have put it; EA's own test then uses it. No number is new.

## podshieldcount

- Cause: BedNap takes back a request for the shield that it never made, so the count of requests goes to -1.
- When: From then on the count is one too low until the pod is reset: when a second Sim gets in or out while one dreams, the shield goes and does not come back, and after the last dream it stays up.
- Fix: the count does not go below zero. Whether EA meant a nap to close the shield cannot be told from the code, so a nap still leaves it open.

## Overlap

- fix/dreammap works on the dream list of the Advanced Technology skill, not on the pod.
- simler90's core mod changes none of these methods (docs/data/mod-method-diff.csv).

## Looked at and left alone

- WooHoo in the pod (`WooHoo.cs`, the closed shield, the moodlet): read, clean. The sleep of a `BedNap` and the way in and out: read, only the count above.
- The dream program item (`Sims4DreamPodProgram`): read, clean.
- `mDisallowedOccults` is read from EA's list and never used; no dream has an entry there.
- Two dreamers who share a dream each move the score of both, so it moves twice as fast. This looks intended.
- Other tests of the kind `Length > 2` in the game (25 of them): none reads pairs this way.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
