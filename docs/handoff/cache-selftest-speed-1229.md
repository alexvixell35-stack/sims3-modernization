# TestClCacheRandom slow on the first run of a new exe: fixed

Branch bugfix/cache-selftest-speed-1229. Test-only change (clouded-test.h), no product change.

## Cause [verified: temporary counters]
216,000 lot-memo checks make 6,038,700 VirtualQuery calls on the test's fake world. In the first run of a newly
written exe they cost about 63 us each instead of 1.7 us (383 s instead of 12 s, mostly kernel time); the second run
of the same file is normal. Every gate builds a new exe. Why is not proven (inferred: Defender treats the new image
differently).

## Fix
The fake world (lotm, laym, wmm, vec, junk) is one VirtualAlloc block instead of static arrays (image memory).
Same seeds, cases and asserts.

## Measured [verified: selftest.exe with a temporary flag calling only this test, not committed]
| new exe | first run | second run |
| --- | --- | --- |
| static arrays | 364.8 s | 8.4 s |
| VirtualAlloc | 8.4 s | 7.4 s |

216,000 checks, 0 mismatches (strict, duplicate id, nested layer erased, pair index) in all four runs.
A probe after the test, 100,000 VirtualQuery calls on each kind, in the fixed build's first run: image .bss
1.33 and 2.27 us, VirtualAlloc 1.39 and 1.97 us. That process was not slow, so the probe does not compare the two
kinds in a slow process; a probe in a small new exe was fast for both (1.0-1.7 us).

## Game
Not measured in game. TS3W.exe is not a new file for each build, so the slow case is not expected there [inferred].
