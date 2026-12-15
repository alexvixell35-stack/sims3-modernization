# Handoff: clouded sweep rewind isolation (2026-12-05)

Branch `feature/clouded-sweep-rewind-1205` = `feature/clouded-sweep-1205` (146e01445) + `feature/rewind-player-baseline-1205`
(b2e03ad1e) merged, then the rewind isolation (docs/370 §81.2, ledger §677). Harness only, nothing run in game.

- **Merge before any live run**: this branch changes `tools/harness/*` (clouded-sweep.ts, repro.ts, queue.ts, queue-rewind.ts).
  It can run live only after the rewind harness and this branch are merged to master **between game runs** (no chain running).
  The merge also brings master (registry, Fixes.cs `kCounterSlots` 7000) into the sweep line; `agent-merge.cjs` reported ts3fixes
  slot overlaps that come from the sweep line vs master, not from this branch (1943-1951 / 1946-1949, 1952-1961 / 1952-1965,
  1981-1999 / 1988-1991): the clouded merge round must settle them.
- **Queue** `tools/harness/queues/clouded-sweep-1205.json`: `"rewind": "auto"`, every job `sweepRewind: true`; dry-run clean on the
  player Bin (prints `clouded sweep rewind ... (Bin state player-rewind at the start), [Rewind] ini added`). NOT ARMED.
- **Repros** `clouded-sweep-*`: the sweep step carries `reload` (the born-game steps) for the in-session fresh load.
- **First run, what to read**: summary `rewound R rewind-fails F tainted-possible T rewind on|off (<why>)`; per-lot flags in the
  verdict table; `rewind off (...)` means the Bin / asi was not ready (sweep ran as before). I-677-1 / I-677-2 are checked there.
- **Built 12-07 (L4)**: per-lot stuck-Sim check (`simCheck`, clouded-sweep.ts). **Not built**: a resume job costs a full fresh start + born load.
