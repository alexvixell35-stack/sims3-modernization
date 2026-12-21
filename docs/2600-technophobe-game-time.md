# 2600. Technophobe game length (technophobegame, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `technophobegame` (tuning `kTechnophobeGame`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/TechnophobeGame.cs`, check
`Fixes.TechnophobeGameCheck run|result` (`TechnophobeGameChecks.cs`).

**This switch wires up a tunable EA tuned but never read.** With it on, a Technophobe Sim's computer game, video poker
and tablet game sessions end after EA's tuned 20 minutes instead of 50.

## What EA left unwired

- [verified, decompiled `Computer`] `Computer` declares two tunables for the Technophobe trait (`AntiTV`):
  `kTechnophobeTraitMaximumChatTime` ("Maximum amount of time that a Technophobe Sim will chat on the computer") and
  `kTechnophobeTraitMaximumGameTime` ("... will play computer games").
- [verified, extracted tuning, not committed] the shipped `Computer` tuning sets them to 50 and 20 minutes.
- [verified, whole-tree search of the decompiled assemblies and an IL sweep] nothing reads `kTechnophobeTraitMaximumGameTime`.
- [verified] `Computer.PlayComputerGames.LoopDel` and `Computer.PlayVideoPoker.LoopDel` end a Technophobe's session when
  the loop's lifetime passes `kTechnophobeTraitMaximumChatTime`. The chat interactions (`ChatSpecific`, `ChatRandom`) use
  the chat limit too, which is correct for them.
- Sibling [verified, decompiled `Sims3.Store.Objects.Tablet`]: `Tablet.PlayGameOnTablet.LoopDel` ends a Technophobe's
  tablet game at `Computer.kTechnophobeTraitMaximumChatTime` (other Sims play for the tablet's own `kGamingDuration`, 120).
  It is the same mistake: a game loop that uses the chat limit.

## Fix

The three `LoopDel` bodies are swapped (method-body swap, no original stub needed). Each runs EA's own body line for line,
with `kTechnophobeTraitMaximumGameTime` in place of the chat limit: the imaginary friend cancel on the first tick, the
`kPlayedVideoOrComputerGame` and NerdShop events, and on the tablet its `kGamingDuration` (read at use) and full-Fun exits.
EA's comparisons are kept (`>` on the computer, `>=` on the tablet). No EA tuning value changes.

- Player orders: not blocked or redirected. The Sim plays; the session ends at EA's tuned game length, as a chat already
  ends at the chat length.
- Scope: all Sims, household included. This restores a tunable; it is not a teleport, a fake or a save change
  (CLAUDE.md, docs/1024).
- Cost: the hooks go in only when the switch is on at load; per loop tick one trait test, as in EA's body.
- Unbounded worlds: per-interaction work only; nothing tied to world size.
- Overlap: `Computer.PlayComputerGames.Run` is swapped by docs/589 (`BCgtHook`); `LoopDel` is a different method, so the
  two do not stack.

## Counters

| Slot | Meaning |
|------|---------|
| 13700 | a session ended at the game limit before EA's chat limit would have ended it, NPC |
| 13701 | the same, household or selected Sim |
| 13702 | errors (tablet `kGamingDuration` not readable; EA's code default 120 used) |

## Proof status

Not run in game. Offline: build, refs-resolve-check, check-live-map, and the check rows. Force test to run later: give a
Sim the Technophobe trait, push Play Computer Games (and Play Video Poker, and Play Game on a tablet), and note the loop
lifetime at exit. Off: about 50 sim minutes. On: about 20, and 13700/13701 count up.
