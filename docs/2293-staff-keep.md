# docs/2293: NRaas Overwatch empties the resort staff records at every load (`staffkeep`)

ts3fixes `StaffKeep.cs`, switch `staffkeep` / `kStaffKeep`, on by default.

## What happens

`ResortWorker.mWorkerInfo` keeps one record for each resort post: the hired Sim, the Sim on shift and the uniform. NRaas Overwatch's
`CleanupServicePools` runs after every world load. It swaps a record for an empty one when the Sim on shift
(`CurrentSimDescriptionID`) is not found. With nobody on shift that id is 0, so the post loses its hired Sim and its uniform. EA's next
pass (`ResortWorker.ValidateWorkersInternal`) then hires a Sim from the pool. [verified, decompiled Overwatch 123 and EA 1.67]

Without Overwatch the records stay as they were saved, and this fix changes nothing.

## The fix

When a world is loaded, the records that name a hired Sim are remembered. One look a sim minute, ten at most, finds the records that were
swapped and puts them back once. If another Sim's shift began in the meantime, only the hired Sim and the uniform are written back. A hired Sim
who no longer exists, or a post that is gone, is left to EA.

## Test

Repro `staffkeep-force` (`Baseline-IP-1229`, Isla Paradiso, Steam 1.67, Overwatch 123): all 6 staffed posts got uniform 1, then one save was
loaded with the switch off and with it on.

| Switch | Posts with the same Sim | Posts with nobody | Uniform kept | Verdict |
|---|---|---|---|---|
| off | 0 of 6 | 6 | 0 | `verdict: BROKEN` |
| on | 6 of 6 | 0 | 6 | `verdict: FIXED` |

Not run: the case where another shift began before the records were put back.
