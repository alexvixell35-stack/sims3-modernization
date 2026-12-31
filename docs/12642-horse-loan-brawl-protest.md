# 12642. A horse loan that never ends, a friendly brawl that rewards one side, a protest that sends its own protester away (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2346a). Source `mods/ts3fixes/src/HorseLoanEnd.cs`, checks in `HorseLoanEndChecks.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `horseloanend` | on | 121170-121173: should have ended (off) / ended (on) / errors / ended at load |
| `brawlboth` | on | 121174-121176: attacked Sims without the moodlet (off) / given (on) / errors |
| `protestsignagain` | on | 121178-121180: protesters sent away (off) / kept (on) / errors |

## horseloanend

A borrowed horse (`BorrowHorseSituation`) is given back when it stands on the lot that was its home when the loan began. After the horse's family has moved, or after rider and horse have become one family, that never happens: the loan goes on, the rider keeps losing liking for the late return, and the horse does not age.

The fix: such a loan ends quietly when a home changes or a Sim joins a household (`Sim.OnHomeLotChanged`, `Household.Add`), and once when the world has loaded, for old saves. A move of the rider alone changes nothing.

Not covered: an owner household without a home. The loan stays until it has one again. The fix does not send the horse home.

## brawlboth

When a bar brawl ends in friendship, everybody should get "Great Brawl". `BarBrawlStateCamaraderie.RunExitBehavior` is asked for the attacker, then for the attacked Sim with "not a winner", so the attacked Sim gets nothing.

The fix gives him the moodlet, and only that: the call for the attacker has already given the liking to the pair. Unchanged: the attacker and a Sim who joined get the liking twice.

## protestsignagain

`ImprovedProtestSituation.CanStillProtest` asks whether there is room, and counts the Sim who asks. In a protest that is exactly full, a protester who picks up the next sign (`CarryPicketSign.Run`) is refused and leaves the protest.

The fix: he stays when the number of protesters equals the limit. Above the limit the game's own trimming (`PulseOneShot`) decides, as before. Outsiders are still refused.

## Test

`horseloanend-force` (Pets), `brawlboth-force` (Late Night), `protestsignagain-force` (University Life). The situations and the calls are the game's; only the moment is forced, and everything is put back in the same step. The horse is made one step earlier (`make`), because the game finds a new Sim only a moment later. "ended at load" runs the load step by hand, without a real load.

## Result (2026-12-31, run solo-2346a)

Sunset Valley, simler90's core in the game, each switch off then on in one load, errors 0.

| Case | Off | On |
|---|---|---|
| Loan after the horse's family moved | goes on | ended |
| Loan from an old save, checked as at loading | goes on | ended |
| Loan after the horse joined the rider's family | goes on | ended |
| Loan when only the rider moves, or the home is not known yet | goes on | goes on |
| "Great Brawl" for the attacker / the attacked Sim | yes / no | yes / yes |
| Loser of an ordinary brawl | unchanged | unchanged |
| Protester who takes a new sign, protest exactly full | sent away | stays |
| Outsider when it is full, protester above the limit | refused | refused |

The situations and the calls are the game's own, only the moment was forced. The old save was imitated inside the running game, no save was loaded.
