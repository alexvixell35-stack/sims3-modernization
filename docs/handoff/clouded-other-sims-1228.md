# Handoff: clouded other Sims, package S (2026-12-28)

## Base for R, V, M
`6e82d30a55801b6e33bbbd3cbce12a4349065755` (compiles on 1.67 and 1.69, not run in the game).
Own files: R `CloudedOtherSimsRole.cs`, V `CloudedOtherSimsService.cs`, M `CloudedOtherSimsMover.cs` and `CloudedOtherSimsTied.cs`.

## Rules for the builders
- A method that cannot prove that the body goes away answers `OsHold(type, "body would stay")` in its Ask. A Leave that returns
  false logs `act=failed` and the lot stays loaded.
- `kCloudedOtherSimsHold` takes a type (`service`) or one kind of it: `service.<EA ServiceType>` (`service.butler`), `staff.<EA RoleType>`.
  Default `genie,service.butler,vehicle,rider,carrier,homeless`: package V must itself hold every service it cannot prove. Log:
  `why=held back: service.butler`.
- Agent: `reflect_call Ts3Fixes.Fixes.CloudScopeCheck <sim hex>` and
  `reflect_call Ts3Fixes.Fixes.OtherSimsCheck "ask <sim>"`, `"lot <lot>"` or `"services"`.

## Left
- Queue, regex cases, build registration, gate.
- The slot rule in `OsLeave` refuses every Sim in a slot, so the 120-minute resets of 5.2 (vehicle, rider, carrier) cannot start.
- `OsOnlyInitialItems` passes only an empty inventory; the items of `SeedNPCInventory` are not listed.
- "Same call" is not closed for death (`KillSimExecute` sleeps after `Remove`) and `NeighborAdoption.FinishAdoption` (a sleep before `Add`).
- Request to the owner of `CloudedRecloudTrigger.cs`: no page-out while `OsLeavingHolds(lot)` is not null. `VcAsk` calls
  `OsAsk(s, lot, carriers)` for a Sim it does not handle and `OsLeave(s, lot, answer)` on `kLeave`.
