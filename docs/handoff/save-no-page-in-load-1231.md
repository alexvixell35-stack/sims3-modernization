# Handoff: load test of the merged save (docs/1060 §12 step 2), 2026-12-31

Branch `feature/save-no-page-in-1226`, not pushed. NOT RUN in game.

Queue `tools/harness/queues/save-no-page-in-load-1231-ea.json` (set `save-no-page-in-1226-ea169`, the one that wrote the 12-27 sample; `Clouded.Born=0` so the
lot comes from the save alone, log lines prove it). A = `save-merge-load-sv` (merged, referenced to the all-in save), B = `save-merge-control-sv` (all-in save).

Saves: `game-copy/evidence-savemerge-1231/{full,merged}.sims3` (made by hand from `probe-out/workday-repro-1213/20261227T025235-*`, merged = the
NoPageIn folder with `merged.nhd` as its `.nhd`; never commit). `stage_save` copies them to new `Repro-Merge*-1231` names, `no_save` refuses existing ones,
`delete_scratch` removes them.

Routing (`lot_routes`, lot-check.ts): NPC Jamie Jolina placed on the lot's first corner, route plans to up to 12 lot objects. The first call of a
job fails with `hollow repro: ` unless at least 3 successful routes are longer than the straight corner-to-target line (by more than 2 m and 20%).
Later calls plan to the stored coordinates of the first call. Failure text `ROUTING WRONG` = routes differ from that first call.

Counts: every check after the first also requires `more=0`. If B (the all-in control) fails there too, it is noise and proves nothing against
the merge.

Offline comparison of the second saves: `keep_save` copies them to `probe-out/workday-repro-1213/<stamp>-Repro-{Merged2,MergeCtl2}-1231/`.
From the worktree root, with A = the `.nhd` in the Merged2 folder and B = the one in the MergeCtl2 folder (uses the independent reader
`tools/save-merge-reader.ts`; prints one line per 046A7235 / 07CD07EC resource that differs or is on one side only):

```bash
node --input-type=module -e "import {openPackage} from './tools/save-merge-reader.ts'; import {createHash} from 'node:crypto'; const m=f=>new Map(openPackage(f).filter(r=>[0x046a7235,0x07cd07ec].includes(r.type)).map(r=>[[r.type,r.group].map(v=>v.toString(16).padStart(8,'0')).join(':')+':'+r.inst.toString(16),r.mem+' '+createHash('sha256').update(r.read()).digest('hex').slice(0,16)])); const [a,b]=process.argv.slice(1).map(m); for(const k of new Set([...a.keys(),...b.keys()])) if(a.get(k)!==b.get(k)) console.log(k,'A',a.get(k)??'-','B',b.get(k)??'-'); console.log('A',a.size,'B',b.size)" "<A.nhd>" "<B.nhd>"
```

The two saves are different games, so some differences are expected even without a fault.

Checks: preflight ok, queue --dry-run 0 errors, test-audit --at write exit 0, lot-check and reach-check self tests ok. selftest-all, gate-check, mutants not run.

Weak points of a PASS:
- Routes are plans only, no Sim walks: no `go_here` step. The targets are computed inside `lot_routes`, and `walk_target` walks to a random point,
  not to one of them. A detour can also come from stairs or furniture, not only walls.
- Jamie Jolina existing and not household after the vacate is not checked; `lot_routes` fails if not found.
- The merged folder keeps the NoPageIn `ExportDB.package` (25376 bytes, all-in 36586).
- Object positions and state (`lot_objects` dumps) are compared by hand only.
- Sample: one vacant lot, 82 objects, one world, EA 1.69.

Needs before the run: the branch gate (`gateBranch`), no waiver set here.
