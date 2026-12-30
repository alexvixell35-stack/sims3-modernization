# fix-ledger rows with a too-wide base (read-only list, 2026-12-24)

No row was changed. Proposed base = `fixStart` (tools/harness/propagate.ts), computed from the local reflog on the EA laptop. Review each before editing: a base that is too narrow loses a needed skip or propagation.
Files = files in base..commit (of them native/ and mods/). "sig" = row has a `fixed` signature, so skip-fixed.ts can void a job with it.

## Check before changing rows 252, 255, 258, 261

Do not change these four to the proposed base without checking what it cuts out. The commits below the proposed base may be unmerged lane code that no ledger row covers, so a line would then get the fix without the code it needs.

- Row 252 [verified]: the time-statue native fix a452ac170 (and 704396a69, version and handoff) is in the present base..commit range, below the proposed base 9e58c842c, not in master and in no ledger row.
- Row 258 [verified]: the claims-tied code 0e6eddb9a and 18edb90cc (mods/ts3fixes) is in the present range, below the proposed base e68c5b038, not in master and in no ledger row.
- Rows 255 and 261 [inferred]: the same risk; the commits below their proposed bases were not checked one by one.
- [verified] The table was computed before fixStart refused moved branches. Rerun on 2026-12-25, rows 252 and 255 are now refused (their branch was reset after creation); 258 and 261 still give the proposed base.


| line | branch | commit | kind | sig | present base (files) | proposed base (files) |
|---|---|---|---|---|---|---|
| 159 | bugfix/ids-ep-venue-exempt-1209 | 3a26c4506 | game | no | 4732ee5bd (903/258) | 35ec6dabc (10/3) |
| 252 | bugfix/gapa2-timestatue5-1220 | 7539e3a9c | game | no | 8acb72f16 (2127/441) | 9e58c842c (18/1) |
| 254 | bugfix/chain-audit-lane-builds-1221 | dcde2a928 | harness | no | cfcd76786 (166/0) | c24905ed4 (5/0) |
| 255 | bugfix/gap2-faraway14-1221 | 7689d3859 | game | no | 8acb72f16 (2146/442) | 5f0c00592 (8/2) |
| 258 | bugfix/claims-tied-fix-1223 | b6ce69256 | game | no | 8acb72f16 (2166/443) | e68c5b038 (12/6) |
| 260 | bugfix/gap2-faraway-fix-1223 | 16d37f697 | harness | no | 8acb72f16 (2157/442) | a52b4598b (2/0) |
| 261 | bugfix/buff-carry-fix2-1223 | 50a797763 | game | no | 8acb72f16 (2221/444) | 593632e87 (13/4) |
| 265 | bugfix/epvenue-slice-fix-1223 | 9b2d889d5 | harness | no | 8acb72f16 (2146/441) | 7bcf4c105 (3/0) |
| 266 | bugfix/epvenue-slice-fix-1223 | 9ce360bd5 | harness | no | 8acb72f16 (2146/441) | 9b2d889d5 (2/0) |

## Cannot tell (192), not judged

