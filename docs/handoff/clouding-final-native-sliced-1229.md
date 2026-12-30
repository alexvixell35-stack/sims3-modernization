# clouding-final: native-sliced merge (2026-12-29)

Merged `71a5ff6990` (bugfix/native-sliced-review-1229) into merge/clouding-final-1229 after managed-save (`6c63bcc810`).
Only PLAN.md and docs/51 conflicted (both sides kept; one stray `|||||||` marker and its repeated line removed).
Step 1 (`24c98268f`): household exemption unchanged; sites.json rows and one regexCases key.

Checks: ts3fixes + ts3agent build for 1.67 and EA 1.69, ts3native Steam asi and EA asi (/DTS3A_TABLE) compile;
saveguard, savebarrier, savekept, householdexempt pass; `selftest.exe --clouded` passes.
Full selftest.exe: passes in some runs; flaked on clouded-test.h:933 (page file open) and on the
saveslim-test.h tmp-file-gone assert (that file is changed by this merge: check before the gate).
Each run had its own TMP/TEMP.

Left: merge native-stale (fresh agent), born and save branches per the brief, then gate (selftest-all --full, mutants).
No builds registered. `ts3fixes.package.trip-hold-port-1228b-ea169` is lost (sha df32bfd9...): rebuild from
2e6c8317a7c6 (on dev) for EA 1.69 under a new registered name and repin.
