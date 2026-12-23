# 12226. More skill challenges whose promised benefit never arrives (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ChallengeRewards2.cs`, checks in `ChallengeRewards2Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Second part of docs/12160. The number of a benefit has to come from EA's own text or EA's data for this very benefit; then the switch is on by default. Where EA gives none, the switch is OFF and the table says what was chosen. EA's own counters decide whether a challenge is complete, so one that is complete in a save counts at once.

| Benefit | Default | What it needs | Where it comes from |
|---|---|---|---|
| Professional Greeter | on | the moodlet | EA's text: "will receive the 'Excited' buff every time they meet a new Sim via Sim Finder". Strength and length are EA's values of that moodlet |
| Firefly Collector, completing it | on | how many kinds | EA's text: "Catch all the different fireflies". The shipped insect data has 8 kinds, EA's code asks for 10. Counted live from the data |
| Feline Fisher | OFF | how much rarer fish gain | text: "the chance of catching rarer fish is increased", no number. OUR CHOICE: EA's `kAddedBeetleWeightCreepyCrawling`, shipped 10 for rare and 5 for the rarest, which is made for beetles (Creeping And Crawling) |
| Firefly Collector, the benefit | OFF | how much easier | text: "a much easier time collecting more fireflies and other insects", no number. OUR CHOICE: EA's rule for the Beetle Collector, who never fails |
| Frequent Flyer | OFF | what happens instead of the refusal | text: "they'll never refuse a jump". No number is needed, but OUR CHOICE is that the refusal becomes EA's next result, the jump that knocks the bar down |

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `progreeter` | on | 114300 / 114301 / 114302 | Professional Greeter: the Excited moodlet for every new Sim met with the Sim Finder app |
| `fireflyall` | on | 114303 / 114304 / 114305 | Firefly Collector: complete with all kinds of fireflies the game has |
| `felinefisher` | off | 114306 / 114307 / 114308 | Feline Fisher: rare fish weigh more in the choice of what the cat catches |
| `fireflycatch` | off | 114309 / 114310 / 114311 | Firefly Collector: catching an insect never fails |
| `neverrefuse` | off | 114312 / 114313 / 114314 | Frequent Flyer: the horse refuses no jump |

114315-114349 are spare.

## progreeter

- Cause: no code asks for the finished challenge, so the promised moodlet never comes.
- When: A Sim completes Professional Greeter and meets another new Sim with the Sim Finder app.
- Fix: a Sim who had the challenge complete before the meeting gets EA's Excited moodlet after it. The meeting that completes the challenge gives none yet. The moodlet's origin line is EA's "from a phone call", the one EA uses with Excited for phone actions; there is none for the app.

## fireflyall

- Cause: the test asks for 10 kinds, but the game's insect data has only 8 kinds of fireflies, so the challenge can never be completed.
- When: A Sim catches all kinds of fireflies; the challenge in the collecting journal stays open.
- Fix: the challenge is complete when every kind of firefly in the game's data is in the collection. EA's own count of 10 still counts too. The notice comes with the next thing the Sim collects.

## felinefisher

- Cause: no code asks for the finished challenge, so rare fish are as rare as before.
- When: A cat completes Feline Fisher and goes on fishing.
- Fix: after EA's choice of the fish a second one replaces it by a rare fish, with exactly the chance that comes out as if the number had been added to the weight of each rare fish, the way EA does it for beetles. At level 10 with all packs, rare fish go from about 22 to about 39 percent. Whether the cat catches anything at all stays EA's roll. No shipped fish is of the class above Rare, so the 5 has no effect.

## fireflycatch

- Cause: no code asks for the finished challenge, so insects are caught no more easily than before.
- When: A Sim with all kinds of fireflies goes on catching insects.
- Fix: EA's roll is "Beetle Collector, or an opportunity, or the chance". For the one question that is this roll, a Firefly Collector counts like a Beetle Collector. The journal and the test for new challenges, which ask the same method, get EA's answer. Needs `fireflyall`, because without it nobody completes the challenge.

## neverrefuse

- Cause: no code asks for the finished challenge, so the horse goes on refusing jumps.
- When: A horse completes Frequent Flyer and is ridden over a jump.
- Fix: EA compares its roll with the chance of a perfect jump plus the chance of a poor one; the rest is the refusal (inferred: that result sends no event for a jumped object and counts as a failure; the animation was not looked at). For a horse with the challenge complete, the jump hands out a copy of EA's numbers in which the poor jump takes that rest. Perfect jumps stay as frequent as they were, and the jump action itself is not touched or copied. Side effect, and a reason for OFF: at the fire jumps a poor jump sets the rider on fire, and those jumps were refused often (at level 10 EA's chances for one of them are 30 percent perfect and 5 percent poor).

Where it hooks: the getter `JumpTuning` of the eight kinds of jump. Seven of the eight bodies only return a static field, and `Patch`
refused those until 2026-12-23, because the game puts such a body into its callers (docs/293). Until then the switch worked only for the
two jumps with a high and a low state (oxer and triple bar). The game does not do that for a virtual method reached by `callvirt` (docs/293
section 2), and all 22 calls of this getter in EA's assemblies are `callvirt` on the abstract property. So `Patch` now lets this one getter
through (`Fixes.CallvirtOnly`); nothing changes for any other hook. The method that does the jump, `DoJump.Run`, is no better place: it
yields between its reads, and the numbers are one static object for all horses, so changing them for one horse would change them for the
others too. That the seven hooks go in and are called is taken from the code, not yet seen in a load.

## Overlap

- `lifeoppnotice` (#1176) hooks `AddSimsMetViaSimFinderApp` as well; both call on to the original, the order does not matter.
- simler90's core mod changes `IsGlowBugCollector` (complete with 8 kinds) and both insect catches (25 percent more chance for a Firefly Collector). `fireflyall` asks the installed body first and adds only what is missing, so on his core it changes nothing. `fireflycatch` installs only when EA's body of `IsGlowBugCollector` is there (checked by its IL hash), else it stays out and says so in the log.
- simler90's core mod changes none of the other methods hooked here.
- docs/12160 (branch fix/challengerewards1222) has the first four challenges and shares no method with this one.

## Looked at and left alone

- Matchmaker (the Transmorgrifier offers a best friend forever): the app has nine fixed entries and the game no such relationship flag. It would need a new entry of our own.
- Vine Vizard (own grapevines yield more): no number in text or tuning, and no challenge in Gardening gives a higher yield.
- Blog Baron (more donations from followers): no number for it in text or tuning.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