| line | branch | why |
|---|---|---|
| 5 | bugfix/store-census-hold-1205 | no reflog entry for the creation of a local branch of that name |
| 6 | bugfix/npchome-hhborn-1205 | no reflog entry for the creation of a local branch of that name |
| 7 | bugfix/npchome-roundtrip-1205 | no reflog entry for the creation of a local branch of that name |
| 8 | bugfix/born-repro-1205 | no reflog entry for the creation of a local branch of that name |
| 9 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 10 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 11 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 12 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 13 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 14 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 15 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 16 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 17 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 18 | bugfix/tomb-replay-target-1205 | no reflog entry for the creation of a local branch of that name |
| 19 | bugfix/tomb-replay-target-1205 | no reflog entry for the creation of a local branch of that name |
| 20 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 21 | bugfix/ol-roundtrip-row-1205 | no reflog entry for the creation of a local branch of that name |
| 22 | bugfix/bp-publicroom-born-1205 | no reflog entry for the creation of a local branch of that name |
| 23 | bugfix/rhaway-integ-1205 | no reflog entry for the creation of a local branch of that name |
| 24 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 25 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 26 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 27 | bugfix/rewind-load-after-snap-1206 | no reflog entry for the creation of a local branch of that name |
| 28 | bugfix/rewind-load-after-snap-1206 | no reflog entry for the creation of a local branch of that name |
| 29 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 30 | bugfix/reload-in-hidden-beside-1206 | no reflog entry for the creation of a local branch of that name |
| 31 | bugfix/reload-in-hidden-beside-1206 | no reflog entry for the creation of a local branch of that name |
| 32 | bugfix/roundtrip-wait-checks-1206 | no reflog entry for the creation of a local branch of that name |
| 33 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 34 | bugfix/weatherstone-kept-late-1206 | no reflog entry for the creation of a local branch of that name |
| 35 | feature/spawner-handling-1206 | no reflog entry for the creation of a local branch of that name |
| 36 | gaps/clouded-integ-1205c | no reflog entry for the creation of a local branch of that name |
| 37 | bugfix/rewind-gui-objects-1206 | no reflog entry for the creation of a local branch of that name |
| 38 | bugfix/rewind-tool-access-1206 | no reflog entry for the creation of a local branch of that name |
| 39 | bugfix/npchome-desim-repro-1206 | no reflog entry for the creation of a local branch of that name |
| 40 | bugfix/recloud-npc-pick-1206 | no reflog entry for the creation of a local branch of that name |
| 41 | bugfix/hhplan-far-lot-1206 | no reflog entry for the creation of a local branch of that name |
| 42 | bugfix/laned-alarm-lot-1206 | no reflog entry for the creation of a local branch of that name |
| 43 | bugfix/rewind-gui-game-1206 | no reflog entry for the creation of a local branch of that name |
| 44 | bugfix/careers-reload-1206 | no reflog entry for the creation of a local branch of that name |
| 45 | bugfix/ol-roundtrip-1206 | no reflog entry for the creation of a local branch of that name |
| 46 | bugfix/bp-roundtrip-1206 | no reflog entry for the creation of a local branch of that name |
| 47 | bugfix/recloud-vfx-1206 | no reflog entry for the creation of a local branch of that name |
| 48 | bugfix/rewind-resume-1206 | no reflog entry for the creation of a local branch of that name |
| 49 | bugfix/bp-roundtrip2-1206 | no reflog entry for the creation of a local branch of that name |
| 50 | feature/clouded-objdiff-1206 | no reflog entry for the creation of a local branch of that name |
| 51 | feature/reap-watchers-1206 | no reflog entry for the creation of a local branch of that name |
| 52 | bugfix/careers-reload2-1206 | no reflog entry for the creation of a local branch of that name |
| 53 | bugfix/hooks-urnstone-1206 | no reflog entry for the creation of a local branch of that name |
| 54 | bugfix/born-fill-stuck-1206 | no reflog entry for the creation of a local branch of that name |
| 55 | bugfix/recloud-houseboat-1206 | no reflog entry for the creation of a local branch of that name |
| 56 | bugfix/recloud-orphan-fx-1206 | no reflog entry for the creation of a local branch of that name |
| 57 | bugfix/rhaway-sp-1206 | no reflog entry for the creation of a local branch of that name |
| 58 | bugfix/pagein-extra-fx-1206 | no reflog entry for the creation of a local branch of that name |
| 59 | bugfix/rewind-freed-region-1206 | no reflog entry for the creation of a local branch of that name |
| 60 | bugfix/ol-pagein-differs-1206 | no reflog entry for the creation of a local branch of that name |
| 61 | bugfix/bp-worldview-1206 | no reflog entry for the creation of a local branch of that name |
| 62 | bugfix/ol-pagein-differs-1206 | no reflog entry for the creation of a local branch of that name |
| 63 | bugfix/clouded-lotstream-compat-1206 | no reflog entry for the creation of a local branch of that name |
| 64 | feature/clouded-imposter-veto-1206 | no reflog entry for the creation of a local branch of that name |
| 65 | bugfix/bp-differs-named-1206 | no reflog entry for the creation of a local branch of that name |
| 66 | bugfix/bp-differs-cause-1206 | no reflog entry for the creation of a local branch of that name |
| 67 | bugfix/clouded-fx-jig-rules-1207 | no reflog entry for the creation of a local branch of that name |
| 68 | bugfix/bp-tree-drop-diag-1207 | no reflog entry for the creation of a local branch of that name |
| 69 | bugfix/d4-sv-s9-1207 | no reflog entry for the creation of a local branch of that name |
| 70 | bugfix/ol-fxjig-1207 | no reflog entry for the creation of a local branch of that name |
| 71 | bugfix/ol-leftovers-1207 | no reflog entry for the creation of a local branch of that name |
| 72 | feature/clouded-spawn-gate-1207 | no reflog entry for the creation of a local branch of that name |
| 73 | bugfix/bp-tree-drop-writer-lot-1207 | no reflog entry for the creation of a local branch of that name |
| 74 | feature/clouded-spawn-gate-1207 | no reflog entry for the creation of a local branch of that name |
| 75 | bugfix/ol-rerun1-1207 | no reflog entry for the creation of a local branch of that name |
| 76 | bugfix/bp-tree-native-ids-1207 | no reflog entry for the creation of a local branch of that name |
| 77 | feature/spawngate-repro-1207 | no reflog entry for the creation of a local branch of that name |
| 78 | feature/spawngate-repro-1207 | no reflog entry for the creation of a local branch of that name |
| 79 | bugfix/bp-tree-watch-1207 | no reflog entry for the creation of a local branch of that name |
| 80 | bugfix/clouded-native-guard-1207 | no reflog entry for the creation of a local branch of that name |
| 81 | feature/spawngate-repro-1207 | no reflog entry for the creation of a local branch of that name |
| 82 | bugfix/recloud-dropborn-fx-1207 | no reflog entry for the creation of a local branch of that name |
| 83 | bugfix/bp-tree-watch-1207 | no reflog entry for the creation of a local branch of that name |
| 84 | bugfix/recloud-sliced-1207 | no reflog entry for the creation of a local branch of that name |
| 85 | bugfix/recloud-sliced-1207 | no reflog entry for the creation of a local branch of that name |
| 86 | bugfix/bp-tree-drop-who-1207 | no reflog entry for the creation of a local branch of that name |
| 87 | bugfix/recloud-sliced-1207 | no reflog entry for the creation of a local branch of that name |
| 88 | bugfix/recloud-sliced-1207 | no reflog entry for the creation of a local branch of that name |
| 89 | bugfix/pagein-cost-1207 | no reflog entry for the creation of a local branch of that name |
| 90 | bugfix/bp-tree-drop-who-1207 | no reflog entry for the creation of a local branch of that name |
| 91 | bugfix/recloud-sliced-1207 | no reflog entry for the creation of a local branch of that name |
| 94 | bugfix/recloud-slice-outside-1207 | no reflog entry for the creation of a local branch of that name |
| 95 | bugfix/lever1-h8-teleport-1207 | no reflog entry for the creation of a local branch of that name |
| 96 | bugfix/sliced-activated-path-1207 | no reflog entry for the creation of a local branch of that name |
| 97 | bugfix/junkyard-wbd-replay-1207 | no reflog entry for the creation of a local branch of that name |
| 98 | feature/clouded-teleport-gate-1207 | no reflog entry for the creation of a local branch of that name |
| 99 | bugfix/junkpile-fx-1207 | no reflog entry for the creation of a local branch of that name |
| 100 | bugfix/clouded-create-slice-1207 | no reflog entry for the creation of a local branch of that name |
| 101 | bugfix/clouded-tpgate-repro-1208 | no reflog entry for the creation of a local branch of that name |
| 102 | bugfix/bornscript-r1c-checks-1208 | no reflog entry for the creation of a local branch of that name |
| 103 | bugfix/r2-p2-fiber-1208 | no reflog entry for the creation of a local branch of that name |
| 104 | bugfix/cpark-recloud-census-1208 | no reflog entry for the creation of a local branch of that name |
| 105 | bugfix/rivervue-play-1208 | no reflog entry for the creation of a local branch of that name |
| 106 | bugfix/bornscript-differs-1208 | no reflog entry for the creation of a local branch of that name |
| 107 | feature/saveload-born-cloud-1208 | no reflog entry for the creation of a local branch of that name |
| 108 | bugfix/census-objdiff-identity-1208 | no reflog entry for the creation of a local branch of that name |
| 109 | feature/saveload-born-cloud-1208 | no reflog entry for the creation of a local branch of that name |
| 110 | feature/recloud-identity-1208 | no reflog entry for the creation of a local branch of that name |
| 111 | bugfix/recloud-fx-onlist-1208 | no reflog entry for the creation of a local branch of that name |
| 112 | bugfix/preload-ring-gate-1208 | no reflog entry for the creation of a local branch of that name |
| 113 | bugfix/preload-ring-gate-1208 | no reflog entry for the creation of a local branch of that name |
| 114 | perf/s1b-tpgate-1208 | no reflog entry for the creation of a local branch of that name |
| 115 | perf/s1a-venues-spawngate-1208 | no reflog entry for the creation of a local branch of that name |
| 116 | perf/s4-saveload-groups-1208 | no reflog entry for the creation of a local branch of that name |
| 117 | feature/native-destroy-record-1208 | no reflog entry for the creation of a local branch of that name |
| 118 | perf/s4-saveload-groups-1208 | no reflog entry for the creation of a local branch of that name |
| 119 | perf/n1-clouded-index-1208 | no reflog entry for the creation of a local branch of that name |
| 120 | bugfix/tpgate-r1f-1208 | no reflog entry for the creation of a local branch of that name |
| 121 | perf/s3-pagein-dedupe-r1-1208 | no reflog entry for the creation of a local branch of that name |
| 122 | perf/s3-pagein-dedupe-r2-1208 | no reflog entry for the creation of a local branch of that name |
| 123 | bugfix/spawngate-differs-1208 | no reflog entry for the creation of a local branch of that name |
| 124 | perf/s2-scans-1208 | no reflog entry for the creation of a local branch of that name |
| 125 | perf/n2-lot-journal-1208 | no reflog entry for the creation of a local branch of that name |
| 126 | test/clouding-gates-1208 | no reflog entry for the creation of a local branch of that name |
| 127 | bugfix/bp-recloud-start-1208 | no reflog entry for the creation of a local branch of that name |
| 128 | bugfix/proxy-r1f-1208 | no reflog entry for the creation of a local branch of that name |
| 129 | perf/s1a-venues-spawngate-1208 | no reflog entry for the creation of a local branch of that name |
| 130 | bugfix/venue-wbd-extra-1208 | no reflog entry for the creation of a local branch of that name |
| 131 | feature/clouded-arrive-1208 | no reflog entry for the creation of a local branch of that name |
| 132 | bugfix/rhhh-r1f-1208 | no reflog entry for the creation of a local branch of that name |
| 133 | perf/s2-scans-1208 | no reflog entry for the creation of a local branch of that name |
| 134 | bugfix/flush-settle-perlot-1208 | no reflog entry for the creation of a local branch of that name |
| 135 | bugfix/r1f-batch2-1208 | no reflog entry for the creation of a local branch of that name |
| 136 | merge/clouded-cost-1208 | no reflog entry for the creation of a local branch of that name |
| 137 | bugfix/apply-before-tuning-1208 | no reflog entry for the creation of a local branch of that name |
| 138 | bugfix/r1f-batch3-1208 | no reflog entry for the creation of a local branch of that name |
| 139 | test/clouding-state-1208 | no reflog entry for the creation of a local branch of that name |
| 140 | test/clouding-state-1208 | no reflog entry for the creation of a local branch of that name |
| 141 | bugfix/cost-principle-crash-1208 | no reflog entry for the creation of a local branch of that name |
| 145 | bugfix/principle-refused-1208 | no reflog entry for the creation of a local branch of that name |
| 146 | bugfix/principle-3of3-1208 | no reflog entry for the creation of a local branch of that name |
| 147 | bugfix/principle-3of3-1208 | no reflog entry for the creation of a local branch of that name |
| 148 | merge/clouded-cost-1208j | no reflog entry for the creation of a local branch of that name |
| 149 | bugfix/arrive-ids-1208 | no reflog entry for the creation of a local branch of that name |
| 150 | bugfix/treedrop-b-hollow-1208 | no reflog entry for the creation of a local branch of that name |
| 151 | bugfix/bp-treedrop-missing-1208 | no reflog entry for the creation of a local branch of that name |
| 152 | bugfix/meteor-roundtrip-1208 | no reflog entry for the creation of a local branch of that name |
| 153 | feature/recloud-catchup-1208 | no reflog entry for the creation of a local branch of that name |
| 154 | merge/clouded-cost-1208k | no reflog entry for the creation of a local branch of that name |
| 155 | bugfix/ol-static-crash-1208 | no reflog entry for the creation of a local branch of that name |
| 156 | merge/clouded-cost-1208 | no reflog entry for the creation of a local branch of that name |
| 157 | bugfix/tpgate-proxy-1208 | no reflog entry for the creation of a local branch of that name |
| 158 | bugfix/careers-rhhh-1209 | no reflog entry for the creation of a local branch of that name |
| 160 | bugfix/bornurn-lever1c-1209 | no reflog entry for the creation of a local branch of that name |
| 161 | bugfix/lever1c-rest-1209 | no reflog entry for the creation of a local branch of that name |
| 162 | merge/clouded-cost-1208n | no reflog entry for the creation of a local branch of that name |
| 163 | bugfix/holdersr2-1209 | no reflog entry for the creation of a local branch of that name |
| 164 | feature/desim-reinstate-1209 | no reflog entry for the creation of a local branch of that name |
| 165 | feature/desim-reinstate-1209 | no reflog entry for the creation of a local branch of that name |
| 166 | bugfix/hhplan-1209 | no reflog entry for the creation of a local branch of that name |
| 167 | feature/careers-park-all-1209 | no reflog entry for the creation of a local branch of that name |
| 168 | feature/careers-park-all-1209 | no reflog entry for the creation of a local branch of that name |
| 169 | bugfix/l1-sv-1209 | no reflog entry for the creation of a local branch of that name |
| 170 | bugfix/l3-ids-1209 | no reflog entry for the creation of a local branch of that name |
| 171 | bugfix/modplaced-desimfar-1209 | no reflog entry for the creation of a local branch of that name |
| 172 | feature/careers-park-all-1209 | no reflog entry for the creation of a local branch of that name |
| 173 | bugfix/spawner-s9-1209 | no reflog entry for the creation of a local branch of that name |
| 174 | feature/clouded-saveload-source-1209 | no reflog entry for the creation of a local branch of that name |
| 175 | feature/careers-park-all-1209 | no reflog entry for the creation of a local branch of that name |
| 176 | feature/careers-park-all-1209 | no reflog entry for the creation of a local branch of that name |
| 177 | bugfix/arrive-hhdest-1209 | no reflog entry for the creation of a local branch of that name |
| 178 | bugfix/rerun-round-1209 | no reflog entry for the creation of a local branch of that name |
| 179 | feature/clouded-offload-1209 | no reflog entry for the creation of a local branch of that name |
| 180 | feature/clouded-jit-warm-1209 | no reflog entry for the creation of a local branch of that name |
| 181 | bugfix/rerun-open-1209 | no reflog entry for the creation of a local branch of that name |
| 182 | bugfix/careers-1208o-1209 | no reflog entry for the creation of a local branch of that name |
| 183 | feature/clouded-offload-1209 | no reflog entry for the creation of a local branch of that name |
| 184 | feature/clouded-jit-warm-1209 | no reflog entry for the creation of a local branch of that name |
| 185 | bugfix/ghost-lost-1209 | no reflog entry for the creation of a local branch of that name |
| 186 | bugfix/careers-1208o-1209 | no reflog entry for the creation of a local branch of that name |
| 187 | bugfix/rerun-tail-1209 | no reflog entry for the creation of a local branch of that name |
| 188 | bugfix/clouded-1209f-fixes-1210 | no reflog entry for the creation of a local branch of that name |
| 189 | bugfix/clouded-1209f-fixes-1210 | no reflog entry for the creation of a local branch of that name |
| 190 | bugfix/clouded-1209f-fixes-1210 | no reflog entry for the creation of a local branch of that name |
| 191 | bugfix/careers-settle-1208x-1211 | no reflog entry for the creation of a local branch of that name |
| 192 | bugfix/stairnear-repro-1211 | no reflog entry for the creation of a local branch of that name |
| 221 | bugfix/gotoworkstale-school-1213 | no reflog entry for the creation of a local branch of that name |
| 223 | post/tendclip-1211 | no reflog entry for the creation of a local branch of that name |
| 224 | post/sfwguard-1211 | no reflog entry for the creation of a local branch of that name |
| 225 | post/preplancbgreet-1210 | no reflog entry for the creation of a local branch of that name |
| 226 | post/readyowndone-1210 | no reflog entry for the creation of a local branch of that name |
| 228 | bugfix/gotoworkstale-school-1213 | no reflog entry for the creation of a local branch of that name |
| 229 | release/v035 | merge commit(s) after 58bc891e3 bring in other work |
| 231 | release/v035 | merge commit(s) after beed547b0 bring in other work |
| 233 | bugfix/v035-saves-1214 | merge commit(s) after 427ceb565 bring in other work |
| 256 | bugfix/buff-carry-fix-1223 | merge commit(s) after 6ca6ce0a3 bring in other work |

