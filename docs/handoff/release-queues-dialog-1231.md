# Release queues dialog window (12-31)

Branch `bugfix/release-queues-dialog-1231`, from 86f7a59df5. Test files only, not pushed.

Done: dialog window 900 s and armed again (12f3b0eeba), family switch save names (fded24d68b), shipped CallSites value and `iniDiffOk` reasons (ba31208da5).

Open: release queues 2, 3, 4, 4b, 5 and resortstaff still refuse on `Clouded.StaleRestore` and `Clouded.OlderPage` until the final ini is pinned. `release-1-matrix-ea.json` not touched.

## Camera away (12-31, built; no game run)

Camera within 456 m loads a clouded lot again (docs/1007). New step `camera_away {lot}` (`tools/harness/camera-pose.ts`, which also holds `farPoses` / `clearOfLot` for `save-matrix.ts`): reads the lot centre from `lot_objects`, tries poses 700 m out inside the map, and ends `FAIL: hollow repro:` unless the read-back `pos` and `target` are both 600 m or more away.

Step numbers count from 1.

| repro | `camera_away` at | lot-out assert |
|---|---|---|
| clouded-lot-repair-older-sv | 18, 27 (before re-cloud 19, 28) | 33, `clouded=1`, save at 34 |
| clouded-lot-repair-save-mid-sv | 18, 27 (before re-cloud 19, 28) | 35, `clouded=1`, save at 36 |
| clouded-damaged-page-copy-sv | 16 (before re-cloud 17) | 21, `clouded=1`, save at 22 |
| recloud-marker-last-sv | 11, 14 (before re-cloud 12, 15) | log counts, unchanged |
| family-switch-picker-yes-save-sv | 18 (before re-cloud 19) | step 29 `RcIsOut`, now with `hollow`, save at 30 |
| family-switch-et-yes-sv | 18 (before re-cloud 19) | steps 21 and 32 `RcIsOut`, both with `hollow` (the new home, before and after the switch), save at 37; step 34 requires the member count kept before the switch |

`save-own-*` stays as is (decided): the save is meant to load the work lot (docs/1070), and the queue requires `out=[1-9]\d* lot-out=0`.

Not verified: no game run, so the `camera` read-back, a kept pose for these lots and the `clouded=1` answer at those steps are unproven. `queue.ts --dry-run` of the 1228 family-switch, page-copy and repair-page queues exits 2 on `test-audit.ts` findings (`dialog_expect` 1800 s, one shared save name in page-copy) that this change does not touch.
