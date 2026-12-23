# 8202. Painting, drafting and sketching (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HobbyPaint.cs`, checks in `HobbyPaintChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `paintlevel10` | on | 69050 / 69051 / 69052 | EA's own odds for brilliant and masterpiece hold at level 10 too; the rest are normal paintings |
| `paintingartist` | on | 69053 / 69054 / 69055 | the painter of an imported painting may name it, and it gets its bonus when he dies |
| `galleryswap` | on | 69056 / 69057 / 69058 | a sold painting that goes to the art gallery can be looked at there, and replaces only a picture that hangs there |
| `stilllifelater` | on | 69059 / 69060 / 69061 | a still life that was interrupted counts when it is finished with Continue |
| `takepaintingkeep` | on | 69062 / 69063 / 69064 | a finished painting or draft stays where it is when the inventory refuses it |

69065-69079 are spare.

## paintlevel10

- Cause: PickPainting uses the number 10 for two things, the painter's level and the list of brilliant paintings; a normal roll by a level-10 Sim comes back as 10 and is turned into brilliant.
- When: From level 10 on no painting is normal again: each is worth 1.5 times as much and brings the "brilliant" notice, and Proficient Painter does itself. The tuned 20 percent (40 with Proficient Painter) is not used. Drafts of level-10 stylists and interior designers go through the same method, and sketches of level-10 painters are all brilliant, although the game has no brilliant sketch at any other level. Portraits, still lifes and paintings from memory use another path and were always right.
- Fix: the quality EA rolls is kept. For a normal roll at level 10 EA's own pick runs on the level-10 list while it holds no brilliant pictures; if no normal one is left there for that skill or career, it picks from level 9. Sketches by a level-10 painter are normal, as at every other level. The University choices "brilliant" and "masterpiece" stay as they are. Stock of the consignment store and the art club use the same method and follow.

## paintingartist

- Cause: ImageObject.CanName and AppreciateDepreciateDailyUpdate read the field, not the Artist property that looks the painter up.
- When: A painting imported before its painter is known keeps an empty field until something else asks for the artist.
- Fix: both methods first ask for `Artist`, which fills the field.

## galleryswap

- Cause: the swap never marks the new painting as hung, which View needs; it also takes any canvas of the lot, one on an easel too, and any picture whatever its size.
- When: Half of all paintings sold by hand go this way in a town with an art gallery. If the picked canvas stands on an easel, the easel keeps a destroyed canvas; a Sim painting it loses it.
- Fix: EA's swap with four conditions: the picture to replace stands on nothing, nobody uses it, no home owns it, and the new one is not bigger. A gallery that the active household owns is left alone. The new painting is marked as hung with EA's own method. With nothing to replace, the canvas is destroyed as before.

## stilllifelater

- Cause: only the first run of Paint Still Life sends kPaintedStillLife; Continue is the plain Paint interaction.
- When: Cancel a still life once and the wish for it is not fulfilled by finishing it. Portraits are safe, because the canvas remembers its subject.
- Fix: the hook remembers a canvas whose still life ended unfinished and sends EA's event when that canvas is finished by another run. This memory lasts until a world is loaded (another save, a trip): a still life begun before that and finished after it still does not count.

## takepaintingkeep

- Cause: Take Painting and Take Draft destroy the picture when the inventory does not accept it.
- When: It needs an inventory with a limit that is full, so it is rare; the loss is final.
- Fix: the inventory is asked first with EA's `CanAdd`. If it refuses, the painting fades in again on the easel and the draft stays on the table.

## Overlap

No other ts3fixes switch swaps these methods. #1636 (`artsoldnull`) works on the sale of a painting with an unknown painter. docs/data/mod-method-diff.csv lists none of them, so simler90's core mod does not replace them as far as that list shows.

## Looked at and left alone

- A home easel that is blocked by the unfinished work of a Sim who died or moved out: autonomy could scrap it, but that would destroy something the family may want to keep. The player can scrap it with one click.
- If the seller leaves the world within five sim-minutes of a sale, the alarm that ends in `galleryswap` dies with him and an invisible canvas stays. Separate, rare, already on an earlier list.
- The drafting table is blocked by another Sim's unfinished draft until somebody scraps it. Same question as the easel.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
