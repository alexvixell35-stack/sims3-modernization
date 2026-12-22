# 7901. Bars, mixology and velvet ropes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BarFixes.cs`, checks in `BarFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `snackbowlslot` | on | 67050 / 67051 / 67052 | a snack bowl on a professional bar is not destroyed by the next order, and is only sold when its place is free |
| `uniquedrinkcooldown` | on | 67053 / 67054 / 67055 | the cooldown of a custom drink works for old drinks too |
| `drinkpractice` | on | 67056 / 67057 / 67058 | mixing a known or a custom drink counts as practice for its quality |
| `customdrinklook` | on | 67059 / 67060 / 67061 | custom drinks keep their glass, colour and garnish on a trip or a move |
| `bartakeover` | on | 67062 / 67063 / 67064 | taking over a bar and talking to a bartender who leaves no longer end in a script error |
| `barrefund` | on | 67065 / 67066 / 67067 | a pizza, cake or round that is never made is paid back |
| `bribepaid` | on | 67068 / 67069 / 67070 | a bribe that was not paid does not count as a bribe that worked |
| `barstaffstay` | on | 67071 / 67072 / 67073 | the staff of a Late Night venue is not sent out with the guests in the last hour |
| `ropesstaff` | on | 67074 / 67075 / 67076 | a hired bartender, firefighter or police officer at work may pass velvet ropes |
| `roundcount` | on | 67077 / 67078 / 67079 | a round is not paid for pets, toddlers and the bartender |
| `ropeoppfast` | on | 67080 / 67081 / 67082 | the rope check for opportunities no longer builds the list of types each time |
| `bartableftover` | on | 67083 / 67084 / 67085 | a party can open a tab on a lot where an old tab was never closed |

67086-67099 are spare.

## snackbowlslot

- Cause: BarAdvanced.SlotSnackBowl is also the plate slot of the first stool, and RouteToCustomer fades out whatever stands there.
- When: A snack bowl cannot be carried, so the bartender destroys it. The other way round, PlaceSnackBowl asks only for a bowl: with a glass there the money is gone and the bowl is lost.
- Fix: while a bowl stands there, `GetPlateSlot` names the next plate slot. The bartender and the guest both ask that method. The menu entry needs a free place, the test EA's basic bar has. The order itself checks once more before the money is taken.

## uniquedrinkcooldown

- Cause: CustomDrinkData.Use adds the cooldown to the last time the drink was available, not to now.
- When: The tuning comment says the cooldown is the time after which a unique drink can be served again. A drink of ten days can be served about twelve times in a row.
- Fix: an old time is moved up to now, then EA adds its cooldown.

## drinkpractice

- Cause: OnMixedDrink returns at once for a learned drink, and mNumberOfTimesMixed is raised only when a bartender picks the drink for a guest.
- When: The quality formula reads both counts and is tuned for up to 20 drinks. A learned drink stays at 1.
- Fix: a learned data drink and a custom drink are counted when mixed. A custom drink that a bartender served was counted by EA already and is not counted again.

## customdrinklook

- Cause: CustomDrinkData.ExportContent leaves out mGlass, mColor and mPick.
- When: Travel and moving use this pair for the skill. The three fields come back as the enum defaults.
- Fix: the three fields are written and read with their own keys. For data without them a mood drink gets the look of its mood, as in EA's constructor. Without this mod the game skips the extra keys.

## bartakeover

- Cause: BarProfessional.RunWaitingLogic and OrderConversation.RunBehavior read the bartender of the bar after the bartender may have left.
- When: Tend tells the bartender to leave and then waits for him; leaving the posture clears the field while the loop sleeps. In the talk EA itself has the Sim in the interaction.
- Fix: the wait reads the bartender once per pass and stops when there is none. The talk uses the Sim it began with.

## barrefund

- Cause: OrderPizza, OrderBirthdayCake, OrderRound and ServeDrinksOnTheHouse take the money before the bartender starts.
- When: Drinks and food are paid on delivery. These four are not, and none has a way back when the bartender is cancelled, leaves or cannot reach the guest.
- Fix: the amount really paid (discounts, freebies and tabs included) goes back when the order fails. No refund when the bartender had already delivered.

## bribepaid

- Cause: SocialCallback.BouncerBribeSuccess sends kBribeBouncerSuccess after both branches.
- When: ChargeSimForBribe answers no when the Sim has too little money; the message says so and the event goes out all the same.
- Fix: a Sim without an offer or without the money gets EA's "no money" message and no event.

## barstaffstay

- Cause: BartendingVenueHelper spares only bartenders and bouncers.
- When: VenueFlowUtility, the later helper for the other venues, skips every Sim with an active role in the hourly part. At closing time everybody goes, as before.
- Fix: the same test as in EA's later `VenueFlowUtility`, in the hourly part only.

## ropesstaff

- Cause: VelvetRopes.CanSimEnter knows three roles and one service, the dancer.
- When: CommonDoor.CanServiceIgnoreLock lets these services through every locked door. A bartender of the role type passes the ropes, a hired one does not.
- Fix: a Sim of EA's door list of services, or a hired bartender, passes when it has a job on this lot. EA's two lists stay as they are.

## roundcount

- Cause: Bartending.GetCostForRoundOfDrinks counts every Sim in the room.
- When: The number is also the number of glasses. None of these Sims takes one.
- Fix: pets, toddlers, babies and the Sim behind the bar are taken out of EA's count; the price shrinks with it. Children stay in, because EA gives no rule for them.

## ropeoppfast

- Cause: VelvetRopes.IsOpportunityActivatedOnLot calls Enum.GetValues per check.
- When: That is reflection, an array and a boxed value per type, each time a Sim comes to the ropes, and for every club in Computer.GetAllUnaccessableClubsInWorld.
- Fix: one array for the session. The same categories in the same order.

## bartableftover

- Cause: Bartending.OpenTab adds to a table that takes each lot once.
- When: Only the closing time of a venue and the host close a tab. A party that ends earlier leaves it. On a lot without closing hours it stays for the session.
- Fix: the old tab is closed first: its host pays, as at closing time.

## Overlap

- `snackbowlfunds` (open) adds the funds test to the same menu entry; the two stack.
- `bribeguard` (on master) covers a missing offer table; `bouncerrole` (on master) already fixes the notice distance of the bouncer, so that lead was dropped.
- `barcloseorphan` (on master) hooks `MakeSimLeaveVenueIfNecessary` too; the two stack.
- simler90's core mod (version 242) replaces `BarAdvanced.BarInteraction.Run`. No method hooked here is replaced by it.

## Looked at and left alone

- `Bar.PlaceSnackBowl` and `CounterIsland.PlaceSnackBowl` have no refund either, but their menu tests ask for a free place.
- `BarBrawl`, group serving and the pool bar's own waiting loop read well.
- `Phone` calls `Enum.GetValues` once per test of a call: too rare to matter.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
