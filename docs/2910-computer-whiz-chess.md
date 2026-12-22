# 2910. Computer Whiz chess bonus left on reset, and EA's dead chess tunable (computerwhizchess, 2026-12-22)

Status: built from code, NOT RUN in game. Two switches, both default ON because they restore EA's intended behavior:
`chessbonusleak` (tuning `kChessBonusLeak`) and `chessbonustuned` (tuning `kChessBonusTuned`). Source
`mods/ts3fixes/src/ChessBonus.cs`, check `Fixes.ChessBonusCheck run|result` (`ChessBonusChecks.cs`). Found by the 2026-12-22 deep
trait audit (B4, I3, I6). Docs 2900-2929 and counter slots 30400-30799 are this build wave's; this fix uses docs/2910 and slots
30660-30679.

## EA's code [verified, decompiled]

`Computer+PlayChess.Run`:

- after `StartComputing`, a Sim with Computer Whiz gets `SkillManager.ChangeSkillGainModifier(Logic, 0.5f)`;
- `DoLoop` runs the game (it yields);
- after `DoLoop`, if the Sim still has Computer Whiz, `ChangeSkillGainModifier(Logic, -0.5f)`.

There is no `try/finally` and `Cleanup` has no undo. `SkillManager.mSkillModifiers` is saved. So:

- a reset during the game (the `ResetException` from a yield inside `DoLoop` leaves `Run` before the undo) leaves +0.5 Logic gain
  for good, one more +0.5 per interrupted game;
- Computer Whiz removed during the game (the undo tests the trait again) leaves +0.5 too.

`TraitTuning.kComputerWhizTraitLogicSkillMultiplier` (XML 1.1, comment "'Computer Whiz' Sims gain extra skill from playing chess on
the computer") has no reader in any assembly (its property `ComputerWhizTraitLogicSkillMultiplier` has none either). The literal 0.5
is the only Computer Whiz chess bonus: +50% instead of the tuned +10%.

### Siblings (same shape, fixed behind `chessbonusleak`)

| EA method | Bonus | Undo |
|---|---|---|
| `PlaypenClassic+PlayWithAbacus.Run` (store) | Logic +1.5 for a Genius toddler | end of Run only |
| `PlaypenClassic+PlayWithMirror.Run` (store) | Charisma +1.5 for a Friendly toddler | end of Run only |
| `WalkerClassic+LearnToWalk.Run` (store) | LearnToWalk +1.5 for an Athletic or werewolf toddler | end of Run only |

Not this shape: ChessTable (grandmaster bonus undone in `Cleanup`), Trampoline, TrainingDummy, ToyPegBox, Xylophone (undo in
`Cleanup`), TrainingPosts (tone with `finally`). Already fixed elsewhere: Guitar gnome (`guitargnomeboost`), AthleticGameObject
TrainSim (`trainboost`, docs/569). Leads, not built: BBallHoop and BalletBarre `TrainSimBB.Run` add the trainee's Athletic gain and
body-shape multiplier before `DoLoop` and take them back after it (the trainboost shape with the shape multiplier as well; trainboost
says BalletBarre is not covered); Athletic `PushSelf` / `QuickBurst` tones undo in `Tone.End`, whose call on an unwound interaction
was not traced.

## Fix

- `chessbonusleak`: the hooks on the four `Run` methods open a watch (Sim's skill manager, skill, EA's amount) and close it in a
  `finally`. While a watch is open, the hook on `SkillManager.ChangeSkillGainModifier` counts EA's own add (+amount) and undo
  (-amount) on that skill. When `Run` ends, returned or unwound, an add EA left is taken back with EA's `ChangeSkillGainModifier`,
  which is what EA's normal path does. Any other change to the skill meanwhile (a Logic level-1 trait share, another source) has a
  different amount and is never touched. All Sims, household included (EA's result restored, nothing faked or saved by us).
- `chessbonustuned`: for the chess watch, EA's add and its undo are rewritten to `ComputerWhizTraitLogicSkillMultiplier - 1`
  (+0.1 with the shipped XML) at the moment EA makes them, so the pair stays balanced. **Visible change: a Computer Whiz Sim gains
  Logic +10% faster while playing chess on the computer instead of +50%.** No tuning value changes; EA's tunable is used as its
  comment says. The amount is chosen once per game, so flipping the switch mid-game cannot unbalance the pair.

Not fixed: a +0.5 already in a save (it cannot be told apart from other parts of the saved sum), and a save made during a game (the
interaction is not saved, the +0.5 is). Both need save data or a guess; neither is done.

Cost: the hooks go in only when one of the switches is on at load. `ChangeSkillGainModifier` is not a per-tick method; with no open
watch the hook is one list count test.

## Counters

| Slot | Meaning |
|------|---------|
| 30660 | chess bonus taken back after Run |
| 30661 | would: chess bonus left, `chessbonusleak` off |
| 30662 | toddler sibling bonus taken back |
| 30663 | sibling would |
| 30664 | chess adds made at the tuned amount |
| 30665 | would: chess add at EA's 0.5, `chessbonustuned` off |
| 30666 | errors |
| 30667-30679 | spare |

## Proof status

Forced repro `computerwhizchess-force`, queue `tools/harness/queues/force-computerwhizchess-1222.json`. The agent step
`chessbonus_force` runs, on an NPC with Logic, the path of a chess game unwound by a reset: the hook's `Run` start
(`Fixes.ChbBegin`), EA's own `ChangeSkillGainModifier(Logic, 0.5f)` (through the fix's hook), then the hook's `finally`
(`Fixes.ChbEnd`) with no EA undo. Off (both switches): +0.5 during, +0.5 left, `would` 30661 up, verdict BROKEN. On: +0.1 during,
nothing left, `undone` 30660 and `tuned` 30664 up, verdict FIXED. Errors 30666 at 0. `PlayChess.Run` itself is not run (it routes
and animates); the toddler siblings share the same two helpers, the pure check covers the rules. Built from code, not yet run in game.

## Efficiency

No efficiency change: the touched paths (`PlayChess.Run`, the toddler Runs, `ChangeSkillGainModifier`) do no repeated scan or lookup.