## Another row's commit inside base..commit (105), rough proposal

Proposed base = the newest commit in the range that is a ledger row of another branch. Weaker than the first table: it may be merged-in work or an earlier part of the same fix (then the present base stays right).

| line | branch | commit | kind | sig | present base (files) | proposed base (files) |
|---|---|---|---|---|---|---|
| 7 | bugfix/npchome-roundtrip-1205 | 4341c26ae | game | no | 04d92d663 (284) | 6b53d70d2 (230) |
| 8 | bugfix/born-repro-1205 | 9a2876c63 | harness | no | 04d92d663 (284) | 6b53d70d2 (230) |
| 25 | gaps/clouded-integ-1205c | eac45eadd | harness | no | 41eb20ac8 (152) | 2aaad27e8 (40) |
| 28 | bugfix/rewind-load-after-snap-1206 | 36c252e86 | harness | no | 41eb20ac8 (159) | bdb4ed2b3 (12) |
| 29 | gaps/clouded-integ-1205c | 5a40983e6 | harness | no | 41eb20ac8 (160) | 36c252e86 (4) |
| 30 | bugfix/reload-in-hidden-beside-1206 | 31cce82bf | game | no | 41eb20ac8 (160) | 5a40983e6 (5) |
| 31 | bugfix/reload-in-hidden-beside-1206 | 102b9bd4c | game | no | 41eb20ac8 (160) | 5a40983e6 (5) |
| 32 | bugfix/roundtrip-wait-checks-1206 | 88a818f59 | game | no | 41eb20ac8 (164) | 102b9bd4c (10) |
| 33 | gaps/clouded-integ-1205c | 8fdcac456 | harness | no | 41eb20ac8 (167) | cfd6fef90 (3) |
| 37 | bugfix/rewind-gui-objects-1206 | eca5ece0b | harness | no | 41eb20ac8 (171) | 5bf80b574 (14) |
| 38 | bugfix/rewind-tool-access-1206 | ce94d3afd | harness | no | 41eb20ac8 (171) | eca5ece0b (10) |
| 39 | bugfix/npchome-desim-repro-1206 | d3b2c30f4 | harness | no | 41eb20ac8 (171) | ce94d3afd (3) |
| 40 | bugfix/recloud-npc-pick-1206 | 9b6a298db | harness | no | 41eb20ac8 (171) | ce94d3afd (4) |
| 41 | bugfix/hhplan-far-lot-1206 | bec3653f3 | harness | no | 41eb20ac8 (171) | ce94d3afd (3) |
| 42 | bugfix/laned-alarm-lot-1206 | 162d15190 | harness | no | 41eb20ac8 (171) | ce94d3afd (5) |
| 43 | bugfix/rewind-gui-game-1206 | 0a0b64cfa | harness | no | 41eb20ac8 (171) | ce94d3afd (8) |
| 44 | bugfix/careers-reload-1206 | e1096f66c | game | no | 41eb20ac8 (173) | 0a0b64cfa (5) |
| 48 | bugfix/rewind-resume-1206 | 46e3287c1 | harness | no | 41eb20ac8 (171) | 0a0b64cfa (3) |
| 49 | bugfix/bp-roundtrip2-1206 | 2af18285d | game | no | 41eb20ac8 (173) | b8b1b48a2 (5) |
| 50 | feature/clouded-objdiff-1206 | efc639161 | game | no | 4c0f340a5 (187) | 2af18285d (36) |
| 51 | feature/reap-watchers-1206 | a3c22af57 | harness | no | 4c0f340a5 (198) | efc639161 (27) |
| 53 | bugfix/hooks-urnstone-1206 | bb4dc004d | game | no | 4c0f340a5 (195) | efc639161 (24) |
| 55 | bugfix/recloud-houseboat-1206 | b3f4cfc92 | game | no | 4c0f340a5 (200) | bb4dc004d (17) |
| 56 | bugfix/recloud-orphan-fx-1206 | e66413326 | game | no | 4c0f340a5 (202) | b3f4cfc92 (13) |
| 57 | bugfix/rhaway-sp-1206 | 7c9cbdf99 | game | no | 4c0f340a5 (202) | e66413326 (4) |
| 58 | bugfix/pagein-extra-fx-1206 | d1e5c9931 | game | no | 4c0f340a5 (206) | 7c9cbdf99 (13) |
| 59 | bugfix/rewind-freed-region-1206 | a264faea7 | harness | no | 4c0f340a5 (204) | 7c9cbdf99 (12) |
| 60 | bugfix/ol-pagein-differs-1206 | d452f5222 | game | no | 4c0f340a5 (212) | a264faea7 (19) |
| 61 | bugfix/bp-worldview-1206 | 30f055bab | game | no | 4c0f340a5 (213) | d452f5222 (6) |
| 62 | bugfix/ol-pagein-differs-1206 | 58e952486 | game | no | 4c0f340a5 (213) | a264faea7 (20) |
| 63 | bugfix/clouded-lotstream-compat-1206 | 42c39e99d | game | no | 4c0f340a5 (215) | a264faea7 (26) |
| 64 | feature/clouded-imposter-veto-1206 | 76eea8eb5 | game | no | 4c0f340a5 (217) | a264faea7 (29) |
| 65 | bugfix/bp-differs-named-1206 | 0d7165db2 | game | no | 4c0f340a5 (214) | 30f055bab (4) |
| 66 | bugfix/bp-differs-cause-1206 | 585142931 | game | no | 4c0f340a5 (216) | 0d7165db2 (7) |
| 68 | bugfix/bp-tree-drop-diag-1207 | e40e8f935 | game | no | 6834d4a5b (26) | 585142931 (15) |
| 74 | feature/clouded-spawn-gate-1207 | 4b5a59bd2 | feature | no | e952d16c6 (15) | 6e3da37bb (17) |
| 76 | bugfix/bp-tree-native-ids-1207 | 80362887c | game | no | 60782e8c5 (18) | 3a1a68c76 (46) |
| 80 | bugfix/clouded-native-guard-1207 | a2d23a515 | game | no | 4c0f340a5 (244) | 81a70e8e9 (38) |
| 82 | bugfix/recloud-dropborn-fx-1207 | 4293797cc | ours | no | 302dcfbab (41) | a2d23a515 (8) |
| 83 | bugfix/bp-tree-watch-1207 | 38d5206b2 | harness | no | efc76510e (7) | 302dcfbab (58) |
| 91 | bugfix/recloud-sliced-1207 | 0286e0c65 | game | no | 4c0f340a5 (249) | 4293797cc (24) |
| 95 | bugfix/lever1-h8-teleport-1207 | dc6daffdb | game | no | c22ee8295 (589) | 0286e0c65 (394) |
| 96 | bugfix/sliced-activated-path-1207 | 567bde8e8 | game | no | c22ee8295 (615) | 0286e0c65 (424) |
| 97 | bugfix/junkyard-wbd-replay-1207 | c2ab466d9 | game | no | c22ee8295 (590) | dc6daffdb (29) |
| 98 | feature/clouded-teleport-gate-1207 | da373cfeb | game | no | c22ee8295 (632) | 0286e0c65 (441) |
| 101 | bugfix/clouded-tpgate-repro-1208 | f7cd1cb77 | game | no | c22ee8295 (633) | da373cfeb (3) |
| 102 | bugfix/bornscript-r1c-checks-1208 | 4f10e32a9 | game | no | c81611333 (616) | 2db6224dd (39) |
| 104 | bugfix/cpark-recloud-census-1208 | 92e285f27 | game | no | c22ee8295 (633) | caf8cb9b1 (7) |
| 105 | bugfix/rivervue-play-1208 | a8a67626c | harness | no | c22ee8295 (597) | dc6daffdb (36) |
| 106 | bugfix/bornscript-differs-1208 | 5cb91fa73 | game | no | c81611333 (636) | 4f10e32a9 (24) |
| 107 | feature/saveload-born-cloud-1208 | 4993f45c8 | game | no | c81611333 (658) | 5cb91fa73 (43) |
| 108 | bugfix/census-objdiff-identity-1208 | 75d84c4e0 | game | no | c81611333 (678) | 5cb91fa73 (55) |
| 109 | feature/saveload-born-cloud-1208 | 914b04e98 | game | no | c81611333 (681) | 75d84c4e0 (25) |
| 111 | bugfix/recloud-fx-onlist-1208 | 3e60431c9 | game | no | c22ee8295 (647) | c85865e40 (15) |
| 112 | bugfix/preload-ring-gate-1208 | 493d0ac00 | game | no | c22ee8295 (643) | c85865e40 (13) |
| 113 | bugfix/preload-ring-gate-1208 | c3ac0a9d6 | game | no | c22ee8295 (651) | 3e60431c9 (13) |
| 114 | perf/s1b-tpgate-1208 | 405c1d25b | game | no | c22ee8295 (633) | f7cd1cb77 (11) |
| 115 | perf/s1a-venues-spawngate-1208 | 040968e79 | game | no | c22ee8295 (655) | c3ac0a9d6 (15) |
| 117 | feature/native-destroy-record-1208 | 57414e014 | game | no | c22ee8295 (656) | c3ac0a9d6 (24) |
| 119 | perf/n1-clouded-index-1208 | 57a1e328b | game | no | c22ee8295 (659) | c3ac0a9d6 (20) |
| 120 | bugfix/tpgate-r1f-1208 | 200c45ad6 | game | no | c22ee8295 (634) | 405c1d25b (4) |
| 121 | perf/s3-pagein-dedupe-r1-1208 | cbf3b3a01 | game | no | c81611333 (679) | 75d84c4e0 (11) |
| 122 | perf/s3-pagein-dedupe-r2-1208 | 2aa7b34c4 | game | no | c22ee8295 (656) | c3ac0a9d6 (14) |
| 123 | bugfix/spawngate-differs-1208 | efa8e4891 | game | no | c81611333 (678) | 75d84c4e0 (5) |
| 124 | perf/s2-scans-1208 | fbec3e875 | game | no | c22ee8295 (662) | 57a1e328b (16) |
| 125 | perf/n2-lot-journal-1208 | bbffbffb8 | game | no | c22ee8295 (666) | 57414e014 (22) |
| 129 | perf/s1a-venues-spawngate-1208 | baff819b1 | game | no | c22ee8295 (655) | c3ac0a9d6 (15) |
| 130 | bugfix/venue-wbd-extra-1208 | 58b5c09b2 | game | no | c81611333 (678) | 75d84c4e0 (5) |
| 133 | perf/s2-scans-1208 | 57f0f1cff | game | no | c22ee8295 (663) | 57a1e328b (17) |
| 134 | bugfix/flush-settle-perlot-1208 | 4729dc0e3 | game | no | c22ee8295 (675) | fbec3e875 (52) |
| 136 | merge/clouded-cost-1208 | e7521fbff | game | no | 1c6f44460 (863) | 778a92d28 (23) |
| 137 | bugfix/apply-before-tuning-1208 | 01ca43291 | game | no | c81611333 (684) | 3fb40c3ba (19) |
| 138 | bugfix/r1f-batch3-1208 | 6c866fbb8 | game | no | 1c6f44460 (864) | 01ca43291 (310) |
| 141 | bugfix/cost-principle-crash-1208 | 7fe5f5d86 | game | no | 1c6f44460 (887) | 6c866fbb8 (104) |
| 145 | bugfix/principle-refused-1208 | 1034de114 | harness | no | 4732ee5bd (887) | 7fe5f5d86 (36) |
| 148 | merge/clouded-cost-1208j | f16d1fef9 | game | no | 4732ee5bd (895) | 1034de114 (76) |
| 149 | bugfix/arrive-ids-1208 | 138998395 | game | yes | 4732ee5bd (896) | 1034de114 (78) |
| 151 | bugfix/bp-treedrop-missing-1208 | f63efba2c | game | no | 4732ee5bd (896) | f16d1fef9 (5) |
| 152 | bugfix/meteor-roundtrip-1208 | 258fa4d72 | harness | yes | 4732ee5bd (897) | f16d1fef9 (7) |
| 154 | merge/clouded-cost-1208k | b51664e21 | game | no | bd4563cfe (72) | e48ba5ed8 (70) |
| 155 | bugfix/ol-static-crash-1208 | 8751363af | harness | no | 4732ee5bd (903) | b51664e21 (8) |
| 156 | merge/clouded-cost-1208 | 35ec6dabc | game | no | 4732ee5bd (903) | 8751363af (42) |
| 157 | bugfix/tpgate-proxy-1208 | 25a3482e8 | game | yes | 4732ee5bd (905) | 35ec6dabc (9) |
| 158 | bugfix/careers-rhhh-1209 | 1ecf40e65 | game | yes | 4732ee5bd (906) | 25a3482e8 (4) |
| 160 | bugfix/bornurn-lever1c-1209 | 88965e40e | game | no | 4732ee5bd (908) | 3a26c4506 (62) |
| 161 | bugfix/lever1c-rest-1209 | ed5385c8e | game | yes | 4732ee5bd (909) | 88965e40e (8) |
| 162 | merge/clouded-cost-1208n | 736211c29 | game | no | 4732ee5bd (909) | ed5385c8e (53) |
| 163 | bugfix/holdersr2-1209 | 3ce264a0e | harness | yes | 4732ee5bd (910) | ed5385c8e (4) |
| 166 | bugfix/hhplan-1209 | 801913bba | game | yes | 4732ee5bd (910) | 736211c29 (10) |
| 169 | bugfix/l1-sv-1209 | ca1506eeb | harness | yes | 4732ee5bd (910) | 736211c29 (143) |
| 170 | bugfix/l3-ids-1209 | 82e53c483 | game | yes | 4732ee5bd (910) | 736211c29 (13) |
| 171 | bugfix/modplaced-desimfar-1209 | 719ed4650 | game | yes | 4732ee5bd (910) | 736211c29 (11) |
| 173 | bugfix/spawner-s9-1209 | a71595cd2 | game | yes | 4732ee5bd (910) | 736211c29 (7) |
| 174 | feature/clouded-saveload-source-1209 | c173d02eb | game | no | 4732ee5bd (910) | 736211c29 (16) |
| 176 | feature/careers-park-all-1209 | 8f9da9833 | game | no | 4732ee5bd (915) | 736211c29 (27) |
| 177 | bugfix/arrive-hhdest-1209 | 18aa996f3 | harness | no | 4732ee5bd (942) | c173d02eb (244) |
| 178 | bugfix/rerun-round-1209 | 26dca836f | game | yes | 4732ee5bd (944) | 18aa996f3 (18) |
| 180 | feature/clouded-jit-warm-1209 | e5b919603 | game | no | 4732ee5bd (948) | c173d02eb (255) |
| 181 | bugfix/rerun-open-1209 | 10507bba0 | game | yes | 4732ee5bd (947) | 18aa996f3 (27) |
| 182 | bugfix/careers-1208o-1209 | 4fb9cbb3a | harness | yes | 4732ee5bd (944) | 18aa996f3 (13) |
| 184 | feature/clouded-jit-warm-1209 | 5ebdc322b | game | no | 4732ee5bd (949) | c173d02eb (256) |
| 185 | bugfix/ghost-lost-1209 | 2a55ce065 | game | yes | 4732ee5bd (944) | 18aa996f3 (12) |
| 186 | bugfix/careers-1208o-1209 | 819ba2678 | game | no | 4732ee5bd (944) | 18aa996f3 (14) |
| 187 | bugfix/rerun-tail-1209 | 0914372e8 | game | no | 4732ee5bd (944) | 18aa996f3 (65) |
| 191 | bugfix/careers-settle-1208x-1211 | 9b478d26e | harness | yes | 26516094d (1174) | 80fac2104 (366) |

## Rows with a signature naming a job in a live chain's queue (0), from any group

The signature also needs the same hard step and world, so this is an upper bound. kind harness ignores `base` in the skip check (docs/377, 12-23).



## Gate state of the branch (2026-12-25 00:50 PHT)

Paperwork is in docs/377 "Gate review 2026-12-25". Gate base 604428be5. Slot config: `propbase1.json` in the slot logs folder, not started. Self-tests of propagate.ts and skip-fixed.ts pass; the dry run of route-dest-multileg-1223-rerun1-ea (changed since the base) exits 0.

Left:
- Not done: ts3-rule-reviewer stamp (WARN on a lane, FAIL with --full-timing), mutants of propagate.ts and skip-fixed.ts (needed at the fold), full self-test and gate-check on this head.
- Question: should the four ledger rows get the scope `all` after the gate? They have `propagate-base-1224` now, so nothing is rolled out.
- Rows 252, 255, 258, 261 are unchanged; the check above is still open.
