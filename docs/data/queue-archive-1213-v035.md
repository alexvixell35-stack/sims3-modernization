# Queue archive 2026-12-13 (release/v035)

Twelve queues that the v0.3.5 gate picked and that could not pass their dry run on the EA laptop, because the packages they pin are not there. All are replaced; none is needed for v0.3.5. Same rule as docs/data/queue-archive-1212.md (merge/integration-1212e): a queue must pass its dry run again before it moves back.

| queue | why the gate picked it | why it is archived |
|---|---|---|
| rc-v034-1211c-final | names the repro vhomefadewalk-force, changed in v0.3.5 | v0.3.4 release candidate, v0.3.4 was published 2026-12-11 |
| rc-v034-1211c-fixes | same | same |
| rc-v034-onswitch-1211 | same | same |
| rc-v034-onswitch-ea | same | same |
| rc-v034-onswitch-ea-vhome-rerun1-1211 | same | same |
| rc-v034-onswitch-ea-vhome-rerun2-1211 | same | same |
| rc-v034-onswitch-ea-vhome-rerun3-1211 | same | same |
| wishcontent-1207 | came in with PR #1013 | pins the rewind-clouded-1207 packages; its repro wishcontent-check runs in release-verify-v035-rc1-ea |
| bgr-1212c, bgt-1212c, bgtrate-1212 | came in with PRs #1079 and #1078 | pin the contributor's packages (rewind-clouded-1207, bgr-1212c, bgt-1212c), which no machine here has; ui-buffgridtick and ui-buffgridreuse run in release-onswitch-v035-rc1-ea |
| hpause-1212b | came in with PR #1075 | pins the contributor's packages; the change is harness only and has its own self-check |

`v035-school-1213` is not archived: it is marked `"edition": "steam"`. The gate on an EA machine leaves such a queue out, the gate on a Steam machine still needs it.

The repro vhomefadewalk-force runs again in release-onswitch-v035-rc1-ea.
