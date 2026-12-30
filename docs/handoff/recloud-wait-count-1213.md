# Handoff recloud-wait-count-1213

Built: handle wait lines and counters 9340-9341 (docs/370 sec. 227), report only.
Taken out: the muted load-reference listeners of 09d4e656d. ErrorTrap could delete an object whose only holder is on a lot paged in during its scan. No switch, no counter 9342.

Open:
1. "Collection was modified" in ErrorTrap's load scan. Fix to build: index loops in `DereferenceController.Perform` and `ObjectLookup.BuildReference`, and no delete step while a lot is out.
2. Not run in game. A normal clouded run should show `recloud: drop-wait released` and `cause=` on the deferred line.
