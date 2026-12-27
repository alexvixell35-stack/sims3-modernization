# 2223: Gardening journal, the Money Tree row outside English

2026-12-19. Static: decompiled game code, found by the `localized-compare` rule of `tools/static/ea-shapes-1219.py`
(round 2). Forced test `moneytreejournal-force` passed in game on 2026-12-27 (off BROKEN, on FIXED).

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switch: `moneytreejournal` (default on). No `hh` variant: the fix changes one text column of a journal tab and nothing a Sim,
household or save holds. Code: `mods/ts3fixes/src/MoneyTreeJournal.cs`, rule in `MoneyTreeJournalCore.cs`, self-check
`tools/selftest/moneytreejournal` (12 rows, 5 mutants). Counters 12150-12152 (reservation `fixes-12150`).

## 1. The bug [verified]

`Gardening.SecondaryTabs` builds the skill journal's plants tab: one row per entry of `mHarvestCounts` whose
`PlantDefinition` exists, with columns name, harvest count and "best". For the Money Tree the best column should be the
largest money bag (`EAText.GetMoneyString(mMoneyBagLargestValue)`, sorted by that value); for every other plant it is
the best quality. EA picks the Money Tree with

    if (plantDefinition.Name == "Money Tree")

`PlantDefinition.Name` is `Localization.LocalizeString(LocalizationKeyPlantName)`, the translated name. EA's own test
elsewhere in `PlantDefinition` compares the internal `PlantName` with "Money Tree". So the row is right only when the
game language translates the plant as exactly "Money Tree". In every other language the Money Tree row shows
"None harvested" or a quality, and the largest money bag the skill tracks is never shown in that tab.

## 2. The fix

`Gardening.get_SecondaryTabs` is swapped, only when `moneytreejournal` is on at load (`ApplyTuned`). EA's getter runs
unchanged and its list is returned; with the runtime switch on, its Money Tree row gets EA's money column:

- the row index is EA's own row order: the keys of `mHarvestCounts` in dictionary order, skipping keys without a
  definition (`MoneyTreeJournalCore.Row`), and the list must hold exactly that many rows (`Rows`);
- a Money Tree whose translated name is the English literal is left as EA built it (counter 12151);
- otherwise column 2 becomes `EAText.GetMoneyString(mMoneyBagLargestValue)`, sort value the same number, tooltip the
  plant description, as in EA's branch (12150).

Fields missing (another game version): not installed, a tuned-log line says why. Any surprise (row count, missing
column, exception): EA's list as built, counter 12152.

## 3. Proof status

Built from code (the ts3fixes package builds; CI builds the release), offline self-check green. Forced in game on 2026-12-27: for one
call the Money Tree has another plant's name, as in a game language other than English. Off, its row shows "N/A" and sorts
as -1; on, it shows the largest bag. Not checked in a real non-English game; counter 12150 counts each fixed row there.
