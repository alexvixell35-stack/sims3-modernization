# Handoff: EP-B follow-ups B1 / B2 / B08 (2026-12-05)

Branch `gaps/holders-epB-1205` (worktree `.claude/worktrees/holders-epB-1205`). docs/370 §48.1, ledger I-660-65 / B10.

Done: merged `gaps/f-desim-stub-1205` and `gaps/scan-decode-1205`; B1 chest counter (`CloudedReplay.cs` `CbChestHooks`,
`CbReplayEpB` step `TreasureChestEP10`); B2 apartment units (`CbAptHooks`, `LotFacts.ApartmentUnit`, `AptUnitLifted`, replay step
`apartment`, live scan via `UdLive`); selftest `cloudedcensus` 9/9 mutations; build `ts3fixes.clouded-epB-1205`
(`--on kCloudedBorn,kCloudedVacant,kCloudedDesimStub`); scan flags `--desim --apartments`; queue `clouded-epB-1205.json`.

Open:
- Run `clouded-epB-1205` (not armed). Read: `apartment-slots kept`, `apartment-replay`, `chest-select`, `chest-reset`, round trip equal,
  `household-touched` absent.
- Recloud lane: call `CbChestLeft(lot)` at page-out and store it in the sidecar; apartment re-cloud needs the same slots / doors keep.
- VisitLot / Go Here / elevator interactions into a clouded unit rely on rule 10's queued-target page-in [inferred]; add direct hooks if
  the run shows a Sim reaching an empty unit.
- 8 BP apartment lots stay as purchasable venues (lever 1).
- **Before arming:** `repros.json` needs two steps (queue still points at `clouded-desim-bp` / `clouded-desim-ip`): a household
  `sim_visit_lot` to a born NPC apartment in the BP repro, `switch_household {household:"@other"}` in the IP repro; else the new
  `logRequire` lines hollow-fail.
- selftest-all: 0 FAIL except `rewind-smoke.ts --self-check` (toy check `viewsAudioMoved`, rewind tool; files not touched by this lane, fails twice under a running chain; check on master).
- Offline rescan (hook column, `--desim --apartments`): SV 22->42, China 21->30, Egypt 12->22, France 30->44, IP 40->48 (6 chest lots),
  Twinbrook 21->25, BP 11->26 (14 of 36 apartments), AP 17->21, SS 13->18, MF 22->24, SU 12, Oasis/GPE8/SWE7 0. SWE7 11 lots still
  `not decoded` (B08 open). BP apartments still held: purchasable venue 8, Piano 5, rabbit hole 3, Vehicle 4, Crib 1, role giver 1.
