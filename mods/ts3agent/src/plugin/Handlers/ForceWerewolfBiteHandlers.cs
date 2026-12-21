using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // werewolfbiteelig_force (repro werewolfbiteelig-force, docs/2068): BuffOnceBittenTwiceShy.ShouldAdd (the call BuffManager.AddBuff
    // makes for the werewolf bite) tests only "no occult yet" and lets a ghost through, which EA's own OccultWerewolf.CanBecomeWerewolf
    // refuses; when the buff ends, OnRemoval makes the ghost a werewolf.
    //   {op: "setup"}   picks an NPC (not selectable, not in the active household), young adult or older, human, no occult, not pregnant,
    //                   not a ghost. Remembers the counters.
    //   {op: "trigger"} flags the NPC a ghost (SimDescription.IsGhost, the flag CanBecomeWerewolf reads) for this one call, runs EA's
    //                   BuffOnceBittenTwiceShy.ShouldAdd on the NPC's BuffManager and puts the flag back (no buff added, no occult added).
    //   {op: "read"}    line "werewolfbiteelig force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = ShouldAdd said yes for the ghost (would counter up); FIXED = it said no (fixed counter up).
    public static partial class Handlers
    {
        static void RegisterForceWerewolfBite() { Dispatcher.Register("werewolfbiteelig_force", ForceWerewolfBite); }

        const int kWbfWould = 24240, kWbfNpc = 24241, kWbfHh = 24242, kWbfErr = 24243;
        static Sim sWbfSim;
        static bool sWbfAnswer, sWbfCan, sWbfDone;
        static int[] sWbfBase, sWbfEnd;

        static int[] WbfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kWbfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceWerewolfBite(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sWbfSim = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.BuffManager == null || s.OccultManager == null) continue;
                    SimDescription d = s.SimDescription;
                    if (d == null || !d.IsHuman || !d.YoungAdultOrAbove || d.IsGhost || d.IsPregnant || s.Service != null) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    if (s.OccultManager.CurrentOccultTypes != OccultTypes.None) continue;
                    if (!OccultWerewolf.CanBecomeWerewolf(d, false)) continue;
                    sWbfSim = s;
                    break;
                }
                if (sWbfSim == null) throw new McpException("werewolfbiteelig_force: no human NPC young adult or older without an occult, pregnancy or ghost flag in the world");
                sWbfDone = false;
                sWbfBase = (int[])WbfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sWbfSim.FullName;
                return r;
            }
            if (sWbfSim == null || sWbfBase == null) throw new McpException("werewolfbiteelig_force: run op setup first");
            if (op == "trigger")
            {
                BuffInstance bi;
                if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.OnceBittenTwiceShy, out bi) || bi == null || bi.mBuff == null)
                    throw new McpException("werewolfbiteelig_force: BuffOnceBittenTwiceShy not in EA's buff dictionary (Supernatural not installed?)");
                SimDescription d = sWbfSim.SimDescription;
                sWbfBase = (int[])WbfCounters().Clone();
                d.IsGhost = true;
                try
                {
                    sWbfCan = OccultWerewolf.CanBecomeWerewolf(d, false);
                    sWbfAnswer = bi.mBuff.ShouldAdd(sWbfSim.BuffManager, MoodAxis.None, 0);
                }
                finally { d.IsGhost = false; }
                sWbfEnd = (int[])WbfCounters().Clone();
                sWbfDone = true;
                Dictionary<string, object> t = Util.Obj();
                t["should_add"] = sWbfAnswer; t["can_become"] = sWbfCan;
                return t;
            }
            if (op != "read") throw new McpException("werewolfbiteelig_force: op setup|trigger|read");
            if (!sWbfDone) throw new McpException("werewolfbiteelig_force: run op trigger before read");
            int would = sWbfEnd[kWbfWould] - sWbfBase[kWbfWould], npc = sWbfEnd[kWbfNpc] - sWbfBase[kWbfNpc];
            int hh = sWbfEnd[kWbfHh] - sWbfBase[kWbfHh], err = sWbfEnd[kWbfErr] - sWbfBase[kWbfErr];
            bool? on = ModOn("werewolfbiteelig");
            string verdict = err > 0 || sWbfCan ? "NOBUG"
                : sWbfAnswer && would > 0 ? "BROKEN"
                : !sWbfAnswer && npc + hh > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "werewolfbiteelig force (switch " + (on == true ? "on" : "off") + "): " + sWbfSim.FullName + " flagged ghost; CanBecomeWerewolf "
                + sWbfCan + ", bite buff ShouldAdd " + sWbfAnswer + "; would " + would + ", refused " + (npc + hh) + ", errors " + err + "; verdict: " + verdict;
            res["would_24240"] = would; res["fixed_24241"] = npc; res["fixed_hh_24242"] = hh; res["errors_24243"] = err;
            return res;
        }
    }
}
