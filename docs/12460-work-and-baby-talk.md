# 12460: begging for the job back, and congratulations on a baby

Status 2026-12-25: decompiled and read in the shipped data, built, NOT RUN. Code: `mods/ts3fixes/src/WorkBaby.cs`. Both switches are ON. EA's files and loaded data are untouched, nothing of ours is saved.

| Switch | EA | Now |
|---|---|---|
| `begjobback` | "Beg For Job Back" is complete, but only a Sim who quits face to face is offered it, in that same talk. | A fired Sim is offered it with the former boss too. |
| `babycongrats` | A birth or an adoption raises the topic "Recently Had Baby", but no social belongs to it. | Others can congratulate the new parent. |

## begjobback

- The social hangs on EA's topic "Quit Work". Only "Quit Job" raises it, inside that conversation, and it goes when the conversation ends. `Career.FireSim` raises nothing.
- We do not store the topic on the Sim: it has no end date in EA's data and is not forgettable, so it would stay in the save for good.
- Instead it is added while the list of socials is made, when all of this is true:
  - the Sim has EA's Fired moodlet (24 hours in EA's data);
  - he has no job and no pension;
  - the other Sim is the boss of the job he left last.
- The former boss stays known: a lost job is kept in `QuitCareers` with its `Boss`, by the same `LeaveJob` as after quitting. EA clears it when the boss changes jobs.
- EA's own test follows: the other Sim must still work in that career at a workplace. A boss who has died or moved away can't be met, or fails it.
- EA's rules decide the answer (liking, Charisma, traits), EA's callback rehires.
- Player's menu only. EA marks the social as not for free will, and ours is not asked for free will at all.
- If something else removes the Fired moodlet early, the offer ends with it.

## babycongrats

- The topic lasts 24 hours. It is raised on the Sim who gave birth (`Pregnancy`) or adopted (`SocialWorkerAdoptionSituation`), not on the other parent. We keep that.
- EA has no social about somebody else's baby. "Wedding Congratulations" fits: its menu text is just "Congratulate" and its test only leaves out the partner. "Birthday Congratulations" names the birthday, so it does not fit.
- Adding the social to EA's loaded table would not be enough: EA doesn't mark this topic as open to the other Sim. So we add the social to the finished list, with the baby topic.
- By free will it is left out for Sims who dislike children, and for mean ones (EA does the same for birthday congratulations). The player may still order it.
- EA's free will chooses it like any other social of a talk, at EA's rate. It only appears in a talk that has begun, as at weddings. No order of the player is touched.
- That EA wanted congratulations is our reading. EA left only the empty topic.

## Both

One hook behind `Conversation.GetActiveTopicInteractions`. EA's body, or a core mod's, runs first and its list is kept. Played Sims and neighbours are treated the same.

Counters (found while off / offered / errors): 120121-120123 `begjobback`, 120124-120126 `babycongrats`.

## Test

Queue `workbaby-1225`: `workbaby-beg`, `workbaby-baby`. SIMULATED: EA's own list is asked for two townies whose job, moodlets, traits and topics exist only for the call. Not covered: the firing, the birth, the socials with their animations, the rehiring. No save test is needed, nothing new is stored.
