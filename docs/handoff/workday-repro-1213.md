# Handoff: workday-repro-1213 (WIP, stopped at the context cap)

Question: does a save written with lots unloaded load again on EA 1.69? Job A (files from the other laptop) is dropped.

Written: harness step `keep_save` (scratch-files.ts, repro.ts, reach-check.ts; fails as hollow without a new .nhd over
1 MB, copies the save with sha256 to probe-out/workday-repro-1213), repros `workday-resave-sv` (B) and
`workday-resave-sv-off` (C), queue `tools/harness/queues/workday-repro-1213-ea.json`. No set built, game not started.
The output of the self-test and of the first dry run was not read.

Open:
1. Queue: replace `int1212e-savediag-ea169` with `int1212e-ea169`, remove the `^savediag: ` rule (logRequire of both jobs
   and regexCases), change the version rule to `^ts3native 0\.36\.\d+-int1212e[\w-]* ` (and its cases), fix the note.
2. Run `scratch-files.ts --self-test`, the dry run with TS3_LAUNCH=ea, then selftest-all.
3. keep_save compares with the start of the repro run, not of the single save; delete_scratch removes old files first.
4. rc=-21 is forbidden in B, but EA runs of 1212c had such lines too: B can FAIL on it although every save loads.
   The load answer is the repro verdict. Not proven: that Baseline-SV gets a non-empty defer list here.
5. Not checked: the backup before the run.
