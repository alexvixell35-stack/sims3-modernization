using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Fixes
{
    // boatskireboard harness check (docs/2643). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // BoatSkiReboardCheck run: BsrCase rows (null / not seated with a driver -> skip 1; already driver -> skip 2; seated
        //   passenger, or not seated with no driver aboard -> EA's code), plus live: boats in the world, those with a driver,
        //   and drivers whose SittingInBoat posture names a boat they are not attached to as driver or passenger (the stripped state).
        //   result  one line "boatskireboard result (switch on|off): would 29142=, fixed 29140=, fixed self 29141=, errors 29143="
        //           (also to ts3native.log for the queue's logRequire)
        public static object BoatSkiReboardCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("boatskireboard");
            if (what == "result")
            {
                string line = "boatskireboard result (switch " + (on ? "on" : "off") + "): would 29142=" + c[kBsrWould]
                    + ", fixed 29140=" + c[kBsrFixed] + ", fixed self 29141=" + c[kBsrFixedSelf] + ", errors 29143=" + c[kBsrErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "boatskireboard <run|result>";
            bool rows = BsrCase(true, false, false, true) == 1 && BsrCase(true, false, false, false) == 1
                && BsrCase(false, false, false, true) == 1 && BsrCase(false, false, false, false) == 0
                && BsrCase(false, true, true, true) == 2 && BsrCase(false, true, false, true) == 0 && BsrCase(false, true, false, false) == 0;
            int boats = 0, driven = 0, stripped = 0;
            foreach (Boat b in Sims3.Gameplay.Queries.GetObjects<Boat>())
            {
                if (b == null || b.HasBeenDestroyed) continue;
                boats++;
                if (b.Driver != null) driven++;
            }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                SittingInBoat sib = s != null && !s.HasBeenDestroyed ? s.Posture as SittingInBoat : null;
                Boat b = sib != null ? sib.Container as Boat : null;
                if (b == null || b.Driver == s) continue;
                bool listed = false;
                foreach (Sim p in b.Passengers) if (p == s) { listed = true; break; }
                if (!listed) stripped++;
            }
            return "boatskireboard check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + boats + " boats, " + driven
                + " with a driver, " + stripped + " Sims seated in a boat that lists them nowhere; verdict: " + (rows ? "OK" : "UNEXPECTED")
                + "; would 29142=" + c[kBsrWould] + ", fixed 29140=" + c[kBsrFixed] + ", fixed self 29141=" + c[kBsrFixedSelf] + ", errors 29143=" + c[kBsrErrors];
        }
    }
}
