using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Fixes
{
    // getinrelax harness check (docs/2743). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // GetInRelaxCheck run: the rule rows (EA's yes, boats, a Sim without posture and an interrupted Sim are EA's;
        //   boarding only outdoors within kPrePutInDistance) and the live value of that distance.
        //   result  one line "getinrelax result (getinrelax on|off, getinrelaxhh on|off): would 29932=<n>, would hh
        //           29933=<n>, fixed 29930=<n>, fixed hh 29931=<n>, seen 29935=<n>, no plan 29936=<n>, indoor 29937=<n>,
        //           short 29938=<n>, errors 29934=<n>", also to ts3native.log
        public static object GetInRelaxCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("getinrelax"), onHh = ShortcutOn("getinrelaxhh");
            string sw = "getinrelax " + (on ? "on" : "off") + ", getinrelaxhh " + (onHh ? "on" : "off");
            if (what == "result")
            {
                string line = "getinrelax result (" + sw + "): would 29932=" + c[kGirWould] + ", would hh 29933=" + c[kGirWouldHh] + ", fixed 29930=" + c[kGirFixed]
                    + ", fixed hh 29931=" + c[kGirFixedHh] + ", seen 29935=" + c[kGirSeen] + ", no plan 29936=" + c[kGirNoPlan] + ", indoor 29937=" + c[kGirIndoor]
                    + ", short 29938=" + c[kGirShort] + ", errors 29934=" + c[kGirErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "getinrelax <run|result>";
            bool rows = GirEligible(false, false, true, false, 10f) && !GirEligible(true, false, true, false, 10f) && !GirEligible(false, true, true, false, 10f)
                && !GirEligible(false, false, false, false, 10f) && !GirEligible(false, false, true, true, 10f) && !GirEligible(false, false, true, false, 2f)
                && GirCanBoard(false, 99f, 10f) && GirCanBoard(false, 100f, 10f) && !GirCanBoard(false, 101f, 10f) && !GirCanBoard(true, 4f, 10f);
            string verdict = !rows ? "UNEXPECTED" : on && onHh ? "FIXED" : !on && !onHh ? "BROKEN" : "MIXED";
            return "getinrelax check (" + sw + "): rows=" + rows + "; live: kPrePutInDistance " + Vehicle.kPrePutInDistance + "; verdict: " + verdict + "; fixed 29930=" + c[kGirFixed] + ", fixed hh 29931=" + c[kGirFixedHh]
                + ", would 29932=" + c[kGirWould] + ", would hh 29933=" + c[kGirWouldHh] + ", errors 29934=" + c[kGirErrors] + ", seen 29935=" + c[kGirSeen];
        }
    }
}
