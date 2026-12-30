# Handoff: re-cloud route refusals (2026-12-13)
Built on dev merge/integration-1212e @7d3a8240c: docs/416 §8. The recloudtrigger selftest passes, 153 mutants killed. Steam compile ok (`TS3_REF_DIR` = game-copy/assemblies).
Left to do:
1. Done: the selftest ran, 254 PASS, 0 FAIL.
2. Commit set and folded into merge/integration-1212e 2026-12-13; fold, build registration and repin belong to the merger (the queue still pins integration-1212d).
3. A variant with kCloudedRecloudRouteCross on, then compare the `recloud-auto: sum` lines.
4. Rabbit-hole workers in `RtNpcHold`: design in docs/416 §8, not built.
