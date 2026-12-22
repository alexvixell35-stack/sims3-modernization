# 7001. Mermaid tails and dive outfits (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SpecialOutfits.cs`, checks in `SpecialOutfitsChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified,
decompiled] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `mermaidagedowntail` | `kMermaidAgeDownTail` | on | 59020 / 59021 / 59022 |
| `mermaidtailfresh` | `kMermaidTailFresh` | on | 59023 / 59024 / 59025 |
| `diveoutfitfresh` | `kDiveOutfitFresh` | on | 59026 / 59027 / 59028 |
| `mermaidcolorcap` | `kMermaidColorCap` | on | 59029 / 59030 / 59031 |

59032-59039 are spare.

A special outfit (tail, snorkel, scuba, costumes) is a full copy of the Sim with other clothes: hair, face and skin included. It is made
once, stored under a name and reused.

## mermaidagedowntail

`SimBuilderTask.FinishOutfitSwap` removes every special outfit when a Sim changes age. `AgeUp` makes a new tail, `AgeDown` does not. After a
Young Again potion the mermaid's `TailSwapHelper` finds no tail and does nothing, so she swims and dives on legs until a birthday, the
tattoo chair or a colour change.

Fix: `OccultMermaid.PutOnTailWithSpin`, `PutOnTailWithoutSpin` and the state machine version make a missing tail first, with EA's
`CreateTailOutfit`. That also repairs saves where the tail is already gone, and any other way to lose it. EA makes snorkel and scuba
outfits at the same moment.

`AgeDown.Execute` has no path without the animation: it always queues the interaction. The lead that named it was wrong.

## mermaidtailfresh, diveoutfitfresh

`CASLogic.SaveSimToWorld` writes the Sim back at the end of every CAS session (mirror, dresser, stylist, plastic surgery, resort spa and so
on). It copies the special outfits as they were. The tattoo chair makes the tail again itself, so EA knew.

Fix, after `SaveSimToWorld`:

- a mature mermaid's tail is made again;
- for every Sim these stored outfits are dropped, and EA makes them again at the next use: snorkel, scuba (both), beekeeping, ballet
  and scout practice, and the children's dress-up costumes.

Skipped: a Sim that wears a special outfit now, and a pregnant one (her outfits live in a second list, and a special outfit made then would
land in the wrong list). EA's mermaid mode in CAS is left alone, it makes the tail itself. An outfit that went stale before this fix is
refreshed at the next CAS session.

Not covered: slumber party pajamas and the trick-or-treat costume. EA picks those at random, so dropping them would change what the
Sim wears.

## mermaidcolorcap

`UpdateOutfitColors` uses each colour's number as an index into four pattern names. `ExtractOutfitColors` can return more when a
part has several multi-colour patterns. EA's own parts do not, custom content can. Colours after the fourth have no pattern to go to
and are ignored.

EA applies the part once per colour. Doing it once for all would be cheaper, but it runs only when an outfit is made, and the result of
one combined pass cannot be compared without a game run. Not changed.

## What "fixed" counts

`fixed` goes up only after the hook has read the changed state back. When it is not there, `errors` goes up instead. Read back: EA's method says it made the tail
and the outfit is listed, or the dropped outfit is no longer listed. `mermaidcolorcap` shortens an argument, so there is nothing to read back.

## Forced repros

| Repro | What it does | Off | On |
|---|---|---|---|
| `mermaidagedowntail-force` | An NPC mermaid without a tail puts it on | no tail | tail |
| `mermaidtailfresh-force` | An old outfit is stored as the tail, then the step after a CAS session runs | kept | made again |
| `diveoutfitfresh-force` | The same with a snorkel outfit | kept | dropped |
| `mermaidcolorcap-force` | Colours a part with six colours | error | no error |

A test step cannot open CAS. Two repros call the fix's own step after `SaveSimToWorld`; the hook itself is covered by the live check only.
