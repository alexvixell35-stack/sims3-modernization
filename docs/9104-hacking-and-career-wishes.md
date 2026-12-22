# 9104. Hacking by an investigator, and the wishes of three careers (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HackWish.cs`, checks in `HackWishChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

What was read, and the result:

| Part | Result |
|---|---|
| Hack, Identity Theft (`Computer.Hack`) | `hackhours`; pay, chance to be caught and moodlets are as tuned |
| Hacking for a case (`OpportunityHack`) | clean: a cancelled hack does not finish the case step; the Sim cheers anyway (only an animation) |
| Hack Onto Club Listing | clean |
| Blackmail (`TestBlackmail`, `BlackmailSucceeds`, both outcomes) | clean: one try per Sim, 48 hours, chance from Logic and level, 100 to 500 Simoleons, as tuned |
| Lifetime wishes: save 30 Sims, solve 35 cases, level 10 of the ghost hunter, collect 200 spirits | clean: each event is sent once per rescue, case, level and capture, to the Sim who did it |
| All other wishes of the three careers (27 kinds) | every event is sent; `wishperfect` is the only one that is granted for something else |
| Deaths on the way to an emergency | the engine and the waiting driver: `firestray` and `fireboardwait` in docs/9100 |

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `hackhours` | on | 78150 / 78151 / 78152 | a Computer Whiz who is an investigator hacks in EA's hours, like every Computer Whiz |
| `wishperfect` | on | 78153 / 78154 / 78155 | the wish to handle an emergency perfectly needs the best grade |

78156-78164 are spare.

## hackhours

- Cause: the setup of the action asks for the career first and then treats every hack as identity theft, which has no end; it does not look which of the two actions was chosen.
- When: An investigator with the trait Computer Whiz starts Hack at night: the action does not stop at the end of the hacking hours and shows no bar, and the Sim goes on, and is paid, until he is caught or somebody clicks. Investigators with the trait Good are not affected.
- Fix: when the action of the trait was chosen, by a Computer Whiz and in EA's hours (21:00 to 7:00), it gets the end and the bar that EA made for it. Identity Theft and hacking for an adventure or a tomb have no end, as before.

## wishperfect

- Cause: the text of the wish is Earn A Perfect Emergency Score, but the data gives it no test, so it is the same as the plain wish to handle an emergency.
- When: A firefighter with this wish finishes any emergency, with any grade.
- Fix: while a job ends with a grade below A, this one wish is kept instead of granted. The grade is EA's own (from the time it took). The plain wishes and the lifetime wishes are not touched. This makes the wish harder than today; it is what its text asks for.

## Overlap

- `FireNre` (main), `fireresponse1222` (docs/9100) swap `FireFightingJob.OnCompletion` too, and `Wishes86` (main) swaps `ActiveDreamNode.RunFeedbackFunction`; the hooks stack in any order.
- docs/data/mod-method-diff.csv lists none of these methods for simler90's core mod.

## Looked at and left alone

- About twenty wishes of other packs have an event that the code never sends (for example Shoo Stray, Win a Snowball Fight, Order a Juice, Give Fashion Advice). They belong to other areas and are noted for a hunt of their own.
- The computer list of Hack builds two entries for everybody and hides one by its test: harmless.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
