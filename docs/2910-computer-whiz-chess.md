# 2910. Computer Whiz chess bonus left on reset (computerwhizchess, 2026-12-22)

Status: built from code, NOT RUN in game. One switch, default ON because it restores EA's intended behavior:
`chessbonusleak` (tuning `kChessBonusLeak`). Source
`mods/ts3fixes/src/ChessBonus.cs`, check `Fixes.ChessBonusCheck run|result|genius|afterload`
(`ChessBonusChecks.cs`). Found by the 2026-12-22 deep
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
is the only Computer Whiz chess bonus: +50% instead of the tuned +10%. This mod leaves it at EA's +50% (see Fix).

### Siblings (same shape, fixed behind `chessbonusleak`)

| EA method | Bonus | Undo |
|---|---|---|
| `PlaypenClassic+PlayWithAbacus.Run` (store) | Logic +1.5 for a Genius toddler | end of Run only |
| `PlaypenClassic+PlayWithMirror.Run` (store) | Charisma +1.5 for a Friendly toddler | end of Run only |
| `WalkerClassic+LearnToWalk.Run` (store) | LearnToWalk +1.5 for an Athletic or werewolf toddler | end of Run only |

Not this shape: ChessTable (grandmaster bonus undone in `Cleanup`), Trampoline, TrainingDummy, ToyPegBox, Xylophone (undo in
`Cleanup`), TrainingPosts (tone with `finally`). Already fixed elsewhere: Guitar gnome (`guitargnomeboost`), AthleticGameObject
TrainSim (`trainboost`, docs/569). BBallHoop and BalletBarre `TrainSimBB.Run` (docs/11304, #1855, which also hooks the abacus and the mirror; both fixes can be on) add the trainee's Athletic gain and
body-shape multiplier before `DoLoop` and take them back after it (the trainboost shape with the shape multiplier as well; trainboost
says BalletBarre is not covered); Athletic `PushSelf` / `QuickBurst` tones undo in `Tone.End`, whose call on an unwound interaction
was not traced.

## Fix

- `chessbonusleak`: the hooks on the four `Run` methods open a watch (Sim's skill manager, skill, EA's amount) in a list and close
  it in a `finally`. While a watch is open, the hook on `SkillManager.ChangeSkillGainModifier` counts EA's own add (+amount) and
  undo (-amount) on that skill. When `Run` ends, returned or unwound, an add EA left is taken back with EA's
  `ChangeSkillGainModifier`, which is what EA's normal path does. All Sims, household included (EA's result restored, nothing faked
  or saved by us).
- What counts as EA's own: the amount fits and the caller is the `Run` body itself (first stack frame above the writer and the hooks
  on it). The amount alone is not enough: `LogicSkill.SkillLeveledUp` gives a Genius who reaches Logic level 1 a lasting
  `GeniusTraitSimSkillMultiplier - 1`. The game's data sets 1.3, so that share is +0.3 and no danger; the code's default is 1.5, and with
  a tuning mod that sets 1.5 it is the same +0.5. Before 1 Jan 2027 this fix counted by amount only and would have taken it away. The same
  amount from a trait won or lost during the game is not counted either.

**Save and load (repair, 1 Jan 2027, not yet run in game).** A running interaction is saved and goes on inside EA's `Run` after the
load (docs/242), unless a frame on its stack holds something the game cannot save. Two faults of the earlier builds:

- All four hooks kept an object of our own class (the watch) in their frame while `Run` slept. The game then refuses to save the
  Sim's whole task. The bonus was in the save, the action and EA's undo were not: +0.1 (chess, with the switch below) or +1.5 (toddler
  toys) stayed for good after the load. Without this mod EA takes it back. Now the frame holds only the Sim's own `SkillManager`; the
  watch is only in the list. `node tools/waiting-hook-locals.ts build/Ts3Fixes.dll` must name no `Chb` method.
- `chessbonustuned` (removed) made EA's add and undo +0.1/-0.1, from the dead tunable, instead of +0.5/-0.5. That needs the list to
  be there at the undo, and after a load it is empty: with the action saved, EA's -0.5 would go through raw and leave -0.4 for good.
  With EA's amount on both sides the sum is right whatever is loaded; the other way, a stored amount, would need our own save data
  for a bonus EA's code works with.

After a load the list is empty (it is also emptied when a world is left), so EA's undo in the resumed `Run` goes through as it is and
the end of `Run` takes nothing back.

Not fixed:

- A bonus left in an existing save. The game saves only one sum per skill, and Genius, Perceptive, Absent-Minded and traits changed
  since then are in it too, so our part cannot be told apart without a guess.
- A reset of a game that came from a load: no watch is open for it, so EA's bonus stays, as without this mod.
- A save made during one of these actions and loaded after this mod was removed, or after an update that changed these hooks: the game
  cannot find the hook's frame, resets the Sim once (docs/242 section 1), and the bonus stays.

Overlap: `activityboostsave` (docs/2039, another branch) takes the same chess +0.5 out of the save file. With the action saved, EA's
undo after the load would then leave -0.5. That switch is off by default for this reason since 1 Jan 2027; the two must not be on
together, and a save-and-load test of this fix needs it off.

An earlier version of this page said that the running interaction is not saved; that was wrong.

Cost: the hooks go in only when the switch is on at load. `ChangeSkillGainModifier` is not a per-tick method; with no open
watch the hook is one list count test. The caller is looked up only for a change of a watched skill by exactly EA's amount.

## Counters

| Slot | Meaning |
|------|---------|
| 30660 | chess bonus taken back after Run |
| 30661 | would: chess bonus left, `chessbonusleak` off |
| 30662 | toddler sibling bonus taken back |
| 30663 | sibling would |
| 30664-30665 | free (were `chessbonustuned`) |
| 30666 | errors |
| 30667-30679 | spare |

## Proof status

Forced repro `computerwhizchess-force`, queue `tools/harness/queues/force-computerwhizchess-1222.json`. The agent step
`chessbonus_force` runs, on an NPC with Logic, the path of a chess game unwound by a reset: the hook's `Run` start
(`Fixes.ChbBegin`), EA's own `ChangeSkillGainModifier(Logic, 0.5f)` (through the fix's hook, called by a
stand-in for the `Run` body), then the hook's `finally`
(`Fixes.ChbEnd`) with no EA undo. Off: +0.5 left, `would` 30661 up, verdict BROKEN. On: +0.5 during, nothing left, `undone` 30660
up, verdict FIXED. Errors 30666 at 0. Then:

- `ChessBonusCheck genius` sets the Genius value to 1.5 for the check (the game's data has 1.3), makes its own Sim with Genius and no Logic, opens a watch and brings Logic to level 1 through EA's code:
  the share must not be counted, and must still be there after a normal game and after a reset one (verdict FIXED, done 2).
- `ChessBonusCheck afterload` is arithmetic only: EA's add, the list emptied, EA's undo, the end of `Run`, for all four actions
  (verdict FIXED, done 4). It makes no save and proves nothing about what the game can save.

The saved frames were checked on the built dll (`tools/waiting-hook-locals.ts`: no `Chb` line). A real save and load during a chess
game is still to be played. The runs of December 2026 were made with the earlier code.
`PlayChess.Run` itself is not run (it routes
and animates); the toddler siblings share the same two helpers, the pure check covers the rules. Built from code, not yet run in game.

## Efficiency

No efficiency change: the touched paths (`PlayChess.Run`, the toddler Runs, `ChangeSkillGainModifier`) do no repeated scan or lookup.
