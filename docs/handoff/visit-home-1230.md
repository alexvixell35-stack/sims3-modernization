# visit-home-1230: cloudedvisit (greyed visit to a clouded home)

Design: visit-home-design-1230.md (case A). Built, compiled, offline tests run, not run in game.

- `VisitWant.cs`: menu test hook, one wanted lot for 30 s, `visittest:<lotId>|claim|again` op.
- Hold: `RtNpcHold(lot)` answers "visit wanted" (game-started re-clouds only, via `RtStay`).
- Camera: no stricter rule for a wanted home. Its spots (entry, footpath) are at the home, so a player watching it would never
  get the resident. `FrbWaits` waits 20 s, then builds at the least visible spot, maybe in view.
- NRaas GoHere: `VisitLotEx.Definition.Test` calls `base.Test` [verified: NRaas source], so the hook covers it; no extra hook.
- Repros: `visit-home-off-1230`, `visit-home-on-1230`, `arrive-hitch-1230`. Never run. Test ops `visittest:lot|lotid|who`.
  `scriptErrorsMax: 0` goes on the queue job.
- Missing harness commands: open the click (pie) menu for a screenshot; a real trip to a chosen clouded lot that logs an
  arrival ms (arrivals are forced by `arrive hh`).

Left: build registration, queue, game run.

2026-12-30: far-held residents (shipped `unloaddesimfar`) now released by the want (`VstFar`, VisitWant.cs). Set `visit-home-1230b-ea169`, queue repinned. Not run in game; queue has no far-held assert, no dry run.

2026-12-30: review fixes, set `visit-home-1230c-ea169`; shipped job asserts the far wake (`visittest:claimfar`), dry-run green. Not run in game.
