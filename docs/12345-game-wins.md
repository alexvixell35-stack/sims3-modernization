# 12345: games won at four tables, a hug that warms

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/GameWins.cs`, checks `GameWinsChecks.cs`
(`GameWinsCheck run`, `result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceGameWinsHandlers.cs`. No tuning file changes.
Counters are would (switch off) / fixed (switch on) / errors. All hooks are always installed (`Fixes.Apply`) and read the switch per call.

## `gamewonevents` (default ON: EA bug fix; 117831-117833)

- **Player sees:** a game at the pool table, the ping pong table, the horseshoe court or the hopscotch court does not count as a game won or lost. The wishes "Win a game" against somebody, "Win n games" and the Loser's own "Be a winner! For once in my life!" stay open. A Sim with the Loser trait gets no talk topic about winning or losing. At pool and ping pong the wish "Play a game with" somebody stays open too.
- **Cause:** these four send only their own event (for example "won a game of pool"). Darts, chess, shuffleboard, gnubb, basketball, the game console and the contests in the swimming pool also send EA's general ones: won, won against, lost, and played with.
- **Fix:** after EA's own end of a game the missing general events follow, as darts sends them. Horseshoes and hopscotch already send "played with" after each turn; that is left alone.
- **Once per finished game.** Pool: after the last shot, with at least two players left. Ping pong: after a game played to the end. Horseshoes and hopscotch: when EA declares the winner.
- **Only players count.** Watchers are in none of the lists used. At the two courts a Sim who has joined but had no turn yet in this round (hopscotch) or game (horseshoes) has not lost.
- **Nothing for** a broken-off game or for practice alone, as at darts. Partners in a team of two do not beat each other.
- **Hopscotch can have several winners:** each beats every loser. When everybody makes it, all have won and nobody has lost, as EA's message says.
- **Who else listens:** in EA's code the Loser trait; in the shipped data the wishes above and, for "played a game", the list of things a Sim in an active career (Ambitions) must not do at work. No opportunity, moodlet or skill challenge uses these events, and nothing listens to both a table's own event and a general one, so nothing is credited twice.

## `hugheldpetwarm` (default ON: EA bug fix; 117834-117836)

- **Player sees:** a freezing Sim loses So Cold by hugging a horse, a big dog, a Sim or a toddler, but not by hugging the cat, small dog, puppy or kitten in his arms. A haunted Sim's ghost stays as well.
- **Cause:** `Sim.HugHeldPet` gives the pet its moodlet and leaves out the two lines that the hugs of a big dog and a horse have.
- **Fix:** after a hug that took place, the same two steps: So Cold goes, and the ghost that haunts him returns to its grave.

## Downsides

- `gamewonevents`: a Sim in an active career who plays pool or ping pong during work can now be scolded for it, as at darts or chess. Hidden "Lose a game" steps in the wish trees move on, and open wishes are granted sooner.
- `hugheldpetwarm`: none found.
- A win at pool also counts for those who stayed when a player left a game of three or four before its last shot; EA declares them winners too.

## Overlap

- #1708 repairs shuffleboard, where watchers count as losers. It touches none of these four tables. #2028 names `HugHeldPet` in a list only. No open PR hooks one of the five methods.

## Repros

`gamewonevents-force`, `hugheldpetwarm-force`; the queue `gamewins1223` runs both in one session. Off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. A line with "setup:" is no verdict.

- `gamewonevents` needs Showtime (pool), University Life (ping pong) and Late Night (darts). Pool and ping pong are played by EA's own orders; the pool game is moved on to its last shot, and ping pong ends at 1 point. Horseshoes and hopscotch run EA's code after the last turn of a round, with players and scores set by the test. Controls: a finished game of darts (all events once, no counter), a round nobody has won at both courts, pool alone, a broken-off game of pool.
- `hugheldpetwarm` needs Pets and Seasons. A resident picks up a new cat and hugs it by EA's own orders. The ghost part needs a grave in the world; without one the line says "ghost not tested". Controls: EA's code after a big dog's hug takes So Cold away; a hug without So Cold.

Not covered: a wish that is really granted, the Loser's talk topics, teams of two at pool, several winners at hopscotch, whole games at the two courts, small dogs and puppies.
