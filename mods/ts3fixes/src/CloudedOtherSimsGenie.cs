// docs/12392 section 8.1: a genie freed from its lamp, with a home, is an ordinary resident. EA makes no body for one, our return does.
// UdNoReturn, DrDecide, UdRsDecide, UdRsHoldFar and DsDecide ask OsFreeGenie together: with only some of them a genie is faded and never made again.
using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        internal static bool OsFreeGenie(SimDescription d) { return OsGenieKeeps(d) == null; }

        // null = free, else why the body stays. "genie" in the hold list (default) or the switch off = as before
        static string OsGenieKeeps(SimDescription d)
        {
            try
            {
                OccultGenie g = d.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie;
                return OtherSimsGenieCore.Keeps(!Instantiator.kCloudedOtherSims || OtherSimsCore.HeldBack(OtherSimsCore.kGenie, Instantiator.kCloudedOtherSimsHold),
                    g != null, g != null && g.IsTiedToLamp, d.LotHome != null, IsPlayerDesc(d));
            }
            catch (Exception) { return "genie:unknown"; }
        }

        // free = the visitor clear's Sim, like any resident
        static OsAnswer OsGenieAsk(Sim s)
        {
            string why = OsGenieKeeps(s.SimDescription);
            OsAnswer a = OsHold(OtherSimsCore.kGenie, why ?? "free genie, a resident");
            if (why == null) a.Act = OtherSimsCore.kPass;
            return a;
        }
    }
}
