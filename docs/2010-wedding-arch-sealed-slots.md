# 2010: The Sparkling Sands wedding arch: slots no plan reaches (`slotsealmemo`)

2026-12-12, branch `fix/weddingarch-1212` (from `test/combo-1211m`). Built from code, default off, **not yet run in game**.

## 1. Cause

Source: the combo1211m-all-ip soak (Isla Paradiso, 40.8 min) and every IP soak log since 2026-11-17 (41 loads with a failed wedding arch plan).

**Who routes where** [verified, decompiled `ResortManager.TryHaveWedding`, `WeddingCeremony.RouteToWeddingArch`, `WeddingArch.RouteToWeddingArchSlot`]:
a resort with a `WeddingArch` and a resort tower may hold an NPC wedding; the couple leave the tower and the ceremony pushes
`RouteToWeddingArchSlot` on each partner: the ring giver to `RoutingSlot_0`, the receiver to `RoutingSlot_1`
(`Actor.RouteToSlot(Target, slot)`, one slot each, no other slot offered). Guests never route to these slots: they sit in
seats facing the arch or route to the 4-20 m cone (`RouteToWeddingArchCone`). So the 28 capped plans of the soak are 7
weddings x 2 partners x 2 plans (the first plan, then the same route once more after the unseen fallback moved the Sim).

**The slots cannot be planned to** [verified in the logs]:
- Every `RouteToWeddingArchSlot` plan ever logged failed: 247 in 41 IP loads, 244 cut by the unseen deadline, 3 EA "no path"
  answers after 159-208 ms of search with 75-79 door asks. Every one starts from the same resort (the same locked portals,
  rooms 12>15 and 12>16), and every `unseenlotobj` / `blockeduse` line names `WeddingArch 0x4FC00548D98DA80 at Sparkling Sands`.
- The slots lie 0.3 m either side of the arch's middle: `RoutingSlot_0` at 967.6,30.1,810.1, `RoutingSlot_1` at 967.0,30.1,809.9.
- `unseenlotobj` placed half the partners on EA's own "routable" spot at the arch's middle (967.3,30.1,810.0, 0.3 m from the
  slot), the other half 2.1 m away. The plan from there still searched ~125 doors of the resort until the 220 ms cap:
  a goal 0.3 m away in open ground is found at once, so the goal is not reachable from beside it.
- The only successes are 0 ms plans after `blockeduse` snapped the Sim onto the slot (start = goal).

**Placement or definition:** open. The arch's middle is routable (EA's FindGoodLocation put Sims there), so the arch's own
footprint does not cover the walkway; what seals the two slot positions on this lot (terrain, a wall or fence piece, or
the slot goal test) cannot be read offline: the object and lot data are in the game's packages, not in the decompiled code.
Only IP's resort weddings use an arch in our soaks, so no other placement is in the logs. `check slotsealmemo probe`
(agent check, §4) plans the active Sim to the two slots of a freshly placed arch, strict and through objects: success there
means it is this lot's placement, failure means the arch fails everywhere.

`blockeduse`'s "(no plan through objects)" on these lines is **not** evidence about objects: for an unseen NPC its plan
through objects was answered by the unseen fallback's no-retry window of the cut (UfPlanBody `sUf.NoRetry`), not searched.

## 2. Fix: `slotsealmemo` (default off, NPCs only)

`SlotSealMemo.cs` / `SlotSealMemoCore.cs`, tuning `kSlotSealMemo`, counters 9710-9719. No hook of its own: two calls in
`RouteBackoffHook.PlanHook`, armed only when the tuning is on at load (`ApplyTuned`).

- **Record** (any Sim): a `Route.Plan` to object slots that failed `FailedBecauseNoPathToDestination`, blocker not a Sim or
  vehicle, after at least 20 ms (an echo from a memo or window takes ~0 ms), starting within 3 m flat and 1 m in height of a
  wanted slot. Every wanted slot (weight above 0) of the route is stored as sealed per object, with the object's position,
  the world stamp (`WmStamp`: world and lot events, build/buy enters) and the failure. The "through objects" option is part
  of the key, so blockeduse's plan through objects needs its own record.
