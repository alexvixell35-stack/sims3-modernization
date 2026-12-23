# 12284: clouded catch-up threw on every lot with an alarm to replay

2026-12-23. Cause [verified in code; the same read seen throwing in game, farstack4b-1204c], fix [built, NOT RUN].
Code: `mods/ts3fixes/src/CloudedCatchUp.cs`. No switch of its own and no counters: the code runs only with `kCloudedCatchUp` and
`kCloudedBorn`, both OFF by default. A default install is not affected.

## Cause

The page-in catch-up (docs/370 §54) replays the alarms a lot missed while it was not loaded: plants grow, prepared food spoils,
fruit times out. It skips an alarm that yields, and read that mark with `PropertyInfo.GetValue` on
`AlarmManager.Timer.YieldRequired`. `alarmzeroperiod` (docs/609 §6, ON by default) swaps `get_YieldRequired`. Mono's
reflection call compares the object with the class of the swapped-in body and throws `TargetException` (RefTable.cs,
docs/312). In queue farstack4b-1204c another reader of the same property was refused on 90357 timer rows for this reason.

The read is reached only for an alarm on the allow list, so a lot without one was fine. On any other lot the first such alarm
ended the whole replay; `CxCatchUp` caught it and logged `clouded-catchup: lot=0x... threw TargetException`.

What the player sees, with both switches on: the garden, the food and the trash of a lot that loads later are as old as on the
day the lot was skipped.

## Fix

`CxYields` reads what EA's getter returns, the bit 0x40 of the private byte `Timer.mData` [verified, decompiled]. If the field is
missing or no byte, the catch-up says `reflect-failed` and changes nothing, as before for a missing member.

## Guard

`tools/selftest/swapinvoke` now also reports a `GetProperty` read of a property whose getter ts3fixes swaps. It found this one
read. `CloudedBornScript.cs` reads `Item` of `LoadSaveManager.mObjectGroupReader`; that is a `PersistReader`, and the swapped
`get_Item` is `ReferenceHashtable`'s, so it is listed as looked at, together with the file that swaps. A swap of a `get_Item` in
another file brings it back.

## Proof

Repro `cloudyield-force`, queue `force-cloudyield-1223`: two alarms of the check's own, 1000 days away, one marked with EA's
`AlarmWillYield`. Good: `cloudyield: verdict: FIXED read plain=False yielding=True, old property read threw TargetException`.
The replay itself is covered by queue `clouded-catchup-1205` (its log rule forbids `threw`), also not run.
