# dryrun-crash-guards-1226
Done: tools/harness/live-read.ts (+self-check, SLOW), gate-check.ts saves failed dry-run output, queue.ts guards dry-run reads.
Not run: selftest-all, gate-check, mutants (a slot and a game queue were running). Not pushed.
Unproven: the v037final4 crash cause; next failure leaves probe-out/gate/<branch>.<queue>.dryrun.log.
