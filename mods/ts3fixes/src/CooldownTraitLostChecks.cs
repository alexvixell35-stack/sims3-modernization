using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // cooldowntraitlost harness check (docs/2138). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CooldownTraitLostCheck run: decision rows (trait + alarms read + no callback -> stale; callback pending, table unreadable or
        //   no trait -> not) and live: Sims with the Kraken or the University cooldown trait and no pending alarm that clears it.
        //   result  one line "cooldowntraitlost result (switch on|off): would 28626=, fixed 28624=, fixed uni 28625=, errors 28627="
        //           (also to ts3native.log for the queue's logRequire)
        public static object CooldownTraitLostCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("cooldowntraitlost");
            string counters = "would 28626=" + c[kCtltWould] + ", fixed 28624=" + c[kCtltKraken] + ", fixed uni 28625=" + c[kCtltUni] + ", errors 28627=" + c[kCtltErrors];
            if (what == "result")
            {
                string line = "cooldowntraitlost result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "cooldowntraitlost <run|result>";
            string k = kCtltKrakenCb;
            bool rows = CtltStale(true, true, new string[0], k) && CtltStale(true, true, new string[] { "Other" }, k)
                && !CtltStale(true, true, new string[] { "Other", k }, k) && !CtltStale(true, false, null, k) && !CtltStale(false, true, new string[0], k)
                && CtltKrakenDef() != null;
            int sims = 0, kraken = 0, uni = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.TraitManager == null) continue;
                sims++;
                bool hk = s.TraitManager.HasElement(TraitNames.KrakenCooldownHiddenTrait), hu = s.TraitManager.HasElement(TraitNames.RecentlyGotUniversityOpportunity);
                if (!hk && !hu) continue;
                string[] cbs = CtltOwnerCallbacks(s);
                if (CtltStale(hk, cbs != null, cbs, kCtltKrakenCb)) kraken++;
                if (CtltStale(hu, cbs != null, cbs, kCtltUniCb)) uni++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "cooldowntraitlost check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sims + " Sims, " + kraken
                + " with a stale Kraken cooldown trait, " + uni + " with a stale University opportunity trait; verdict: " + verdict + "; " + counters;
        }
    }
}
