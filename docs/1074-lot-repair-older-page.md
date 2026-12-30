# 1074: repair a damaged clouded lot from an older page (step 6a, 2026-12-28)

Branch `feature/lot-repair-page-1228`. Selftests only, NOT RUN in game. Switch `kCloudedLotRepair` (ts3fixes, ON: clouding rule).

## Behaviour
1. A page-in refused with rc -4 notes the lot. The save-guard scan tries one repair per lot and session, never during a save.
   A save that meets the damaged page makes its full copy, warns and goes through; the repair follows right after it.
   Refusals that pass (-7, -6 and the other `RepairRetry` codes) do not use up the try. An existing 0-byte current page
   counts as damaged. On a first vacation arrival the trip's page history is carried (`IsTravelling` alone).
   An older page that is locked or unreadable at the switch or at the load is retried on the page-in backoff, at most 6
   times; a bad one is passed over for the next older page.
2. Household lot, a lot an exempt Sim (household, selected, unknown scope) lives on, held urns: notice only, pages kept
   (`RepairGate`; judged in the scan and again before the switch). An exempt Sim only passing, or the lot or active household
   not there: wait, the try is not used up.
3. Otherwise native op 26 is asked about the current page. Only "read whole and damaged" (-3) is passed over; unreadable or
   missing is not.
4. Op 26 then switches that one page-in to the newest good page below the row's generation. The row is never changed; any
   page-in or a world quit drops the switch.
5. Loaded: counter 9998, notice "restored from an older copy", not judged against the newest census. No older page: notice.
   The only judge of an older page (repair or stale restore) is native's count against that page's own count (-21);
   a short one warns and copies, never refuses. Not judged by id: a same-count swap would pass [inferred].
   A load from an older page never clears the bad mark, so the damaged page is never pruned [verified: ClBadProve guard].

Native switches (`[Clouded]` in ts3native.ini, default 1, values logged at start; debug and A/B use):
`StaleRestore` (a load whose list is older than its save restores the missed lots from their page) and
`OlderPage` (a damaged lot may load an older page, this doc; 0 turns that off).

