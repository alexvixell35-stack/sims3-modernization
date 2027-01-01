# 12380. Visits that were promised (2026-12-25, decompiled, built, NOT RUN)

Two EA faults, each with its own switch, default ON. No tuning value changes. Code `NpcVisits.cs`, checks `NpcVisitsChecks.cs`, counters 119921-119933.

| Switch | EA | Now |
|---|---|---|
| `invitecomeover` | A friend calls: "Do you want to hang out?" If he has a home the button reads "I'll Come Over". `Phone.RandomInvitationCall.OnAnswered` acts only for a caller without a home, so nobody goes. | The Sim who answered gets EA's own `VisitLot` for the caller's home. A caller without a home comes to the player. |
| `partyanimalguest` | `Phone.CallThrowParty.WillSimComeToParty` asks for the Party Animal trait of the host only. The trait's shipped text: "They'll never pass on a friendly get together". | A guest with the trait comes, unless he dislikes the family. |

## Rules

- `invitecomeover`: an order of the player (it is his button), can be cancelled, at the end of the queue behind his other orders. EA picks only callers who are at home (`FindCallParticipants`). If EA's own test refuses the visit (too late, nobody home by now), EA's text for that is shown as a notice.
- `invitecomeover`, a caller without a home (an off-duty maid, for example): EA sends him to the player only if he has a body in town, but `FindCallParticipants` wants a caller with a body to be at home, so the homeless ones it picks have none and nobody came. He now gets a body as in EA's own invitation call (`CallInviteOver.GetSimToLot`) and EA's `VisitLot` for the player's home. This page and the code used to say that EA handles this case. (1 Jan 2027, proven in game, run solo-2117s)
- `partyanimalguest`: EA's answer is asked first; only a no is changed. "Friendly" is our reading: not an enemy, not disliked, by EA's relationship state and the shipped liking for "Disliked" (-20). `WillSimComeToParty` looks at the family member the guest likes best, and so do we.
- Size of `partyanimalguest`: small. EA offers only guests with a liking of -25 or more, friends always come, and from about -4 up EA's chance is already 100 %. Between -20 and -4 it is 45 to 100 % (shipped values).
- The other refusals of EA stay: people of the party's own lot, the Grim Reaper.

## Who else works here

- `invitecallreply` (docs/573) hooks `OnAnswered` too; ours lies on top. It covers "No" and a caller without a household.
- simler90's core queues the same visit in its own `OnAnswered` (its body read). Ours looks for that visit first and adds none (counter 119924).
- No other fix of ours and no changed method of simler90's core is on `WillSimComeToParty`.

## Guests who stand outside and never ring: already covered

Looked at for this branch and not built again:
- A toddler or a sleeper in the yard is taken for the host: `yardhost` (docs/12280, #1971).
- The chat outside is broken off and the visit stays in `HostOutside`: `hostoutsidestuck` (docs/12279, #1972).
- `visithostadult` (docs/7703, #1704) is another case: which host answers a guest who has rung.

## Proof

Queue `npcvisits-1225`: `invitecomeover-force`, `partyanimalguest-force`. Both simulated, one command each: test Sims off the map, EA's own private methods called directly, everything removed in the same call.
