# 0011. Household exemptions only for teleports, fakes and save changes

- **Status:** accepted (Rodney, 2026-12-17). Supersedes [0006](0006-household-sims-untouched.md).
- **Context:** the old rule (0006, "Household Sims stay untouched") came from the early routing fixes, when confidence in them was low. It made every throttle, cap, deadline, skip and relaxed path exempt household Sims, so the player's own Sims got none of the gains and the code carried a second path everywhere.
- **Decision:** household and selected Sims, and Sims of unknown scope (they count as household), are exempt only from teleports, faked results and paths that change save data. Throttles, caps, deadlines, skips, relaxed or unseen routing, cached or worker-computed answers, go-live paths and EA bug fixes apply to all Sims. Gone-Sim and born-urn ownership rules still decide who counts as household where an exemption remains. `[Experimental] HouseholdToo` (docs/271) only lifted realistic sites, so it no longer changes anything.
- **Consequences:** the exemptions on realistic sites are removed (site table: docs/1024); reviews flag new household exemptions outside teleports, fakes and save changes.
- **Sources:** Rodney 2026-12-17 (lane brief bugfix/household-exemption-audit-1217); docs/1024.
