# Household-exemption site classification (read-only)

Repo worktree (read only, do NOT edit anything there): C:/Users/<user>/IdeaProjects/sims-3-modernization/.claude/worktrees/household-exemption-audit-1217
Raw site list (grep of predicates): C:/Users/<user>/AppData/Local/Temp/claude/s/454766773394/scratchpad/sites.txt (format file:line:text)

## New rule (Rodney 2026-12-17, replaces "Household Sims stay untouched")
Household / selected / unknown-scope Sims are exempt ONLY from:
- teleports (position change skipping the walk: unseen-fallback jumps, snap/arrive-at-destination, lot jump, de-sim/re-sim placement),
- faked results (a motive, outcome, state, buff, skill, money, relationship or interaction result the Sim did not get by running EA's code; fake completion),
- save-changing paths (what the save writes: page-out without page-in, de-sim, born-paged descriptions, save cleanup that deletes/changes Sim or household data).
Everything else applies to ALL Sims, household included -> exemption is REMOVED: throttles, caps, deadlines/timeouts that cancel, skips of work, relaxed or unseen routing, cached or worker-computed answers, memos, go-live paths, EA bug fixes, hang/crash guards.
Gone-Sim / born-urn ownership rules still decide who counts as household where an exemption remains (keep those).

## Prior work to reuse (read these first, they classify many sites under the OLD rule)
- docs/271-householdtoo-experimental.md: sites calling HhExempt / Fixes.HouseholdExempt / HouseholdLift are the "realistic" sites -> under the new rule they are REMOVE unless the code there is actually a teleport/fake/save path.
- docs/289-household-exemption-audit.md: per-site old-rule analysis.
- mods/ts3fixes/src/PlayerSims.cs: predicate definitions (IsPlayerSim, IsNpcSim, HouseholdExempt, HouseholdLift). Predicate definitions themselves = NA.

## Your files
Only the files listed in: C:/Users/<user>/AppData/Local/Temp/claude/s/454766773394/scratchpad/GROUPFILE
For each line of sites.txt in those files, read enough surrounding code to decide.

## Classes
- KEEP-teleport / KEEP-fake / KEEP-save: exemption stays.
- REMOVE: an exemption (household / selected / player / unknown-scope Sim skipped from the mechanism, or `return` / `continue` / bail-out for them) guarding a throttle, cap, deadline, skip, relaxed/unseen routing, cached/worker answer, memo, go-live, bug fix or guard. Removing it means household Sims get the same mechanism as NPCs.
- NA: not an exemption (logging/diagnostic labels or counters, test/probe/Checks code picking repro Sims, EA-semantic logic where "is in active household" is part of what the fix must compute (e.g. matching EA's own household-only behaviour), predicate definitions, HouseholdToo plumbing, comments). Also NA: ts3agent / *Checks.cs / *-test.* / selftest files, but NOTE them if they assert the exemption behaviour (they must change when the site changes).
When unsure between KEEP and REMOVE, choose KEEP and write "ask:" in the reason.

## Output
Write a TSV (tab separated, no header line other than the first) to C:/Users/<user>/AppData/Local/Temp/claude/s/454766773394/scratchpad/OUTFILE with columns:
file:line <TAB> class <TAB> mechanism (3-6 words) <TAB> switch name and its default if any <TAB> reason (one line) <TAB> edit (for REMOVE only: the exact minimal code change, e.g. "drop `|| Fixes.IsPlayerSim(s)` from the bail at :123"; also name any selftest/Checks file and line asserting the old behaviour)
One row per site line (several lines of the same if-condition may share one row; list the first line and note "+Nl").
Also list rows for test files that assert the exemption (class TEST).
Final message (<= 8 lines): counts per class, the 5 least certain rows, and the output path. Do not paste the table. Mark claims [verified] (read in code) only.
