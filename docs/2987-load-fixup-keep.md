# 2987: a Sim whose load fix-up throws is not deleted (`loadfixupkeep`)

ts3fixes, `LoadFixupKeep.cs`, switch `loadfixupkeep` (`kLoadFixupKeep`, default on), repro `loadfixupkeep-force`.

## The bug

At every load the game's start-up list (`PostWorldInitializers`) runs `SimDescription.PostLoadFixUp`. For each Sim of each
household it does this:

```csharp
try { ...; allSimDescriptions[num].Fixup(); ... }
catch (Exception) { allSimDescriptions[num].Dispose(); continue; }
```

One exception in `Fixup` deletes the Sim: household, job, relationships and family tree entry. There is no message and no
script error file, so the player only sees that somebody is missing. The next save makes it final.

Causes found in EA's code:

| Cause | Line in `Fixup` |
| --- | --- |
| relationship to a car that did not load (removed custom car) | `GameObjectDescription.GameObject.ObjectId`, object is null |
| the Sim's object has no inventory | `CreatedSim.Inventory.FindAll<TraitChip>()` |
| a former career that is null (possible after a career mod is removed) | `CareerManager.OnLoadFixup`: null in `QuitCareers` |

`Fixup` is also called without any `catch` when a household arrives from a trip (`GameStates.ImportTravellingHousehold`).

## The fix

A hook around `Fixup`:

1. Relationships whose car is null are removed first.
2. A Sim object without an inventory is hidden from `Fixup` and put back afterwards.
3. If `Fixup` still throws, a resident is kept and the error is written to the log. The rest of that Sim's fix-up is skipped.
   Sims of service, tourist and other special households are left to the game, which makes new ones.

Each case writes one `loadfixupkeep:` line with the Sim's name.

## Who it helps

NRaas Overwatch removes relationships of the first kind before `PostLoadFixUp` runs. The second and third causes are not covered
by it. Existing saves need nothing. A Sim that an earlier load deleted does not come back.

## Test

`loadfixupkeep-force` calls the game's `Fixup` for one resident with the first and the second cause. Then it breaks three
residents (two by the first cause, one by the third) and runs the game's own `PostLoadFixUp` for the town.

Result, Bridgeport, without a core mod (two runs, the same each time):

| | switch on | switch off |
| --- | --- | --- |
| `Fixup`, car gone | returns | throws NullReferenceException |
| `Fixup`, no inventory | returns | throws NullReferenceException |
| broken residents there after `PostLoadFixUp` | 3 of 3 | 0 of 3 |
| residents of the town before and after | 116, 116 | 116, 113 |

The check gives `PostLoadFixUp` an empty `sLoadedSimDescriptions`, as a load does. With that list null it deletes the whole town.
A real save and load of such Sims was run too, but with NRaas Overwatch installed, which repairs the first cause before the
game sees it: no Sim was lost, with the switch off.
