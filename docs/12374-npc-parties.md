# 12374: parties the neighbours give

Status 2026-12-25: decompiled, built. `holidayparty`, `partydeclined` and `partytiredguest` are shown in game, off and on (2026-12-25, job r48-new02). `partyhosthome` is read in the code only; `partyplace` is not shown yet. Code: `mods/ts3fixes/src/NpcParties.cs`. All five switches are ON. No tuning value changes, nothing of ours is saved.

| Switch | EA | Now |
|---|---|---|
| `holidayparty` | EA has one place for a town party. The daily roll fills it at 6:00, the holiday party is tried once at 11:00 and is lost when the place is taken. | On a holiday the daily roll waits. When there is no holiday party at 11:00 (no host with a pool, for example), the ordinary party gets its roll then. |
| `partydeclined` | `mPlayerDeclinedInvitation` is only read for one notice. Who said no is still called or texted at the start (University Life) and told "We missed you at the party" at the end. | After a "No" neither comes. EA's step that opens the party still runs, so it can be visited. |
| `partyhosthome` | The host is put at home once, when the party is planned (6:00 or 11:00). If EA finds no spot, nothing happens. Nothing checks him again: guests are brought when a played Sim arrives, the host is not. | An hour before the party, and at EA's regular check while it runs, a host who is out gets EA's order for an NPC host (`HouseParty`): leave work, go to the party's lot. |
| `partyplace` | When a played Sim arrives, EA puts the guests there wherever they are. The host is put at home at planning in the same way. | A guest who visits the played home, talks to a played Sim or is out with one stays. A host in that situation is left alone at planning and goes home later. |
| `partytiredguest` | EA's check of the guests (`CheckIfGuestsNeedToGoHome`) sends home every guest who is Tired or Exhausted (unless he may stay the night) or has a mood of -50 or less, a played Sim too, without a word. Only at the end of the party it leaves played Sims out. | A played guest stays until the player sends him home or the party ends. An invited one is not asked out at midnight either. Everybody else goes as before. |

## Details

- `holidayparty`: a celebrity party the player was promised keeps its turn at 6:00. If the player plans the season's party himself between 6:00 and 11:00, there is no town party that day.
- `partyhosthome`: he walks or drives, he is never moved by us. At most four orders per party, EA's own limit for a guest (`kMaxNumChancesToGetToLot`). While he is on his way, EA's check does not end the party for want of a host. After the party's time, or when he can't come, EA decides: with a housemate at home the party goes on, otherwise it ends. The housemates are hosts in EA's code already.
- `partyplace`: that guest does not come to the party, and nobody takes his place. The part for the host needs `partyhosthome`.
- `partytiredguest`: **this changes what happens to the played family, by the user's decision (2026-12-25).** EA's `SlumberParty` leaves out played guests in the same check.
  - One hook at `NpcParty.AddSimToGoHome`. University's parties (bonfire, juice kegger, masquerade and so on) and the season's parties are subclasses that share it.
  - Hunger and other needs only count through the mood.
  - Second hook, `VisitSituation.CheckIfItsTimeToLeave`: from midnight a host asks played visitors out of the house because it is late, also during his own party. Now an invited household isn't asked while the party runs. After it, for uninvited visitors and for bad behaviour EA's rule stays. `visitlength` (docs/12391) hooks the same step for neighbours only; each hook passes on.
  - Unchanged: at the children's hour (22:00) a child goes home, with a parent who is a guest too. Curfew and police. When all hosts have left, the party is over and EA sends every guest home.
  - At the end of the party he is no guest any more and gets EA's "party is over", like any other played guest.
  - No penalty for leaving early: a town party's change of liking only asks how host and guest get on (`GetLikingChange`), once per guest.
  - Going home by his own free will is scored in `Autonomy`, apart from the party, and is untouched. If the player ignores his energy, he can pass out there, as anywhere.
  - Not changed: the player's own parties (`HouseParty` has its own check; its guests are neighbours).

## How sure

- `partyhosthome` is read in the code only, and its test is no longer run. EA's `DoPartyStartingSoon` gives the host an outfit and no order to go home; `HaveAllHostsLeft` ends the party when nobody of the house is on the lot. The off half of the last test (job r48-new02) showed both for a host who was out: not sent home, party over. It gave no verdict, because its control failed: the host at home counted as sent home. EA's method gives no such order, so the test most likely counted an order he already had. The switch was never on in a test.
- That nothing brings the host back is certain from the code. What takes him away in the hours between is not measured. EA keeps him from work and from outings of his own from planning on.
- `partyplace` is rare: it needs a guest who is with one played Sim while another one reaches the party.

## Not changed

- The player's own parties. EA sends a played host to his party's lot when the guests are called (`TimeToInviteGuests`). With high free will EA also sends him to work during his party; whether that should stop is open, it costs him a work day.
- A host who is asleep at home, or who got a job with a role (a shop, for example) after the planning.

## Other fixes

- #1561 and #1773 hook `DoNpcInvitationPhoneCall` too. Each hook calls the one below it. After a "No" ours goes straight to EA's next step, otherwise theirs run as before.
- `npcseasonalparty` (docs/572) hooks the same step for the holiday party; ours runs after it.
- #2075 `friendparty` uses the same class, so its host comes home too.

## Tests

Queue `npcparties-1225`, SIMULATED, one command per arm: `npcparties-holiday`, `-declined`, `-place`, `-tired`. `partyhosthome` has no test (see How sure). A party the town has planned itself is set aside for the call and put back. No save test: only EA's own saved fields are used (`mNumRouteFailures`, an order in the host's queue).
