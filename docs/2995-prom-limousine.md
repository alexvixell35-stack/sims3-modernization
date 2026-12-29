# 2995: the limousine for the prom leaves the date behind

ts3fixes `promlimo` (tuning `kPromLimo`), default on. EA bug, not in simler90's core. Code `mods/ts3fixes/src/PromLimo.cs`, repro
`promlimo-force`. Found from a player's report: "my sims never get into the limousine together if the date happens to be on the lot. The
date will typically not get to the prom independently, either. They will appear in a greeting card photo, though."

## Cause

[verified, decompiled `PromSituation`, `CarpoolManager`]

1. At 16:00 EA sends the date of every teen of the played household to the house (`OnPushDatesToActiveHousehold`).
2. At 16:45 the limousine sets out. Its list of riders is made then: every teen who stands on the home lot (`GetSimsRequiringCarpool`).
3. At 17:00 it arrives. Only the Sims of that list are told to get in. A visitor is told only with at most one thing left to do.
4. The town's teens are sent to the prom by themselves (`PushAllNpcTeensToLocationOneShot`), but not a teen whose date is played: that
   date is expected to ride in the limousine.
5. The limousine waits until 18:00 for every teen on the lot, then it leaves.

So a date who comes after 16:45, or who is busy, is told nothing by anybody. The played teen sits in the limousine until 18:00 and
spends the prom alone. The photo shows the date all the same.

The limousine also has the address of the house where the household lived when the prom was planned, three days before (`mStartLotId`).
Careers and schools order their cars anew after a move; the prom does not. After a move, or when another household with teens is played,
it stops at the old house.

## Fix

- When the limousine has arrived (`CarpoolWithDriver.SetOnCarEnteredDelegate`, called once, after the list of riders is made anew): the
  date of each played rider who is on the lot, not told yet and not in the car gets EA's own "Get In", with the priority EA gives a
  visitor.
- When a played teen enters the prom (`PromSituation.AddSim`): a date who is not there, not on the way and not in the limousine gets
  EA's own "Go to Prom".
- When the limousine sets out (`CarpoolData.PickupSims`): its address is the house the played household has now.

School buses and the cars of careers are left alone: all three look whether the car is the one of the prom. Only dates who are not
played are told anything; the played teens do what EA and the player tell them.

## Proof

`promlimo-force`, 2026-12-29, Bridgeport, simler90's core loaded, one game: a prom of today, a new teen of the household at home, a teen
of the town as the date. The real limousine drives up.

| | off | on |
|---|---|---|
| the played teen is at the prom, the date is not | nobody tells the date | the date is sent there |
| the household has moved since the prom was planned | drives to the old house | comes to the new house |
| the date comes to the house after the limousine set out | not told, stays behind | told, gets into the limousine |
| verdict | BROKEN | FIXED |

The played teen is told by EA in both arms.

Existing saves: nothing is written. A prom that is planned already works.

## Looked at and left alone

- The photo with a date who is not there: EA uses the date wherever they are.
- Asking by phone checks only the date of the one who is called. It needs a second question within the seconds the phone rings.
