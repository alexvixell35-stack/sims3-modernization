# collide-rest rerun4 1221 (handoff)

Job sv-save-epvenue-pending-slot, queue recloud-slot-collide-rest-rerun4-1221, branch bugfix/collide-rest-fix-1220. FAIL: step failed + one never-allowed lot-limit line.

## Found
- Failed step: final `lot_census same=venue`: `objects=730 of 694 more=8: fewer HarvestPlant 6->0, HarvestPlantFrostable 14->0`. Same in rerun2 and rerun3. The live census right after the save is still `same=yes 694 of 694`; `save_lot venue-file objects=726`.
- [verified, ts3native log] Clouding never took the venue lot 0x7D6F001A00D62480 out in this run: every recloud attempt is refused (Sims route to it, "a household lives here"), and after the reload `recloud: in asked 1 started 0`. The lot was loaded from the save alone. So the loss is not from a clouding out/in of the venue. It is either the save writer (our save hooks or EA) or EA's load of an EP venue lot that EA rebuilt at Play (`ep-venue target ... kept loaded (EA rebuilds it at Play)`). Which one is still open.
- [verified] The lot-limit line is `lot-limit: queued-take-out lot=0x6C11001AEE894380 ms=60805 limit-ms=60000 end=refused` (CloudedRecloud.cs:2766): the NPC lot of collision round 2 waited more than 60 s for its desim and was refused (no data changed). Later the same lot went out and in with `census=equal`. [inferred] The cause is the repro: rounds 2 and 2b each held the slot for 100 s on that one lot.

## Done (this branch)
- lot-check.ts: `show` regex arg prints the matching name counts in a label answer; `same=NO` errors also list the names that grew (`; more X a->b`). Self-test cases added.
- repros.json: clouded-epvenue-save-pending-sv census/save_lot show HarvestPlant counts (live, in the saved .nhd); round-2 slot holds 100 s -> 25 s. New control repro epvenue-save-reload-control-sv (clouding off, same new game, save and reload).
- Queue tools/harness/queues/recloud-slot-collide-rest-rerun5-1221.json: the control job first, then the clouded job. Dry run OK.

## Next
- Arm only after the v0.3.6 publish frees the game slot (see the report for the command).
- Read rerun5: if save_lot shows `HarvestPlant: none`, the save file lost them (then: control loses too = EA; control keeps them = our save path, look at CloudedSaveAll.cs). If the save holds them and the reload drops them, the `more` list shows what came instead.
