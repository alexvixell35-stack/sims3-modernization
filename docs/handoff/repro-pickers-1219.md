# Repro pickers base (bugfix/repro-pickers-1219, 2026-12-19)

Rule (Rodney 2026-12-19): (1) run-time pick, (2) hard-coded name or id, (3) HOLLOW; the log shows the tier. Harness and test agent only.

## Built (base = merge/rc1219d-prep-1219 @1990709c5c)
- tiers step key (`tools/harness/tiers.ts`, hooks in repro.ts / repro-loop.ts), cherry-picked from 3bb0b09c97. The clouded-grave-lookup-forced-sv repro edit of that commit is NOT here (the repro is not in the candidate): it stays on test/clouding-grave-venue-1219.
- stepFailText (a missing lot name reads HOLLOW) from f695538a5f: code only. The npcloopexit repro and the rerun2 queue stay on bugfix/npcstall-venue-lot-1219.
- tiers.ts self-check registered in selftest-all (ARGS + selftest-pure.txt PURE).
- Test agent: `pick_lot` and `household:N`. Package `ts3agent.package.pickers-1219-steam167` / `-ea169` (same file, sha256 10c730b73f2c...). Registered in builds.json with --lineage repro-pickers-1219, NO repin.
  - `pick_lot {role: npc_home|community, minDistance?}` nearest matching lot at least minDistance m from the selected Sim (tie: lower id); npc_home = residential, non-active household, an adult Sim in the world. `{sim}` = that Sim's home lot (the home of "Jamie Jolina" comes from her, not from a stored id). `{lot}` = the hard-coded id or name. Answer `{id, name, role, resident, distance, how}`; a miss is "no lot named '...' (this world has no such lot)" = HOLLOW.
  - `household:N` in Util.FindSimDescription: Nth member of the active household by SimDescriptionId, miss = "no Sim household:N (the active household has K members)".
  - Use: tiers `[{cmd pick_lot args {role,minDistance}}, {args {sim:'Jamie Jolina'}}, {args {lot:'0x...'}}]` with `keep: {jh: 'id', jhome: 'name', res: 'resident'}`, later `{{jh}}`, `{{res}}`.

## Not done (context cap)
1. recloud-homes: gen/recloud-homes-1219.mjs (lane feature/clouded-recloud-farobj-1219) still hard-codes JAMIE/JHOME/LIB/BEACH. Replace by a pick_lot tiers step after `start` + `{{...}}`; `go()` waits on `LotCurrent.LotId equals Number(id)` -> use `matches: '^{{jh}}$'`; RcIsOut arg `'{{jh}}'`; queue regexes OUTH/EQH/HELD with `hex(JHOME)` -> generic `${L}` (+ regexCases). Edit generator, regenerate repros.json (`--self-check`).
2. gapb-sitkeep (test/clouding-gaps-b-1219) and gap2-desim-refs (bugfix/clouding-gap-tests2-1219): Nick/Vita/Holly Alto cancel_interactions -> `tiers [{sim:'household:1'}, {sim:'Nick Alto'}]` (2, 3 likewise).
3. Merge this branch into the three lanes: `git merge-tree` is clean for all three. gapsb-1219 and clouding-gap-tests2-1219 worktrees hold an untracked tools/harness/tiers.ts that will block `git merge`; a hook refused deleting them. The owner must remove or move them.
4. Repin: only queues whose repros use pick_lot/household:N, with `node tools/harness/repin.ts <set> --queues <glob> --dry-run` first. builds.ts register would repin everything: do not call it without `--no-repin` (add already does not repin).
5. Narrow selftest-all (incremental) and queue dry-runs: not run in this lane (no repro uses the new commands yet).
