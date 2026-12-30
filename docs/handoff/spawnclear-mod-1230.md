# spawnclear-mod-1230 handoff (branch bugfix/spawnclear-mod-1230, base 5a75c2a711)

Done, one commit each, with test and mutant (cloudedspawngate, cloudedhouseboats, spawnclear-order selftests pass):
- 23e9c7e36a: owed spawn ids taken at the page-out and merged into the page-in clear; space rocks filtered out.
- 1be53c21d4: the page-in clear skips home, active, held and unknown-household lots, with one log line.
- 99a641a43e: born mark clears only after the shell test; unit members in HbMarkUnits after the whole-unit test.
- Stale recloud wiring check fixed (it expected SgClear inside the re-cloud job).

Not changed: the CiOutGate refusal returns (AcRunning, keep register). No fault: every RcOut path runs
CiOutEnd in a finally (CloudedFrozenPageOut.cs:358 and :536), which calls CiLotIn and so CiReattach for a
lot that did not go out. ee8a8feb08 has the same wrapper. [verified by reading]

Open: compile EA and Steam (the mod was not compiled as a whole), build and register both packages
(tools/builds.ts add ... --commit), after checking that chain138 / chain140 are not running
(tools/harness/track.ts status). Re-check that tools/selftest/recloud/run.ts passes (run was started,
result not read at handoff). No selftest-all, gate-check or game run.
