# 12691. Mail left behind, a second ride home, top parties, the family's own birthday (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2406a). Sources `mods/ts3fixes/src/MoveMail.cs`, `MoveMailChecks.cs` and the day test in `CarpoolRides.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game and one of our own (`secondride`). Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `movemail` | on | 122660-122664: moves with mail left behind (off) / moves with the mail taken along (on) / errors / things moved / things handed to the Sim |
| `secondride` | on | 122670-122672: rides without an order (off) / orders given (on) / errors |
| `topparty` | on | 122680-122682: invitations not drawn and wrong messages (off) / drawn and right (on) / errors |
| `bdayfamily` | on | 122690-122692: birthday Sims without the talk (off) / given it (on) / errors |

## What happens

- **Mail** (`GameplayMovingModel.Apply`, `RealEstateManager.MoveHomeLot`). A home move clears the services and bills of the old lot. `Mailbox.MoveIn` and `MoveOut` are empty, and Get Mail asks that the Sim lives at the mailbox. So a wedding gift, a cut gem, a mounted fish or a book in the old mailbox, or still waiting for the carrier, is out of reach. The game has `TransferDataToNewMailbox`, but on a move it is used only for a base camp.
- **Ride home** (our `ridehomeveh`, docs/9301). A Sim whose own vehicle is parked at school or work is taken off the carpool and told to drive home, once a day, so that an order the player cancels is not given again. A teen with school and a job on the same day is taken off the second carpool too, but gets no order.
- **Parties** (`HouseParty.OnStartedPartyFinishes`, `CampaignFundraiser.ShowPartyEndTNS`). The chance of an invitation to a celebrity's party is drawn for a great party only. Amazing, killer and raging came later with University Life and get none. A fundraiser that good ends with the message of an ordinary party.
- **Birthday party** (`BirthdayParty` constructor). Birthdays are looked up when the party is phoned in, up to a day ahead, when they may not be due yet. Also the topic that gives Announce Birthday and Birthday Congratulations wears out after 6 hours. Until the cake is used these two are missing for a family member.

## The fix

- `movemail`: after the move everything but the bills goes to the mailbox of the new home. What was still hidden stays hidden. A new home without a mailbox gets one by the game's own step; if there is no room, the selected Sim gets the things as if he had fetched them: a gift is opened, a doll goes to its owner, and what was still on its way arrives at once. Nothing is moved while anybody lives on the old lot, or from a base camp. On a trip, at University and in Oasis Landing the new mailbox takes over from the old one as the mailbox that is emptied for the traveller at the end.
- `secondride`: the order is held back only at a place where it was given that day.
- `topparty`: for the three higher results the game's draw is made once, with its own chance. The fundraiser shows the message the game has for that result, with the donations. With simler90's core mod the draw is left to that mod, which makes it; its fundraiser shows the message of a great party, so there only the message is replaced.
- `bdayfamily`: when the guests are invited, the family is looked through again and the topic is given or renewed.

Not covered: moving house in Edit Town, mail of families that are not played, and mail already left at an old address in a save. In an apartment house the mailbox is shared; its mail goes along only when no main household is left there. `LocationHomeDeed.MoveHomeLot` has the same code as the one of `RealEstateManager`, but nothing calls it. Birthdays of guests are another fix (docs/2549). An elder's birthday is left alone: for an elder the game's question is a draw for death.

## Test

`movemail-force`, `secondride-force`, `topparty-force` and `bdayfamily-force`, each in one step that puts back what it changed. The first moves the whole family to an empty house and back with the game's own home move and calls off the walk. The second asks the game's list for the ride home twice at two places each. The third ends two parties and four fundraisers. The fourth phones in two parties and runs the invitation step.
The move through the moving dialog, the new home without a mailbox and a move on a trip are not tested in the game.

## Result (2027-01-01, run solo-2406a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `movemail` | The family moves to a free house; the old mailbox holds a thing on show, a hidden one and a bill | All three stay behind | The thing on show and the hidden one are in the new mailbox, the bill stays |
| `movemail` | The family moves back | | The two things come along again |
| `secondride` | The ride home is asked twice at each of two places | An order only at the first place | One order at each place, none the second time there |
| `topparty` | A fundraiser with a great, amazing, killer and raging result | Only the great one has its own message | Each has its own message |
| `topparty` | An invitation after a great and after an amazing party | Both (simler90's core already answers this one) | Both |
| `bdayfamily` | A birthday party phoned in before the birthday is due | No birthday Sim and no talk once the guests are invited | Both |
| `bdayfamily` | Phoned in when it is due, invitations ten hours later | Birthday Sim yes, talk no | Both |

Not shown: the invitation after an amazing party in a game without simler90's core, where EA's own code answers.

Forced: the move, the things in the mailbox, the parties, their scores and the ride. Not seen in a natural run.
