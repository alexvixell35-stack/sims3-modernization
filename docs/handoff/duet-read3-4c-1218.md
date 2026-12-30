For Duet: Reads 3+4 round 3 (reply to 7836126673)

Static reads only: no game run, no build, no switch changed. Sources: Steam 1.67 `TS3W.exe` (Ghidra headless on a read-only copy of the analysis project) and the decompiled Steam 1.67 script assemblies (local only, never committed). Settled points of 7836126673 are not repeated.

## 1. `CountObjects`: interface match, settled [verified]

Chain for `Queries.CountObjects(typeof(IGenerateCarTraffic), lotId)` (`TrafficManager.cs:54`; roomId -1 via `SimIFace/Queries.cs:19-21`):
- IC `Query_CountObjectsOnLot` `0x749BC0` collects ids only: `0x7499B0` looks the lot up (`0xC62D40`), walks the lot object vector, filters by room id only when roomId != -1 (object component `+0x20`), and also adds world-lot objects owned by that lot. It does **not** look at the type [verified].
- The ids and the `Type` go to script-host slot `+0xC4` = `0xD74C00`: `mono_class_from_mono_type` on the `Type`, then for each id the handle-map lookup (`+0x1658`, `0xD726F0`), then `0xEA3820` (`mono_object_isinst`) of the managed object against that class, and the id must not be in host set `+0xBFC`. Each id that passes is counted [verified; matches docs/122 §14 line on `+0xC4`].
- `0xEA3820` sends classes with the flag bit `0x20` (`TYPE_ATTRIBUTE_INTERFACE`) or the marshal-by-ref bit to `0xEA3220` (the interface/proxy path); other classes go through `0xE6FD00` (assignable-from) [verified branch; bit meanings inferred from Mono 1.2 layout].
- So every subclass of `RabbitHole` and every class implementing `IGenerateCarTraffic` counts. EA code relies on the same thing elsewhere (`CountObjects<IPreparedFood>`, `CountObjects<IHamper>`) [verified uses]. The world-wide `Query_CountObjects` `0x749610` uses the same slot with no id list [verified].
- Objects without a script handle are never counted [verified].

## 2. Idle school bus after load: what releases it

- `ShouldRelease()` is only evaluated when a Sim leaves the car: `Car.GetOut` finally block (`Car.cs:454-456`) and `Car.ReleaseSim` (`Car.cs:475-477`) [verified]. Vehicles have no timer or load-time release (`Vehicle.OnStartup` `Vehicle.cs:765-782` sets audio, routing and effects only) [verified].
- So an idle bus with nobody getting out is **not** released by the generic path. It stays until the next `DoPickup` of the same `CarpoolData` destroys it (7836126673 step 5) [verified by absence of other callers in the decompiled tree; grep of every `ShouldRelease` call].
- The one path that can release it early: a posture reset of a Sim seated in it. `SittingInVehicle.OnReset` (`SittingInVehicle.cs:190-205`) calls `GetOut(sim, bOnReset: true)`, then `SetObjectToReset` on the Sim. `GetOut` -> `ReleaseSim` -> `ShouldRelease` (no passengers left, pool driver) -> `Release` queues `ReleaseNpcCar` on the driver (`CarNpcWithNpcDriver.cs:31-68`) [verified code].
- Seated Sims at save: if they are still in `SittingInVehicle` after load, the first full Sim reset of any of them ejects that Sim at the car's get-out spot; the last one out triggers the release [verified code]. Whether the interaction-queue `OnReset` (round 2 step 3) also resets the posture, i.e. whether this happens on the first queue step, was **not** read [open]. Whether the posture is restored on load at all [open].

## 3. Downtown world type: where it comes from

- `GameUtils.IsDowntownWorld()` = `GetCurrentWorldType() == Downtown` (`SimIFace/GameUtils.cs:77-80`); `GetCurrentWorldType` goes to native unless the cheat override is set (`GameUtils.cs:110-117`, `ScriptCore/GameUtils.cs:718-721`) [verified]. Enum: Base 0, Vacation 1, Downtown 2, University 3, Future 4 (`WorldType.cs:6-14`) [verified].
- `TrafficManager.StartSimulating` checks exactly `GameUtils.IsInstalled(ProductVersion.EP3) && GameUtils.IsDowntownWorld()` and only then adds `UpdateTrafficTask` (`TrafficManager.cs:224-230`) [verified].
- Native: IC `0xEC1050` = `mov eax,[0x11ECBC4]` (WorldManager), `lea ecx,[eax+0x270]`, tail jump `0x5A22A0` [verified bytes]. The object at WorldManager `+0x270` is the world file metadata (`World/WorldFileMetadata/...` field names, ctor `0x5A1EF0`) [verified].
- `0x5A22A0` returns the cached type at `+0x64` (WorldManager `+0x2D4`). The reader `0x5A22F0` resets `+0x60`/`+0x64` to -1, then, if the world file's metadata has the record tagged `0x296A6258` with version <= 1, reads two ints into `+0x60` (world name id) and `+0x64` (world type) [verified]. So **the world type is stored in the `.world` file's metadata**, not in script or tuning.
- Fallback when `+0x64` is -1 (no record): type from the world name id (`0x5A2110`): ids `0x9FFE3D7`-`0x9FFE3D9` give Downtown (`0x9FFE3D7` = `NewDowntownWorld`; the other two are presumably the EP3 test worlds), three vacation ids and `0xC086272` give 1, everything else 0 [verified constants; name mapping of the last ids inferred]. The name fallback itself recognises only four base-game world file names; an unknown file gives 0 (UserCreated) [verified].
- Custom worlds: a world whose file carries type 2 in that record gets traffic, whatever its name [inferred from the code: the check reads only the type]. Whether CAW can write type 2, or a hand-edited world file keeps it, was not read [open]. Note a split: managed `GetWorldType(WorldName)` maps `UserCreated` to Base (`GameUtils.cs:119-127`), so code that asks by name and code that asks the current type can disagree for such a world [inferred risk].

## 4. 1.69 `GameplayData.package`

Not possible: `game-copy` holds one `GameplayData.package` only (the Steam 1.67 copy from 10-11); none of the EA 1.69 folders contains one [verified by search]. The `Traffic` XML (`0x8AA58F5CE8BC8BF4`) diff stays open; it needs a copy from the EA 1.69 install.

## 5. docs/51 entries

The four proposed entries of 7836126673 stay proposed; no branch work. Updates for whoever writes them: I-1218-Q1 is now [verified] (section 1). Proposed additions: I-1218-W1 world type read from `.world` metadata at WorldManager `+0x2D4`, name fallback, StartSimulating check [verified]; I-1218-B2 idle bus released only by a Sim leaving it, else next pickup [verified code, posture-reset trigger open].

## Live checks still worth doing
- Save and load with the bus between home and school: are seated children still in `SittingInVehicle` after load; does the first queue step eject them and release the bus, or does it sit until the next pickup.
- Same with the empty bus right after arrival at the home lot.
- A CAW world with the metadata world type set to 2: does `UpdateTrafficTask` start (one log line from `StartSimulating`).
- In a Late Night city at 8 am on a High-tier CPU: count driverless taxis against N x (rabbit holes + traffic shells).
- Diff the `Traffic`, `TrafficManager` and `CarpoolManager` tuning XML once a 1.69 `GameplayData.package` copy exists.

🤖 Assisted with AI together with @rodneypantonial
