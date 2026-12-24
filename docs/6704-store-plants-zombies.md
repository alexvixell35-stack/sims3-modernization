# 6704. Store plants, the voodoo doll and zombies (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PvzZombie.cs`, checks in `PvzZombieChecks.cs`.
A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are
[verified, decompiled] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `pvzrepair` | `kPvzRepair` | on | 56080 / 56081 / 56082 |
| `peashooterperma` | `kPeashooterPerma` | on | 56083 / 56084 / 56085 |
| `voodoopermazombie` | `kVoodooPermaZombie` | on | 56086 / 56087 / 56088 |

56089-56099 are spare.

## pvzrepair

A plant that loses against a zombie "breaks": `OnBroken` calls `Cleanup()` and shows the `dirtPile` model. The usual way back is
Replace, which makes a new object. Some routes repair the same object instead: the Restoration Ritual (`MagicWand`), `Lot` when a home
is repaired or cleaned for a move, and the alien and Servo Bot repairs when the plant counts as serviceable for them.

- `PeaShooterRepairable` has no `OnRepaired`: the plant works again but stays a dirt pile, with no idle and no zombie broadcaster.
- `PvZSunFlowerRepairable.OnRepaired` restores the model and the idle and leaves out the broadcaster, so the happy moodlet is gone.

A reset or a new load brings the behaviour back. All 34 `OnBroken` overrides in EA's code were listed; these are the only two with a gap.

Fix: both end in the base `RepairableComponent.OnRepaired`, which is hooked and looks at these two classes only. The Peashooter gets
what its own `DoReset` sets up; the Sunflower gets its broadcaster.

## peashooterperma

| Place in `PeaShooter` | With only `PermaZombie`, before | Now |
|---|---|---|
| `Attack` name | "Attack" | "Graaiins" |
| `Attack` autonomy score | no zombie multiplier | EA's `kAttackMultiplier` |
| `PlayCatch` test | allowed | refused, as for every zombie |
| `ZombieNearCB` | versus-plants moodlet taken away | given |

Every other test of the Zombie moodlet in EA's code was checked. Sunflower, Garden Station, Turnstile, Mood Lamp, Backpack and Love
Tester ask for both moodlets.

## voodoopermazombie

`VoodooDoll.Curse.ApplyVoodooEffect` adds the Zombie moodlet to any human. On a permanent zombie it replaces the permanent one (same
priority, so it is not blocked) and ends after six hours: the curse is a cure. `BabyDragon` has the same curse with the check
`!HasElement(PermaZombie)`. The doll now does what the dragon does: the Sim gets the curse moodlet and stays a zombie.

`zombieflagswap` (#1110) repairs the zombie flag after such a swap. It does not stop the swap.

## Repros

`<switch>-force`, agent steps `<switch>_force` in `ForcePvzZombieHandlers.cs`. None of them needs store content.

`pvzrepair-force` is SIMULATED and shows the Sunflower only: EA's class on the scrap model, outside the world, where EA's own `OnRepaired`
leaves the store animation out; it is broken, repaired with EA's `ForceRepaired`, and asked for its happiness broadcaster. The Peashooter's half
goes through the same hook but starts the store animation, which the test machine does not have: read in EA's code, not forced in game.
