# born-fixes-1231 handoff

1. Born clear before Mark (CloudedBorn.cs:800-809, CloudedHouseboats.cs:365-378): refusal logs only, clear not moved. Checked: after a
   failed mark (second CbStateMk throw, Mark(1) or Mark(2) refused) the lot stays loaded, as it does in a successful first-visit session.
   Class A comes back through the spawners' own alarms (Destroy / ClearSpawnedObjects, not bound to the mark); kCloudedSpawnerCatchUp only
   serves a born page-in; class B one-shots come back in neither case (docs/370 line 5940). Equal, no change. Code reading only.
2. Owed lot list: fixed. The owed flag is cleared after the steps; the count is kept (native op 32 answers it once), parked urns are not
   reset by a second run, three throws give up. tools/selftest/cloudedlistowed. Not run in game.
3. Unattached urn: left to another agent.
