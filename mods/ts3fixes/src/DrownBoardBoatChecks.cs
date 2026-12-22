using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;

namespace Ts3Fixes
{
    // drownboardboat harness check (docs/2188). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // DrownBoardBoatCheck run: the pure rows (boat strictly nearer than the shore point, no shore point = board,
        //   player order = not autonomous and UserDirected or higher) plus a live census: ocean swimmers, how many of them
        //   have an own boat, how many of those boats are nearer than EA's shore point.
        //   result  one line "drownboardboat result (switch on|off): would 28882=, fixed 28880=, fixed hh 28881=, errors 28883=,
        //           player 28884=, test 28885=, far 28886=, refused 28887=" (also to ts3native.log for the queue's logRequire)
        public static object DrownBoardBoatCheck(string what)
        {
            int[] c = PatchCounters();
            string counts = "would 28882=" + c[kDbbWould] + ", fixed 28880=" + c[kDbbNpc] + ", fixed hh 28881=" + c[kDbbHh] + ", errors 28883=" + c[kDbbErrors]
                + ", player 28884=" + c[kDbbPlayer] + ", test 28885=" + c[kDbbTest] + ", far 28886=" + c[kDbbFar] + ", refused 28887=" + c[kDbbRefused];
            bool on = ShortcutOn("drownboardboat");
            if (what == "result")
            {
                string line = "drownboardboat result (switch " + (on ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "drownboardboat <run|result>";
            bool rows = DbbBoatFirst(5f, 40f, true) && !DbbBoatFirst(40f, 5f, true) && !DbbBoatFirst(10f, 10f, true) && DbbBoatFirst(200f, 0f, false)
                && !DbbBoatFirst(float.NaN, 40f, true)
                && DbbPlayerOrder(false, InteractionPriorityLevel.UserDirected) && !DbbPlayerOrder(true, InteractionPriorityLevel.UserDirected)
                && !DbbPlayerOrder(false, InteractionPriorityLevel.Autonomous) && DbbPlayerOrder(false, InteractionPriorityLevel.CriticalNPCBehavior);
            int swimmers = 0, withBoat = 0, nearer = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SwimmingInPool sp = s.Posture as SwimmingInPool;
                Ocean o = sp != null ? sp.ContainerPool as Ocean : null;
                if (o == null) continue;
                swimmers++;
                foreach (BoatOwnable b in DbbOwnBoats(s, sp))
                {
                    withBoat++;
                    Sims3.SimIFace.Vector3 sh = o.GetPositionOnShoreLine(s.Position);
                    bool known = sh != Sims3.SimIFace.Vector3.Invalid;
                    if (DbbBoatFirst((b.Position - s.Position).Length(), known ? (sh - s.Position).Length() : float.MaxValue, known)) nearer++;
                    break;
                }
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "drownboardboat check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + swimmers + " ocean swimmers, " + withBoat
                + " with an own boat, " + nearer + " of them nearer than the shore; verdict: " + verdict + "; " + counts;
        }
    }
}
