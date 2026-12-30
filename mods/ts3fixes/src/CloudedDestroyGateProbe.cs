using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // docs/405 §26 (gap2 rerun7): forced repro of the destroy gate (§9). Since docs/370 §42 ClearArea fades every visitor before the
    // drop, so EA never asks a page-in inside our drop loop through the visitor path (six HOLLOW reruns). Test-only harness op:
    // destroygate-probe:0x<clouded NPC home> asks that home's page-in inside CbDestroyEnter / CbDestroyLeave, the same frame EA's
    // Sim.Destroy reaches from our loop. Reachable only through the harness reflect_call AND test switch dgprobetest (default off,
    // not in the shipped ini). The real switches under test (kCloudedDestroyGate, kCloudedNativeEventDefer) decide the outcome.
    // Household: refused for no home, the active household's home, no active household (unknown scope), a player Sim on the lot.
    public static partial class Fixes
    {
        static string DgProbe(string hex)
        {
            if (!ShortcutOn("dgprobetest")) return "destroygate-probe: REFUSED test switch off";
            ulong id;
            try { id = Convert.ToUInt64(hex.Replace("0x", ""), 16); } catch (Exception) { return "destroygate-probe: REFUSED bad lot " + hex; }
            Lot lot = LotManager.GetLot(id);
            if (lot == null) return "destroygate-probe: REFUSED no lot " + hex;
            if (CbIndex(id) < 0) return "destroygate-probe: REFUSED not clouded lot=0x" + id.ToString("X16");
            Household act = Household.ActiveHousehold;
            if (act == null) return "destroygate-probe: REFUSED unknown scope (no active household)";
            if (lot.Household == null || lot.Household == act) return "destroygate-probe: REFUSED not an NPC home lot=0x" + id.ToString("X16");
            foreach (Sim s in lot.GetAllActors()) if (s != null && IsPlayerSim(s)) return "destroygate-probe: REFUSED a household or selected Sim on the lot";
            string t = CbDestroyEnter();
            try
            {
                bool inNow = CbPageIn(id, "dgprobe");
                return "destroygate-probe: asked lot=0x" + id.ToString("X16") + " in-now=" + (inNow ? 1 : 0) + " depth=" + sCbNativeEv.Depth + " src=" + sCbNativeEv.Src;
            }
            finally { CbDestroyLeave(t); }
        }
    }
}
