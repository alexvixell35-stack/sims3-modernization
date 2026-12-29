# 12607. Three alarms that never end (2026-12-29)

Status: proven in game 2026-12-29 (forced run solo-2268a). Source `mods/ts3fixes/src/ThreeAlarms.cs`, checks in `ThreeAlarmsChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `windowspread` | on | 120924-120926 |
| `enchantend` | on | 120927-120929 |
| `arrestretry` | on | 120930-120932 |

Found by a script that compares, for every alarm field, the list it is added to with the list it is removed from, and looks for repeating alarms whose handle is thrown away. The other hits are in docs/907 already.

## windowspread

`Windows.StartSpreadableAlarm` starts a repeating alarm, `SpreadWindowFire`. That function begins with `mSpreadAlarm = kInvalidHandle`, as one would for an alarm that rings once. From then on `CleanUp` cannot remove it. `ExtinguishFire` puts the window out, but the alarm rings on, is saved, and does not ask whether its own window burns: while any other window of the house burns it sets the next one on fire. So the more windows of a burning house the fire fighter has put out, the more of them light new ones.

Fix: the handle is given back after the call, so putting out the fire ends the alarm. A window that does not burn spreads nothing, which also covers alarms left over in a save.

## enchantend

`Lot.Enchant` (a genie's enchanted house) adds the repeating alarm to `AlarmManager.Global`. `CheckToEndEnchantment` removes it from the lot's own `AlarmManager`, where it is not, and forgets the handle. The alarm rings every few minutes for the rest of the save, once more for each time the house was enchanted; the next time the sparks come from all of them. Fix: it is removed from the global list as well.

An alarm left over from before the fix does nothing visible and stays.

## arrestretry

`ArrestBurglar.OnArrestFailed` allows three more tries (`++mNumTries <= 3`) and then treats the burglar as arrested. But the next try is a new `ArrestBurglar`, which counts from 0. An officer who cannot reach the burglar tries again every minute without end. Fix: the count goes along to the next try.

## Result (solo-2268a, Sunset Valley, simler90's core)

| Switch | Off | On |
|---|---|---|
| `windowspread` | the window is put out, its alarm goes on and sets another on fire | the alarm is gone, nothing is lit |
| `enchantend` | the enchantment ends, its alarm goes on | both end |
| `arrestretry` | three failed tries are counted as 1, 1, 1 | 1, 2, 3 |

Errors 0. With the fix a window that burns still sets another on fire, as before.
