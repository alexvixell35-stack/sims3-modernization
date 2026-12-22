using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.EventSystem;

namespace Ts3Fixes
{
    // plumbotclaimload harness check (docs/2195).
    public static partial class Fixes
    {
        // PlumbotClaimLoadCheck run: the rule rows and, live and read-only, how many Plumbots and claimed unique objects
        //   hold a dead listener right now.
        //   pass    runs the claim pass that the world-load-finished handler runs (for the force step); with the switch
        //           off it only counts
        //   result  one line "plumbotclaimload result (switch on|off): would 29402=, fixed 29401=, errors 29403=,
        //           plumbot 29400=" (also to ts3native.log for the queue's logRequire)
        public static object PlumbotClaimLoadCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("plumbotclaimload");
            if (what == "result")
            {
                string line = "plumbotclaimload result (switch " + (on ? "on" : "off") + "): would 29402=" + c[kPclWould] + ", fixed 29401=" + c[kPclClaim]
                    + ", errors 29403=" + c[kPclErrors] + ", plumbot 29400=" + c[kPclRobot];
                DiagLine(line);
                return line;
            }
            bool fields = sPclRobotListener != null && sPclClaimListener != null;
            if (what == "pass") return !fields ? "plumbotclaimload pass: fields missing" : "plumbotclaimload pass (switch " + (on ? "on" : "off") + "): " + PclClaimPass() + " dead claim listeners seen";
            if (what != "run") return "plumbotclaimload <run|pass|result>";
            bool rows = LrNeedsReadd(true, false, false) && !LrNeedsReadd(true, true, false) && !LrNeedsReadd(true, false, true)
                && PclClaimReady(true, 5) && !PclClaimReady(true, 0) && !PclClaimReady(false, 5);
            int bots = 0, deadBots = 0, claims = 0, deadClaims = 0;
            if (fields)
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    OccultRobot robot = s == null || s.HasBeenDestroyed || s.OccultManager == null ? null : s.OccultManager.GetOccultType(Sims3.UI.Hud.OccultTypes.Robot) as OccultRobot;
                    if (robot == null) continue;
                    bots++;
                    if (LrStale(sPclRobotListener.GetValue(robot) as EventListener)) deadBots++;
                }
                foreach (UniqueObject o in Sims3.Gameplay.Queries.GetObjects<UniqueObject>())
                {
                    if (o == null || o.HasBeenDestroyed || !o.Claimed) continue;
                    claims++;
                    if (LrStale(sPclClaimListener.GetValue(o) as EventListener)) deadClaims++;
                }
            }
            string verdict = !rows || !fields ? "UNEXPECTED" : deadBots + deadClaims > 0 ? "BROKEN" : on ? "FIXED" : "NOBUG";
            return "plumbotclaimload check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", fields=" + fields + "; live: " + bots + " Plumbots, "
                + deadBots + " with a dead listener; " + claims + " claimed unique objects, " + deadClaims + " with a dead listener; verdict: " + verdict
                + "; plumbot 29400=" + c[kPclRobot] + ", claims 29401=" + c[kPclClaim] + ", would 29402=" + c[kPclWould] + ", errors 29403=" + c[kPclErrors];
        }
    }
}
