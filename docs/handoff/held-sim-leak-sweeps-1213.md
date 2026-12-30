# Held Sims and the leak sweeps (2026-12-13)

Branch `bugfix/held-sim-leak-sweeps-1213` off dev `merge/integration-1212e` (7d3a8240c). Design, pre-mortem and review: docs/519 sections 5 and 6. Inferences: docs/51 section 849.

- **Far fold:** `FcHeld` is already in 1212e, so the far part is joined in `HeldRefs.cs`, `HeldBodiless`: `return DeadRefsCore.HeldBodiless(..., FcHeld(id));`. If the far fold adds another far state, change that line only.
- **Recommendation on `clouddesimtied` (not switched):** the father is not kept from removal today. Far-Sim leaves romantic, best-friend, boss and coworker ties of the household alone; the unload stub has no tie rule while `clouddesimtied` is off, and that rule knows romance, not fatherhood. Turning it on in test packages is right as its own test: it keeps bodies and lots in, so clouding numbers change.
- **Not done:** not run in the game, EA 1.69 not compiled, build not registered, no queue, no fold, no gate.
- `deadsim-stress.ts` no longer asks for `seasonsdeadsim` off; an OFF arm needs a package with `kSeasonsDeadSim=False`.
