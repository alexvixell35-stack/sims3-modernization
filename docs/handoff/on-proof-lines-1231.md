# on-proof-lines-1231 (branch test/on-proof-lines-1231, from 0b0fabfad7; NOT RUN in game, not pushed)

Added: `recloud stage=ids-walk` and `recloud in lot= ... state=(equal|differs) fields=N` to the bp jobs of
recloud-commit-savematrix-rerun1-1230-ea and stereo-keep-savematrix-rerun3-1230-ea (both already ran 12-30;
copy the two lines into the next release save matrix).

Not added:
- LotRepair: already required in all lot-repair jobs (`save-guard: repaired lot=...`, CloudedSaveGuard.cs:735).
- SeparateSave: no matrix step reaches it. `carried=` belongs to CarrySave, always 0 while CarrySaveArmed=0 (clouded.cpp:5216).
- SaveComplete / SliceSaveComplete: `go queued` is a harness op answer (CloudedSaveAll.cs:194); no save matrix log has
  any `clouded-savecomplete:` line. The product line `clouded-savecomplete: lots=[1-9]` shows in release-0-trip-smoke
  logs (branch bugfix/trip-pagein-1230) and save-join: require it there.
- SavePageInFirst: no line of its own. SaveLoad: matrix logs show native `SaveLoad=0`, so `global alarms back` cannot appear.
- RecordSkip: only the install line; needs a job with a failing record. FarRoute: no line in code.
- Homes, NpcCancel: matrix runs with `cloudedrecloudauto=off`; need an auto-trigger job.
- TravelHold, TravelHoldTraveler: release-0-trip queues are not in this base (bugfix/trip-pagein-1230); not analysed.

## The 12-30 save matrix ran with SaveLoad off (checked 12-31)

Cause [verified]: `recloud-commit-savematrix-rerun1-1230-ea` and `stereo-keep-savematrix-rerun3-1230-ea` pin `iniBase` `ts3native.ini.v037rc3-1226-ea169`. Its `[Clouded]` section is `Born=0 Verbose=0 RecordSkip=0 KeepScriptState=0`: no `SaveLoad` or `CarrySave` key. `releaseDefaults: true` adds no overlay, the job sets only `Clouded.Born=1`, and the code default is 0 (clouded.cpp:5209, :5215). The log line (`born version 1 Born=1 SaveLoad=0`, clouded.cpp:5226) is the live value. No product fault.

`CarrySaveArmed=0` is the shipped state (release ini line 3289, default 0 at clouded.cpp:5216). With SaveLoad on the log says `SKIP clouded: carry-save CarrySave=1 but CarrySaveArmed=0`; with SaveLoad off it says `CarrySave=0`.

Not covered by those PASSes: defer at save load, the .nhd source recorder, the defer list write, saving or travelling with lots clouded since load. Also at their 0 default there: ImposterVeto, LotJournal, KeepObjects, KeepScriptState, RecordSkip, Offload, SlicedPageIn, PageCopy and others present in the release ini. Covered: lots re-clouded during the session. `release-0-trip-smoke` rerun1 to rerun3 pinned the same ini (rerun4 on pin the release ini).

## For the merger

Release save matrix = `release-1-matrix-ea.json` (branches `feature/release-queues-1230` and, newer, `bugfix/trip-pagein-1230`; not run). It already pins `release-queues-1230-ea169` (same keys and values as `clfinal1231d-ea169`) but reads nothing back. On `bugfix/trip-pagein-1230`, add to BOTH jobs (`release-matrix-bp-smoke-ea`, `release-matrix-bp-trip-ea`) and to `release-0-trip-smoke-rerun6-1230-ea.json` (or its successor):

```json
"logRequire": {
  "^OK +clouded: born version [0-9]+ Born=1 SaveLoad=1 ": 1,
  "^SKIP clouded: carry-save CarrySave=1 but CarrySaveArmed=0 ": 1
},
"logForbid": { "clouded: born version [0-9]+ .*SaveLoad=0": 0 }
```

Copy the three matching `regexCases` entries from `save-join-rerun3-1230.json` into each queue's `regexCases`. If CarrySaveArmed ever ships 1, the second line must change with it. Add the `ids-walk` and `recloud in ... state=` lines (above) to the two release matrix jobs.

`release-0-trip-smoke` job `release-matrix-trip-smoke-ea` only, also:

```json
"logRequire": {
  "^ts3fixes: clouded-savecomplete: lots=[1-9]": 1,
  "^ts3fixes: travel-hold: hold travel home left=[1-9]": 1
},
"regexCases": {
  "^ts3fixes: travel-hold: hold travel home left=[1-9]": {
    "match": ["ts3fixes: travel-hold: hold travel home left=1"],
    "noMatch": ["ts3fixes: travel-hold: hold travel home left=0", "ts3fixes: travel-hold: hooks in"]
  }
}
```

(`regexCases` is queue level; the `lots=` entry is also in save-join-rerun3.)

TravelHold: a real hold is `travel-hold: hold travel[ home] left=N` with N of 1 or more (CloudedTravelHold.cs:124), then `go travel[ home] tries=`. `hooks in` is the install. No rerun6 line asks for it. 12-30 logs: home leg `left=1` in rerun1, `left=0` in rerun3 (no lot waiting, proves no page-in hold); no outbound `hold travel left=` in either, while save-join travel3 has both legs. So the home leg can be required as above, but the trip queue does not force a lot to be out at departure: a run can FAIL as hollow. The outbound hold is proven only by save-join travel3 (add `^ts3fixes: travel-hold: hold travel left=[1-9]` there if wanted).
