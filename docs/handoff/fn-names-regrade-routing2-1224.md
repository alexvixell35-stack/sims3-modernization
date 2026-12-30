# Routing re-grade, second half: stopped before row 1 (2026-12-24)

- Routing is stopped on Rodney's request: 0 of 293 rows graded (586 rows checked; this half starts at 0x62D670). Next row: the first one.
- A scan of the exe bytes found an own string that is not a build path in 9 functions: 0x64E5E0, 0x652BF0, 0x657BC0, 0x6663C0, 0x667A30, 0x667A90, 0x668820, 0x66BBD0, 0x67DC50. Some are only buffer tags and may still fail. The other functions can only get a name from a game test in the docs. No body was read for grading.
- Local tools: `game-copy/ghidra-names-a/work/regrade2/` (`scan.py`, `refs.py`, `show.py`, `order.json`).
