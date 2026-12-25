# 12399: relatives in the relationship panel and on the phone

Status 2026-12-25: decompiled, built, NOT RUN. Code: `mods/ts3fixes/src/Kinfolk.cs`.

| Switch | Kind | EA | Now |
|---|---|---|---|
| `relrelatives` | EA bug | The family button of the relationship panel lists the members of the own household only. The same entry already holds EA's family word (daughter, cousin, mother-in-law), unused for the filter. | An entry with a family word is listed too. Housemates stay in. |
| `kinnews` | beyond EA | A household is phoned about an old Sim, a death or a family that leaves town only when a member is friend, lover, ex or enemy of that Sim (of one Sim of that family). | Blood relatives whom a member has met count too. |

## relrelatives

- Display only: EA builds the list new each time, nothing is saved.
- Works for Sims in town and for the entries of Sims in other worlds (both carry the family word).
- Only Sims who have a relationship with the selected Sim are in the panel at all; relatives never met stay out.
- EA has no family word for a husband or wife, so a spouse who lives elsewhere is not added.
- The panel picks the mouse handler of a portrait by the same mark, so a right click on a relative's portrait now moves the camera there, as for housemates. `relportraitcam` (#1819) does this for all other portraits, in the other handler: no click is handled twice. `familytitleskip` (#1819) leaves out the family word only for Sims who are no kin.

## kinnews

- Relative = EA's own `Genealogy.IsBloodRelated`: ancestors, descendants, siblings, aunts, uncles, nieces, nephews, cousins. No in-laws, no step family.
- Met = any relationship above "stranger". Friends, lovers, exes and enemies are EA's own case.
- After EA's handler, and only when EA placed no call, EA's own call is placed once for the household. So one call per event, as in EA.
- Handlers: `OnSimGettingOld`, `OnSimDied`, `OnMiniSimDied` (a relative who lives in another world), `OnFamilyMovedAwayFromTown` (a whole family leaves town: one call when at least one of them counts, read before EA empties the household). `HasSignificantRelationship` is not changed: story progression uses it as a weight for who dies or moves.

EA's texts, read in the shipped string tables: none says "friend". Old age: "... is getting pretty old and won't live forever. Now might be a good time to consider paying a visit". Death of old age: "... has passed on". They fit a relative. The one for hunger speaks of "neighbors", which also fits.

Left out:

- Five deaths (transmuted, jelly bean, shark, scuba drowning, dehydrated mermaid): the handlers ask for a text that the shipped tables do not hold under that name. No call of ours for those; EA's own call for friends is not touched.
- "Moved away": the text for one Sim would fit, but no code of the game sends `kSimMovedAwayFromTown`, so that call never comes, for friends either. `falsefarewell` (#2085) drops the "moved away" call that EA places without a text for a missed call, when a family only leaves its house; ours has that text, as EA's own call has, so it goes through.

## Other mods

simler90's core replaces the getter that builds the panel's list; the hook runs the installed body first and only adds the mark. It does not replace the handlers in `Notifications`.

## Tests

`relrelatives-force`, `kinnews-force`, both SIMULATED in one command each, queue `kinfolk-1225`. Not covered: the drawn panel, travel entries, the ringing phone, a real death or move, `OnMiniSimDied`.
