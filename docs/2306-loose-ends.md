# 2306: four loose ends (`boatmood`, `mummyclone`, `dadbirth`, `poolhome`)

2027-01-01. ts3fixes `LooseEnds2306.cs`, each switch default on. simler90's core does not change any of the methods.

## 1. `boatmood`: a moodlet from a boat trip never ends
- `Vehicle.OnCarEntered` gives Carpooling (Eco-Friendly Sim who goes somewhere together) and Feeling Alive (midlife crisis, expensive own
  vehicle) with a stopped timer. `SittingInVehicle.OnExitPosture` starts the timers again, `SittingInBoat.OnExitPosture` does not.
- Fix: the boat starts both again. A moodlet already stuck in a save ends after the next trip by car or boat.

## 2. `mummyclone`: a Clone Drone copy of a mummy can never leave
- The copy goes into the service household. `SimDescription.IsTombMummy` is "a mummy in the service household", so the copy counts as a tomb
  mummy: `Sim.MakeSimGoHome` refuses and `Sim.OnPortalPathPlan` locks every door for it.
- Fix: a Sim who can be contacted is no tomb mummy. `Sarcophagus.TombMummyCreate` makes real ones not contactable; a copy keeps its original's value.
- Limits: a copy of a playable ghost still does not go home. `BuffFrozenSolid` makes a thawed Sim contactable, so a real tomb mummy that was
  frozen and thawed can then leave too. The copy keeps the tomb mummy's walk.

## 3. `dadbirth`: an abducted man loses his baby when the birth is interrupted
- `Pregnancy.HaveBabyHome.Cleanup` sets an alarm for another try for a woman. For a man without a newborn it removes the pregnancy.
  Any reset between the end of the pregnancy and the birth does this.
- Fix: he keeps the pregnancy and its timer runs again, which sends him home for the birth again. After 10 tries EA's answer stands.

## 4. `poolhome`: an emptied special household is destroyed while it is in use
- `Household.Remove` destroys every household that loses its last member, also the alien, pet, service and other special ones. The static field
  keeps the dead object. Later members then live in a household without a property list, missing from the list of households, and
  `RealEstateManager.IsVacationLotOwned` throws for them.
- Fix: a special household stays when it is empty. The household of future descendants keeps EA's behaviour.

## 5. Proof
Forced tests `boatmood-force`, `mummyclone-force`, `dadbirth-force`, `poolhome-force` on `Baseline-BP-Spring`, Steam 1.67, simler90's core loaded:

| test | switch off | switch on |
|---|---|---|
| `boatmood` | both timers still stopped after the boat | both run |
| `mummyclone` | the copy counts as a tomb mummy, does not go home | does not count, goes home; a real tomb mummy still counts and stays |
| `dadbirth` | pregnancy gone after the reset | still pregnant, timer runs |
| `poolhome` | the emptied alien household is unlisted and has no property list | listed, with its property list |

What the tests do not show: a real boat trip, the elixir itself (the test makes the copy with the same calls), a whole birth after the second
try, and walking through a door.