## Which older pages may be used (page history)
A lower generation alone is not older: it can come from a later save or an abandoned, unsaved session, and loading it doubles
objects. A repair uses only pages named by the loaded save's own history or written since it was loaded; anything else counts
as not there (today's "no older copy" notice, pages kept, nothing refused). [verified: offline `--clouded` cases and one mutant]
- Sidecar `born.<ticks>.<manifest crc>.hist` beside each manifest (lot, generation, page CRC; newest 8 per lot), written at
  each save before the manifest. Older builds ignore it; nothing goes into the save.
- A load reads it only for its own save's manifest (same clock). Save As and a renamed copy: same clock, same history. EA's
  `.backup`: the older save's own history.
- History file missing (save from an older build), damaged, or manifest taken from another clock (clock gap, or a trip not covered below): only the
  pages that manifest itself loads, plus pages written afterwards in the session. So a lot whose current page is already
  damaged at load is not restored; the player gets the notice and plays on.
- Trips: the return home loads an earlier manifest under a later clock (a fallback load), which by the rule above brings no
  history. A travel save therefore notes {world folder, clock, manifest CRC} in memory (`ClTripSaved`, only when its
  manifest was written; 8 worlds, oldest dropped) and the next open of that world takes `born.<clock>.<crc>.hist` back
  (`ClTripLoaded`, op 26 ask 5). [verified: code read and offline `--clouded` cases]
- Carried only when all hold: the load is a trip or return (`GameStates.IsTravelling` and not a new game, sent by
  `CbWorldLoaded` after the open), a note exists for this world folder, the clock is not before the note, and the manifest
  taken is the noted one (same clock and CRC) with a readable history. Any other load from a save clears all notes; a clock
  before the note drops that note. Logs: `cloudedborn: world load travelling=yes|no`, `clouded: page history carried over
  the trip pages=N clock=..` or `... not carried over the trip: ...`.
- The notes live in the process only: a save loaded mid-vacation or after a restart, then a return home, carries nothing
  (limit, same as a fallback load).
- [inferred] `IsTravelling` is still true at the world-load event of a trip or return and false on a load from the menu
  (IL: set before `SwitchWorlds`, cleared in `PostTravelingFixUp` / `OnArrivalAtVacationWorld`; docs/370 s.28 for the
  order). Not seen in game.
- Page written but game stopped before the save: not in any history.

## Records skipped in an older-page load
An older page can hold objects that left the lot after it was written; loading them again would double them.
- Live skip: a record whose object id is live off the lot is not created; the parent rows of its children are dropped with it
  (`ClBesideSkip` / `ClBesideVet`), also with BesideSkip off (EA). Log: `clouded: older page lot=.. object=.. is live off the lot`.
- Lot still out after a save load: a record named in that lot's id line is skipped too (`ClElseSkip`).
- Moved onto a re-clouded lot (not live): every page has a sidecar id list `page.<lot>.<gen>.pkg.ids` (32-byte header with lot,
  generation, page CRC and two CRCs, then u64 ids; at most 8192), written at re-cloud before the row, pruned with its page,
  not part of the save. An older-page load skips the ids of other clouded lots whose page file was written later than the
  older page.
- Order rule: by the page files' last write time (generations are per lot; the sim clock goes back with an older save).
  Risk: copying or restoring the sidecar folder without keeping write times breaks the order, so a moved object can load
  twice or one that came back can be skipped [inferred]. Pages written earlier do not count. No list, a damaged list or a
  missing page: one log line names the lot and the repair goes on.

## Stale scan after a load without its list (2026-12-28)
A load whose lot list may be old reads the page files (`clouded-stale.inl`) [verified: read and `selftest --clouded`; NOT
run in game].
- It restores a lot from `page.*`, or from its second copy `copy.*` when the page is damaged or gone.
- With the newest page and its copy damaged, an older good page is restored (or the list's older one is kept). The player
  gets a notice of its own ("restored from an older saved page"), and `<page>.older` (the row's stamp) makes every
  page-in of that row run the older-page duplicate filter above. Without it, objects moved since that page could load
  twice [inferred]. The same limits apply (no skip where the create site is not ours).
- "Damaged" comes from reading the page and the copy, never from another lot's queued copy job. A locked file gets 250 ms
  per scan; then the files are kept, the player is told the lot may miss contents, and `<page>.retry` (the list's write
  time) makes a later load take the page.

## Limits
- An older page exists only when the lot was re-clouded at least twice with a save after an earlier re-cloud [verified: read
  in ClPruneRun / ClPageKept]. How often in real saves: not measured.
- Objects sold or destroyed after the older page was written come back: no list of destroyed objects exists. Objects held
  only as data (inventory of a de-instantiated or travelling Sim, contents of a fridge or chest on another re-clouded lot
  that the page id list does not name) can appear twice. No ids for them are cheaply at hand at repair time [inferred:
  only live objects, deferred id lines and page id lists were found]. Live objects (family inventory included, if live
  [inferred]) are skipped. Both repair notices say it in plain words.
- Keep rows have no older page (their kept count belongs to the current page). Original-lot and library sources: not built.
- With the second page copy (`feature/lot-page-copy-1228`) this is the fallback after the copy. The queues set
  `Clouded.PageCopy=0` so the damaged newest page still reaches rc -4.

## Pre-mortem
- The older page lacks recent objects or a Sim's things: said in the notice, damaged page kept, household lots never automatic.
- A switch left armed makes another load read an old page: taken first thing by the next page-in, dropped at quit (selftest,
  mutant "the switch outlives its load").
- The older load clears the bad mark and the damaged page gets pruned: mutant "an older page clears the damaged mark".
- A transient read error is taken for damage: only the -3 verdict switches; missing, locked or other game or build is -4.
- A busy or not-ready refusal uses up the one try: `RepairRetry` puts it back.
- A locked older page ends the repair, or is retried for ever: retried at most 6 times, then "could not be restored",
  never "no older copy".
- After a save the repaired lot's newer content is gone from the save: the bad mark keeps the damaged page on disk, and the
  game queue checks the copy-first path. In-game result unproven until the queues run.

- A skipped record was the only copy: skipped only when the same id is live, in a still-out lot's id line or in a later list;
  only the object made by that record's own create call is destroyed, the live one is not touched.
- An object moved to a lot whose list is missing (older build) or whose primary page is lost still loads twice; logged.
- File copies without write times break the order rule (above).

## Static review
Read of the diff from 573ab5d52 against this design (2026-12-28, by the lane, not independent). Exemption is on both paths to
the switch; a gate that throws answers "keep"; no row write in native `ClSourceAsk`. Skips and id list re-read
2026-12-28 (`ClElseSkip`, `ClNewerBuild`, `ClPruneRun` delete of `.ids`). Not reviewed: the merge with
`feature/lot-page-copy-1228`. Open: whether the kept bad mark blocks a later re-cloud of the repaired lot (docs/370 §248 says
a bad-marked lot is not re-clouded) [inferred].

Third review (2026-12-28, four findings, not by the lane) fixed in 5c197e7d3, 8e3a575f0, f3e6f8132 and 038023c31: -7/-6
retried, trip history on a first arrival, no older-page switch inside a save, 0-byte page is damaged. The locked
older page retry (6dcd119d7) was read by the lane only.

Fourth review (2026-12-28, four minors), fixed in cccac4591, eff0a76e4, 66b382c71 and a5267620b: a newer older page that
will not open is waited for, the readable older one is taken after the retries (op 26 census 2; pages of another game or
build never cause a wait); a refusal inside the backoff is no retry; a current page locked at a retry is tried again;
a -7/-6 that stays is told once and still retried.

## Save between repair and check (follow-up 2, 2026-12-28)
Queues `lot-repair-save-mid-1228-{steam167,ea169}.json`, repro `clouded-lot-repair-save-mid-sv`, NOT RUN.
- Forcing, with existing switches only: `kCloudedLotRepair` is false during the save that writes the damaged page (the
  repair stays queued, no try used) [verified: `RepairGate` returns off before anything]. After that save the page-in
  checks are frozen (`SlicedPageInCheck freeze`), the lot is read as still out, then the switch is set true.
- Proof of placement: `recloud-instate` shows the lot's own `check=passes=` with `frozen-checks=1` right before
  `save_game` (else the job is hollow, not PASS), and the log has `save-flush game pending>=1 ... left=0`.
- A normal save does not write around a waiting check: `CbSaveFlush` thaws and finishes it before the write
  [verified: read]. So the in-game case is "save requested while the check waits"; the guard judging a still unfinished
  check (travel, or the 180-frame ceiling) stays covered by the unit test only.
- Checked: save finishes, no `save-guard: lot=.. kind=` line for the lot, lot on `bad.txt` (new `page_files bad` op),
  damaged page unchanged, object count equal after the reload.

Pre-mortem: the check finishes before the freeze (switch held off until frozen, lot read as out after the freeze);
another lot's check satisfies the status (the pattern reads this lot's `check=`); an older save satisfies the flush line
(the line alone is not the proof, the frozen check seen just before is); the mark is read from another world's list
(`bad.txt` of the folder `page_files mark` found in this run).

Static review of the test diff: no product code changed; `page_files bad` only reads; the job writes only
`Repro-RepairMid-1` and stops if it exists before.

## Tests
saveguard 461/461, sepsave 1001, shape checks, `selftest.exe --clouded`. Mutants of the id list: see the handoff; others run at the
fold. Game case (queues `lot-repair-page-1228-{steam167,ea169}.json`, repro `clouded-lot-repair-older-sv`, NOT RUN): a guitar
is bought onto the lot, moved to a Sim inventory after the older page was written, the newest page damaged and repaired; after
save and reload the lot holds as many objects as before the purchase and the inventory still holds the guitar. The
moved-onto-a-re-clouded-lot case has selftest cover only.

## Retry counting (bugfix/lot-repair-followup-1228, selftest only, NOT RUN)

A settle-lag -7 uses up no try or wait; a current page locked at a retry keeps the waiting repair; "could not be restored" is said
once per lot; a locked current page and a locked older page count their waits separately.
