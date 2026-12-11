# 896. dreamcleanup: the after-Update woken-node step uses one set per list, not a List scan per node (2026-12-11)

Status: **built from code, exact, no switch, NOT RUN in game.** Branch `fix/dcafterset-1211`. Ranking that found it: the
non-routing sim-thread cost table of 12-11 (eff-rank-1211, row "wish engine").

## 1. Cost [measured, stall-watch samples, fork logs 12-05..12-11]

`System.Collections.Generic.List`1.Contains < Ts3Fixes.Fixes.DcAfterUpdate < WlMgr.Update <
EventTracker.ProcessEventOrig` and `DefaultComparer.Equals < DcAfterUpdate` / `< DcIndexHas < DcAfterUpdate`: stall
episodes of 170-340 ms in 3 runs (phase-20261207-0709, 20261209-2043, 20261210-0308). The hitch ranking first gave this
frame an 8.85 s hitch; that hitch is a GC (`GC_reclaim_all`, `gc +1`), its sample carried over from an earlier stall, and
the ranking scripts now reset samples at each `sim iteration finished` line and drop hitches with a GC in them.

## 2. Code [verified, our source]

`dreamcleanup` (ON since v0.3.4, docs/580 §18) wraps every `DreamsAndPromisesManager.Update` (WlMgr hook). After EA's
Update, `DcAfterUpdate` looped over the nodes that were sleeping before and, per node, called `active.Contains(n)` and
`sleeping.Contains(n)` on EA's lists: O(S x (A + S)) per Update of every wish manager. Wish node classes
(`ActiveNodeBase`, `ActiveDreamNode`) do not override Equals [verified, decompiled: only the nested NodeSubject and
DataListEntry do], so `List.Contains` is reference identity.

## 3. Fix

`DcWokeCore.Woke(wasSleeping, active, sleeping)` builds a reference set of the sleeping list once, and of the active list
only when some node left the sleeping list (most Updates wake nothing), then returns the woken nodes in the old order.
`DcAfterUpdate` files those as before (`DcRefile(true, true, false, ...)` is the old call with the two Contains answers
already known). O(A + S) per call. The game's mscorlib has no HashSet: the set is a Dictionary with a reference comparer.

## 4. Static review (where results differ from EA / the old code)

None: the same nodes in the same order are filed, the same counters move ([2805] filed, [2806] switch off). The only change
is the cost of the membership tests. EA's own Update is untouched. Selftest `tools/selftest/dcafterset` compares the new
rule with the old one on 400 random lists (duplicates and nulls included) and checks reference identity under an Equals
override and identity-hash collisions (20,000 look-alike nodes). Mutants: 7 hand mutants, 6 killed, 1 equivalent
(`GetHashCode` through the object's own override: same answers, only slower).

## 5. Pre-mortem

- *A node list holds a type whose Equals is not identity* (a mod's node subclass): the old List.Contains would treat equal
  look-alikes as one; the set does not. No EA or known mod node overrides Equals; a refile of a node that is really still
  sleeping is impossible because the very same object is tested.
- *Allocation*: two dictionaries per Update that has sleeping nodes; the active one only when something woke. Smaller than
  the old cost once S is above a few dozen; in small managers both are negligible.
- *No switch*: the change is an exact rewrite of our own shipped loop (user rule: fix loop logic and per-tick O(n^2) in code
  we touch); no game behaviour can differ, so a switch would only keep the slow path alive.

## 6. Proof plan

Held Isla Paradiso soak A/B `dcafterset1211new` (this branch) / `dcafterset1211old` (upstream/main, v0.3.4 code):
dreamcleanup counters [2805] and [2806] equal in kind, no `DcAfterUpdate` frames in stall samples on the new arm.
