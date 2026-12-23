# 12387: families in town live on

Status 2026-12-23: decompiled, built, NOT RUN. Code: `mods/ts3fixes/src/TownFamilies.cs`; `youngfamily` runs inside `SplitPartnerHook` (`HouseholdLogic.cs`).

| Switch | Kind | EA | Now |
|---|---|---|---|
| `youngfamily` | EA bug | A story split takes one grown-up out and sets his `Partner` to null; own children stay behind. The relationship still says Spouse. | Partner and own children under age go along into a free house, or nobody moves. |
| `falsefarewell` | EA bug | A family that only loses its house stays in town, but phones with the text for moving to another town. | That call is left out. The newspaper reports the move correctly. |
| `homelesskin` | beyond EA | A free house goes to a random homeless family. | First to one with friends, lovers or close relatives living in a house in town; if there is none, EA's pick. |
| `babyfit` | beyond EA | Household and parents of a story baby or adoption are random. | If EA's draw is valid, up to three more valid ones are drawn and the best suited couple is kept. |

## Rules of youngfamily

- A child stays when another parent of it stays in the house.
- Nobody moves when a member is pregnant (EA's own rule for the leaver), when no grown-up would be left, or when EA's "Move In Household (new)" action finds no house. That action also keeps EA's reserve of empty houses.
- A played Sim, or a partner of one, among the leavers: the switch does nothing.
- A leaver without partner and children in the house moves as in EA, homeless at first. `homelesskin` then helps him.
- EA's lower weight for splitting couples (0.2) is kept, so such moves stay rare.

## Our own numbers (babyfit)

4 candidates, 8 draws at most, a parent's Family-Oriented +2 or Dislikes Children -2, -1 per child the parents have, -2 without a bed for the child. An invalid first draw stays invalid, and only candidates with the same action weight compete, so the number of babies stays EA's.

## Other mods

simler90's core replaces `SplitHousehold.Execute`, `MoveInHousehold` and `AddSim`. The installed bodies run. Its split turns a couple into exes; with `youngfamily` there is no couple left to split. It gives the new household 10 % of the money per person who leaves in its own body, here only for the leaver. Its additional nightly pregnancy draw already weighs the same traits and is not touched.

Without that core, EA's own birth rule refuses every couple, so `babyfit` does nothing until #1597 is merged. Merge order does not matter.

## Save

Nothing of ours is stored: households, homes and partners are what EA writes.

## Tests

`youngfamily-force`, `falsefarewell-force`, `homelesskin-force`, `babyfit-force`, then alone `youngfamily-save` (the family moves, save, load in the same session: household, partner, child, home, nobody in two households), queue `townfamilies-1223`. Not covered: pets, a town without free houses (pure rule only), the old house standing on a lot, a real birth, the town after weeks.
