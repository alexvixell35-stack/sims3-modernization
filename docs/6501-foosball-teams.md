# 6501. Foosball: the same rules for both teams (foosballteams, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FoosballTeams.cs`, check in `FoosballTeamsChecks.cs`. Switch
`foosballteams` (tuning `kFoosballTeams`), ON (EA bug fix). Counters 54020 would, 54021 fixed, 54022 errors; 54023-54029 spare.
No tuning value changes. It applies to every foosball game.

`FoosballTable.GetWinnersAndLosers` decides each point as a chance for team A [verified, decompiled]. Two rules are one-sided.

- **Fairies.** The bonus runs only when team A has more fairies. The fallback that looks for a fairy in team B is inside that branch
  and cannot be reached. A fairy in team B gives nothing.
- **The Hustler.** The difference is team A's hustlers minus team B's *skill level*. With nobody holding the trait and team B at skill
  5, a point of team A is turned over with chance 1 - 0.5^5 = 97%. EA's tuning comment says "Opposing hustlers cancel out point flip
  attempts", so both terms are meant to be hustlers.

Fix: our body with EA's formula and EA's tunables. The leading team's first fairy counts for either side, with EA's "starving for
moonlight" exception, and hustlers are compared with hustlers. When neither fault matters for a point, EA's body decides it.

Effect: two equal teams split the points about evenly. Before, the team in the first two places lost nearly every point against
skilled opponents.

Siblings: the chess fairy bonus is per Sim and right. No other code compares two teams this way.

## Proof status

Forced repro `foosballteams-force`, queue `force-foosballteams-1222`, agent step `foosballteams_force`: two NPCs with skill 5 and no
trait, 1000 points from EA's method. Off must give team A under 10% (`BROKEN`), on 40% to 60% (`FIXED`), errors 0. The fairy side is
covered by the check's pure rows only.

Repro built, not yet run in game.
