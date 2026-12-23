# 7501. Photography (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PhotoFixes.cs`, checks in `PhotoFixesChecks.cs`. A swap is installed,
with an original stub, only when its switch is on at load. No tuning value changes. All code and data claims are [verified, decompiled and
EA's Photography table] unless marked otherwise. All switches are on by default.

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `photocollections` | `kPhotoCollections` | 64040 / 64041 / 64042 |
| `phototripcount` | `kPhotoTripCount` | 64043 / 64044 / 64045 |
| `photoworldname` | `kPhotoWorldName` | 64046 / 64047 / 64048 |
| `photosubjectgone` | `kPhotoSubjectGone` | 64049 / 64050 / 64051 |
| `photoscorestuck` | `kPhotoScoreStuck` | 64052 / 64053 / 64054 |
| `photorawscore` | `kPhotoRawScore` | 64055 / 64056 / 64057 |
| `phototellnow` | `kPhotoTellNow` | 64058 / 64059 / 64060 |
| `photoand` | `kPhotoAnd` | 64061 / 64062 / 64063 |
| `photofastscore` | `kPhotoFastScore` | 64064 / 64065 / 64066 |

64067-64079 are spare. The error slots are reserved.

## photocollections

- **Everyday Moments** contains two hidden subjects, `Maid` and `RepairMan`. The camera and the picker refuse hidden subjects, but
  `HasCompletedCollection` asks for all of them. The collection can never be complete. Fix: hidden subjects do not count, also not in the
  "N left" message.
- **Five names in EA's list match nothing.** They are put right in memory after EA has read the list:

| Subject | EA wrote | Exists | Effect |
|---|---|---|---|
| `DropaStones1` | `DropaaStoneC` | `DropaStoneC` | Collectables can never be complete |
| `Decorations` | `DecorationCollectorCount` | `DecorationsCollectorCount` | Home Sweet Home needs an Ambitions object |
| `MysticArchitecture` | `PotionShopConsignmentStore` | `PotionShop` | the elixir shop does not count |
| `MagicObjects02` | `MagicJellyBeanBush` | class `JellyBeanBush` | the bush does not count |
| `MagicObjects04` | `PhilosophersStone` | class `PhilosopherStone` | the stone does not count |

`MagicObjects03` names `OrbOfAnswers`. No class of that name was found, so it is left alone.

**Install order (2026-12-23).** The names are put right from a hook on `PhotographySubjects.GetDefinition`. It used to go in from
`ApplyTuned`, after EA's start-up had read the opportunities and wishes, which call that method, and `Patch` refused it ("already compiled").
So up to then only the hidden-subject part worked; the runs of 12-22 and 12-23 say so themselves (switch on: "DropaStones1 asks for
DropaaStoneC"). The hook now goes in from `Apply` and `ApplyTuned` arms it. The repro's verdict now reads the five names too. Not run in game
since this change; the applied log must say `PhotographySubjects.GetDefinition: ok`.

Collections that are already finished in a save count once the skill is looked at (see the next section).

## phototripcount

The number of finished collections is counted once and then kept. The merge after a trip copies the records, not this number, so a
collection finished abroad never counts toward the Shutternut challenge at home. Fix: it is counted again after the merge, and once per
skill and game session, which repairs old saves. The count is only ever raised. With `photocollections` alone the session count still runs.

No other skill keeps such a count (grep).

## photoworldname

The place in a photo's tooltip is asked for on the first look, and EA then stores the name of the world that is loaded at that moment. A
photo from China that is first looked at at home names the home town for good. Fix: the name is stored when the photo is taken. A photo from
a travel world whose name is missing, or is that of the loaded home world, gets EA's own full name for its world
(`HudModel.LocationName`). The origin itself was always right, so opportunities are not affected.

## photosubjectgone

`GetSubjectSims` hands out null for a Sim who cannot be found. The interior designer's rating of a homemade photo then either throws or gives
a "personal item" bonus to a client without a partner. Fix: the nulls are left out, as EA's sculptures and paintings do.

Follow-up, low: `Photograph.OnReminisce` passes the same unchecked result on.

## photoscorestuck

Whoever takes a photo waits until the rating task has cleared a static marker. The task clears it only after a run without an exception. If
it stays, every later rated photo waits forever, also in the next save. Fix: the marker is cleared whenever the run ends, and at world quit.
The same goes for the note of `ScreenGrabHelper.GrabScreen` when that call itself fails. Very rare.

## photorawscore

The camera multiplies the stored result of a subject (its scale, x20 for a new subject). Subjects that are made of other subjects then add
these multiplied numbers, but only for parts that were rated earlier. Which subject wins depends on the order of EA's list. Fix: the camera
gets a copy. **This can change which subject the camera names** when a compound subject competes with another.

## phototellnow

EA asks for newly finished challenges before it sets their flags, so the message comes with the next new subject or Sim. Fix: it asks
once more when a flag has changed.

## photoand

"A and B" means the objects that are both. EA builds that overlap but gives up at the first object that only the second part has. With the
parts swapped the same picture passes. `InteractionNamed` adds the object in use to its result, so "maid at work" and "mummy having a snack"
fail whenever that object is in view. Fix: when EA refuses, the overlap is built without giving up; it must not be empty. The result does not
depend on the order. What EA accepts stays exactly as it is.

## photofastscore

While the viewfinder is open, all subjects (up to 468 rows) are rated again and again. EA calls each through reflection, and 134 rows search
up to four texts in the class or object name of every visible object. Fix: each row is called through a delegate, and the answer "does this
row match this name" is kept per name. **Same objects, same order, same scores.** The forced repro compares every subject both ways and
prints both times. The saving is not measured yet.

Enum and number arguments are still read from text by EA's methods (about 60 rows, one read per pass each): left as it is.

## Not built

- Photographer's Eye Sims taking photos on their own: EA wrote the tuning but registers the interaction nowhere, it seems on purpose.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. For `photofastscore` "BROKEN" only says that EA's way ran.
