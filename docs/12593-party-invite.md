# 12593. Ring one more guest for a planned party (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2241c). Source `mods/ts3fixes/src/PartyInvite.cs`, check in `PartyInviteChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `partyinvite` | on | 120757 would / 120758 phones / 120759 late guests counted / 120760 called at once / 120761 errors |

## What EA left

`Phone.InviteToPartyCall` is a complete interaction: only for the host, not after the start, not when the party is full, a picker without the guests invited already, and `Party.InviteNewSim`. Neither `Phone.OnStartup` (home phones) nor `PhoneCell.OnStartup` (mobile phones, with a list of its own) adds it, in EA's code and in simler90's. Nothing else uses it.

Four things are missing in it:

1. No text for its name in the game's string tables, and its only tooltip ends with "DO NOT TRANSLATE". The picker's own title "Invite Friend" (`Gameplay/Objects/Electronics/Phone:InviteFriends`) is a normal string, so the option takes that name, and it is hidden, not greyed out, when it cannot be used.
2. `HostedSituation.InviteNewSim` adds the Sim to the guest list but does not raise `Party.NumberOfInvitedGuests`. EA's limit of 8 guests is tested against that number, so it would never close.
3. The events of an invitation (`kInvitedSimToParty`, coworker, `kInvitedSimOver`) are only sent for the guests of the first call, so a wish to invite somebody would not be granted.
4. The guests are called once, an hour before the start (`HouseParty.Prepare.TimeToInviteGuests`). Somebody invited after that stands in the list and never comes. Now that guest is called at once, by the same steps. Before that call (stages `DeliverInvitations`, `WaitForPreparations`, and `Prepare` until its alarm) only the name is added, so nobody is called twice.

`InviteNewSim` is also used by the police of a juice kegger party: nothing changes there, the hook only acts while the host runs this call.

## Left out

`Phone.InviteToPartyText` asks for two people in a row, first whom to text and then whom to invite. It is not added.

## Result (solo-2241c, Bridgeport, simler90's core)

| | off | on |
|---|---|---|
| option without a party / with a party / with a full one | hidden / hidden / hidden | hidden / "Invite Friend" / hidden |
| guests counted after one more | 1 | 2 |
| late guest called (stage `Prepare`, the first guest was called before) | no | once |
| 90 seconds later | elsewhere | at the party lot |
| errors | 0 | 0 |

The check adds the guest through EA's `InviteNewSim`; the picker window itself is EA's and was not opened. Two runs before it failed: the first because mobile phones have a list of their own (fixed), the second because the party had started before the question (test fixed).
