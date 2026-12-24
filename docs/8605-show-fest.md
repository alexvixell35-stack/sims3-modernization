# 8605. SimFests, NPC performers, the proprietor's juice and group tickets (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ShowFest.cs`, checks in `ShowFestChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `proprietorjuice` | on | 73150 / 73151 / 73152 | juice from the proprietor fulfils its wishes, and tipping protects from a bad glass |
| `grouptickets` | on | 73153 / 73154 / 73155 | everybody in a group pays the ticket price that is their own |
| `simfestcrowd` | on | 73156 / 73157 / 73158 | a SimFest gets an audience of the tuned size |
| `performerjobs` | on | 73159 / 73160 / 73161 | townies do not lose their job when an NPC performer is needed |

73162-73179 are spare.

## proprietorjuice

- Cause: drinks from the proprietor are now handed over by an action of the bar; what EA's own older action did after the glass was handed over was not taken along, and that action is never started any more.
- When: The wishes "Order a Juice", "Order Juice $n Times" and "Order a Juice for $Sim" exist and can never come true: nothing sends their events. The hint that tipping helps is never shown. A bad glass, over after one sip, comes to guests who tip as well, and the moodlet "Tastes Like Death" is never given.
- Fix: after the glass is handed over the guest gets what EA's older action gave: the event for the wish (for a drink bought for somebody else, the buyer gets it), the hint about tipping once, and a bad glass only for a guest of the played household who has had one and has not tipped since, with its moodlet. The chance for a bad glass stays EA's. That every glass gives "Juiced" stays as it is now.

## grouptickets

- Cause: the price of a group is the price of its leader times the number of household members in it.
- When: A leader with "Complimentary Entertainment" takes the whole family in for nothing; when somebody else leads, the member with free entry pays.
- Fix: the first question for the price of the leader is answered with the sum of the members' own prices, the others with 0, so EA's sum is right. It holds for the menu, the test and the payment. Roommates who are left out of the payment stay left out.

## simfestcrowd

- Cause: the number of guests to call is the wanted size less everybody on the lot, the host included; and while a SimFest is set up the performers are taken off a second time.
- When: The tuned audience of a SimFest is 2 to 8 Sims. With the host and two performers on the lot, 3 guests are called for a wanted 8, and nobody for a wanted 5. Later EA asks for at least one guest, and the host counts as that guest.
- Fix: the host is not counted as a guest, and performers who are on the lot are taken off only once.

## performerjobs

- Cause: the NPC performer for a SimFest or for the show of the day is a townie picked at random, who takes the new career whatever job he had; townies who are performers already are not looked at first.
- When: Every day without a fitting resident one more townie changes to a show career, and every SimFest takes two: coworkers and bosses of the player's Sims leave their jobs one after the other.
- Fix: EA's random draw is made among townies who already perform (for a SimFest: who may perform at this venue, have not done so today and are not there yet), if there are none among townies without a job, and only then among all.

## Overlap

- docs/data/mod-method-diff.csv: simler90's core mod changes `ShowStage.CreateAnNPCPerformer`, `ShowStage.ValidPerformer`, `NPCShowManager.GetRandomNPC` and `CreateNPCShow`. `performerjobs` only narrows the answers of the two test methods while such a draw runs and calls the original of each, so the mod's own rules stay in force and the two stack. No code of it was used.
- `npcshowstuck` and `npcshowautonomy` deal with the show after the performer was found.

## Looked at and left alone

- Leaving a movie early still gives the full moodlet: the code gives it outside the test for a finished show, but nothing says that EA did not want it. Left alone.
- About 20 more wish triggers have no sender in the game code (graffiti, water balloon and snowball fights won, fairy gifts and others). `wishdeadtriggers` (#1462) covers three; whether the wish trees still offer the others was not checked. Follow-up.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

A repro that needs a show stage and finds none gets it from its agent step: made by its key
(the buy catalogue does not list it), on the home lot, else on the first lot with room; undo removes it.

`proprietorjuice` has none (exempt in fix-repro-check): it needs a venue with a proprietor on duty who serves drinks; the counters show in normal play at every glass a proprietor hands over.

`performerjobs-force`, game run of 2026-12-24: 25 calls, no townie lost a job, so no verdict. EA has the bug [verified, decompiled]:
`ShowStage.CreateAnNPCPerformer` picks among all townies whom `ValidPerformer` lets through (adult human without a role, the job is not asked)
and `CareerManager.AcquireOccupation` ends the old job of the one it picked without a question. Likely cause: few townies of the test save had a job, and the
random picks missed them. The test now gives jobs until a quarter has one and makes up to 40 picks (both our numbers); the jobs are taken back.

`performerjobs-force`, second game run of 2026-12-24 (40 picks, 8 of 29 townies in work): again no job lost. Chance hardly explains that and the code
says otherwise, so why is not known. The test no longer relies on 40 picks from the whole town: EA's own method is called with five townies to
choose from, four of them in work, up to five times (our numbers); every other townie counts as having a role during the call. The answer now also
says how many townies in work EA took (`taken_from_work`); if EA takes one and he keeps his job, that is an error of the test and no verdict.
