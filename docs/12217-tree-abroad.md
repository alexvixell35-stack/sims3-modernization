# 12217. Relatives at home cut out of the family tree during a trip (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TreeAbroad.cs`, checks in `TreeAbroadChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Only less is cut, never more.** The fix takes entries off EA's list of Sims to cut out before that list is used. It adds nothing to it, changes no link itself and removes no Sim and no travel record.

**What it cannot do.** Links that an earlier trip has already cut are not in the save any more and are not restored.

**Where the numbers come from.** Three links for a living resident and one for a dead one are EA's tuning values; they are not changed.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `treeabroad` | on | 114000 / 114001 / 114002 | during a trip the daily clean-up of the family tree no longer cuts out relatives who live at home |

114003-114029 are spare.

## treeabroad

- Cause: once a day every Sim more than three links away from a resident of the world is cut out of the family tree, and his travel record is deleted. On a trip the residents are those of the travel world; neither the travelling family nor anybody at home counts. The family tree that is edited there is the one the home world gets back.
- When: A trip of a day or more to a world where the family has a relative: a spouse who comes from there, or a child with a local. Grandparents, aunts and uncles, nephews and nieces at home then lose their parents, children and siblings in the tree. Without such a relative nothing is cut.
- Fix: in a travel world the walk through the tree and its distances stay EA's, but an entry is not cut out when this world cannot judge it: the Sim's home is another world, there is no description of him here, or one of his direct relatives is such a Sim (cutting him out would cut that link too). Residents of the travel world who are too far from everybody are still cleaned up there. At home EA's clean-up is unchanged, so it still limits the size of the tree.

## Overlap

- simler90's core mod changes the same method, `Genealogy.Expand`: entries of another world, or without any Sim behind them, are neither walked through nor cut. His version still cuts a resident of the travel world who is directly related to somebody at home, and with him that link (seen in game 2026-12-24, switch off: 2 of 3 links left, all 4 travel records left). The fix looks at what the installed body has put on the cut list, so it covers that case too; with his mod it has nothing else to do.
- `CloudedIdentityUrn.cs` hooks `Genealogy.PurgeDistantGenealogyRelations`, the caller, to add urns to the starting points. That is another method; both work together.
- The open branch with `stepfamilyrules` hooks `Genealogy.ClearAllGenealogyInformation`, which runs later and only for the entries that are left on the list.
- NRaas Overwatch repairs one-sided links; this fix makes none.

## Looked at and left alone

- At home, relatives in other worlds more than three links away from every resident are still cut out. That is how EA keeps the tree bounded.
- The tree symbol that does nothing when clicked, from the same player reports, is not explained by this.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