- **Answer** (NPCs only): a `Route.Plan` whose every wanted slot is sealed returns the stored failure (`FailFast`) without
  the search. Then the game's own failure path runs: blockeduse walks the Sim to EA's "near the object" spot (a normal
  plan to reachable ground), waits the grace and snaps into the slot under its existing rules (faded when seen); without
  blockeduse the ceremony's `OnRouteFailed` runs as after EA's own failure (with `weddingarchkeep`: EA's wedding without
  the arch).
- **Never answered:** household, selected, unknown-scope Sims; stuck-check, own-check, routability and unseen-leg plans;
  a Sim within 0.1 m of a wanted slot (it stands on it: the 0 ms plan); while build/buy or edit town is open.
- **Stays correct:** an object moved more than 5 cm or a changed stamp drops the entry; every 8th answer runs the real
  plan instead; any plan that reaches a slot of a sealed object drops its entry; 64 entries at most; cleared at world quit.

Where results differ from EA: none in kind (EA's plan fails too); the failure comes without the 160-260 ms search, and a
slot that opens without a world event is noticed at the next verify (at most 7 plans later).

Expected effect on the soak: of the 28 capped wedding plans, the first couple's plans seal the arch (2-4 plans), the later
weddings' partners plan nothing to the slots (each verify costs one capped plan). Each skipped plan is one ~230 ms lock918 frame.

**Works with:** `unseenlotobj` (its cut branch is not reached for an answered plan: no cut), unseen fallback no-retry
window (echoes are too fast to record), `iafailmemo` (asked first; per Sim), `reachcache` (locked portals; separate),
`blockeduse` / `reachuse` / `seatreach` (they handle the answered failure as any other), `weddingarchkeep`.

**Siblings (propagation):** the memo is not wedding-specific. The same shape in the 12-10..12-12 logs, a slot plan failing
again and again from beside the same object: `ChairDiningModern` (several ids, up to 9 times one chair),
`BookshelfStudentHigh` (8), `ChairDiningPatioPlastic`, `ChairLivingDanishModern`. They are covered by the same switch; no
per-object code. Not covered: point and radial goals (no slot list), household Sims (an `hh` variant would need asking).

## 3. Proof status and held soak

- Offline: `tools/selftest/slotsealmemo` (26 cases, 18 mutants killed); package builds; `check slotsealmemo` rules check.
- Repro: EXEMPT in `fix-repro-check.ts` (a sealed slot is one world's placement; the off arm of a forced repro on a test
  lot would only show EA planning).
- Held soak `weddingarch1212-all-ip`: Isla Paradiso, package built `--on kSlotSealMemo` on the combo set, A/B against the same
  set without it. Must: `slotsealmemo_recorded` > 0 and `slotsealmemo_answered` > 0 when a wedding happens (the
  `unseenlotobj ... RouteToWeddingArchSlot` line is the marker), `slotsealmemo_errors` = 0, `RouteToWeddingArchSlot` capped
  routefail jobs per wedding down from 4 to at most 1, no new stuck couple (sim-health). Also run
  `check slotsealmemo probe` once on a home lot to settle §1's open question.

Counter audit (2026-12-21): `slotsealmemo_would` (21002) counts, with the switch off at runtime, a failed slot plan the
memo would record; `SlotSealMemoCheck result` writes `slotsealmemo result (switch on|off): would 21002=n, fixed 9711=n, errors 9718=n, ...`
to ts3native.log. The memos of `SearchStallMemos.cs` got would counters 21000 / 21001 and a result line too. No forced repro:
the seal is one world's placement (still EXEMPT). Built from code, not yet run in game.

## 4. Check

`check slotsealmemo` (path `Ts3Fixes.Fixes.SlotSealMemoCheck`): the rules as the game build sees them, switch, entries
and counters. `check slotsealmemo probe` also places a wedding arch next to the active Sim when the lot has none (deleted
again) and plans the active Sim to `RoutingSlot_0` / `_1`, strict and through objects, with result, blocker and ms.
