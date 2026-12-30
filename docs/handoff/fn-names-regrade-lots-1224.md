# Lots names graded again: handoff (2026-12-24)

Branch `feature/fn-names-regrade-lots-1224`, from `feature/fn-names-collect-1224` (df70ddaf6a). Result: `docs/data/fn-names-regrade-lots.csv`, all 110 rows of the lots list: 4 confirmed (1 of them renamed), 106 unnamed, 0 left.

- **Method:** the exe bytes of all 110 were scanned for own strings (direct and through one constant pointer) and for FNV32 hashes of the exe's strings; the disassembly of each function was read. The scan finds the hash of `SaveGameMetadata`, so it works. Only 4 functions have such evidence.
- **Confirmed:** 0xAAB430, 0xAAB820, 0xAB0BC0, 0xAAEFA0. The blind second namer agrees on all 4 (same model family, disassembly only).
- **Rule 3 not fully kept:** the docs lines were read before the names were committed. The second namer saw none of them.
- **Wrong names in the list:** 0xAAB820 said write, it reads. 0xAAF0F0 (fill and write) only calls 0xAAB820 for that step, so its name was wrong too. No native source or doc uses either name.
- **Unnamed:** most of these names fit the body, but no own string or game test in the docs lines read proves them. Their comments keep the earlier name.
- **Patterns to expect:** direction errors (read / write), and small getters named after what the caller does.
- **Not collected before:** none of the 110 is in another lane file; no conflict with `symbols.csv`.

**Next (not started):** step 4 of the brief, functions called directly by the confirmed lot load, page-in, LOD and save functions. Start with the callees of the confirmed save functions that have own strings: 0xAAEAC0, 0xAAD2A0, 0xAAE950, 0xAAF770.

Local tools: `game-copy/ghidra-names-a/work/regrade-lots/` (`scan.py`, `refs.py`, `asm.py`, `write.py`). Checks: check-docs-code; selftest-all did not run. No process of this lane is alive.
