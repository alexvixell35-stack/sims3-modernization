# 12246. A birthday trait lost with the Escape key, and a trait a fundraiser forgets (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TraitCancel.cs`, checks in `TraitCancelChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes and no number of ours. All code claims are [verified, decompiled] unless
marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `traitcancel` | on | 115080 / 115081 / 115082 | Escape or Cancel in the trait dialog of a birthday or a birth asks EA's own question before the trait is lost |
| `fundraiserhost` | on | 115083 / 115084 / 115085 | the trait Legendary Host counts at a campaign fundraiser as at EA's other parties |

115086-115109 are spare.

## traitcancel

**EA.** `TraitsPickerDialog.OnEnd` asks "Your Sim has room for more Traits! ..." (`CAS/Traits:RoomForMore`) when the player presses OK (id 1) with a free
slot. For an ordinary slot the Cancel button (id 0) and the cancel key (id 12) share one branch without the question: picks are dropped, the dialog
closes. So the question belongs to OK, not to Cancel; whether the layout shows a Cancel button outside Create a Sim was not checked.
`AgingManager.ChooseTraits` then gets null and nobody says a word. The next birthday offers exactly one more trait (`numAvailable` 1), so the slot
stays empty for life. The dialog of a newborn (`Genetics`) goes the same way: the baby keeps fewer traits.

**Fix.** Both ids are sent into EA's branch for OK while the player's picks are put aside, so EA's own question appears. "Go Back" returns to the dialog with the
picks as they were. "Continue" closes it as cancel always did: without a trait. Dialogs that change traits a Sim already has, Create a Sim and
the online dating profile keep EA's way: there cancel loses nothing.

**Keys in EA's question.** Enter is "Go Back", Escape is "Continue" (`TwoButtonDialog`: `OkayID` 2, `CancelID` 3). So Escape twice still closes
without a trait, but only after the question was asked. That is EA's rule for the question after OK as well and is left alone.

**No free slot.** The dialog of a birthday always offers one trait more than the Sim has; EA does not look whether the age allows it. A Sim who already
has all traits of the new age (only by cheat or mod, as each of these ages adds a slot) gets the question on Escape as he does on OK. With every
slot of the dialog filled by picks, Escape asks too: the picks are not confirmed yet, and "Continue" drops them. OK then closes without a question.

**Not changed.** Gaps from earlier birthdays are not filled again. A second trait dialog asked for while one is open still gets nothing (`Show` returns null);
whether twins can get there was not shown.

**Which players had this** is likely, not known: the report holds no log.

### Other dialogs looked at

| Dialog | Escape | Verdict |
|---|---|---|
| Trait of a degree, trait of a social group | EA asks the same question when the slot is empty | fine |
| Lifetime wish on becoming a young adult | no cancel key is set and Cancel is hidden (`allowCancel: false`) | fine |
| Name of a baby, of an adopted child, of a clone | `Validation.SimNameText` switches the cancel key and the button off | fine |
| Adoption, which child | cancel is the player's "no"; he can call again | fine |

## fundraiserhost

**EA.** Every party overriding `OnSimGoingHome` calls the method of `HouseParty`, except `CampaignFundraiser`. It counts the donation and leaves out what
the host's reward trait gives: the moodlet "Awesome Party" and at least `LegendaryHostMinLikingValue` more liking.
That EA wanted the trait to count here is inferred from the other parties.

**Fix.** After EA's body, so that the donation is counted as before, a host with the trait gets both through EA's `ApplyLikingChange` and EA's moodlet.
Without the trait nothing changes: the shipped ratio of mood to liking for this party is 0, on purpose.

**Not changed.** The party balloon is left out as EA has it. `mContributionsPerPerson.Add` would throw if the same guest left twice; no way there was found.

## Looked at and left out: horses on a houseboat

The lead said a horse on a docked houseboat can never walk off (`CanUseGangway` is false for horses). It cannot use the gangway, but it is not
stuck by the code: `ExitHouseboatThroughBoat` sends it to the portal of the houseboat, `RouteOffHouseboat` puts it on the water and turns boat planning on, and
`GetInBoatRouteAction` takes `Sim.GetBoatForGetInBoatRouteAction`. That gives a pet no boat of its own, but ends in `Vehicle.CreateTaxiBoat()`, and
`BoatTaxi.CanSimUseBoatAsPassenger` is true for everybody. So EA planned a water taxi for horses. Whether that trip works in the game was not seen; the
player's report may be about a fault in it. No switch was built.

## simler90's core

Changes neither `TraitsPickerDialog.OnEnd` nor `CampaignFundraiser.OnSimGoingHome` (only `ShowPartyEndTNS` of that class), so his players get both fixes.
tiny-ui-fix changes only the tooltips of the trait dialog.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `traitcancel-force` answers EA's question itself with "Continue"; no trait is chosen.
