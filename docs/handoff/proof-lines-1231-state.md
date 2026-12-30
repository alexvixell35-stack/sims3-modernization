# proof-lines-1231: verified, ready for gate and fold

Table of lines: proof-lines-1231.md. Nothing run in game, no gate, no selftest-all, not pushed.

Commits: 939f2efe21 (part two B lines), 6283a4905e (far NPCs not counted in route cross; `CbRulesLine` moved below the originals), e7db6b48d9 (two stale tests).

Verified 2026-12-31: ts3fixes build rc=0; cloudedcensusflags, keepkinds, cloudedcensus, epcensus, namedwarphold, visitorcount, recloud, recloudtrigger, rhcloud, cloudedini, rhquery all rc=0. cloudedcensus `--quick` fails (rc=1) with the `CbDiag(line)` rules line removed; restored.

cloudedini / rhquery failed only on this lane's older base: stale test anchors, fixed upstream (33c223a5f8, 7c9ec8fd22), passing on 7c9ec8fd22 and clouding-final 811e6d6e23. No product fault.

No decision changed: the B lines only count and log; `!far` is in the count argument only. `RtPfCross` adds one switch read and an `IsRouting` read per kept non-household Sim in the trigger pass.

Open: the cloudedcensus wiring check does not cover the part two B lines (939f2efe21).
