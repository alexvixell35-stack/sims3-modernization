using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // toddlercarer_force (repro toddlercarer-force, docs/4105): an EP11 bot without the nanny chip counts as a toddler's caregiver
    // in CaregiverRoutingMonitor's distance branch, and GetSelfPickedUp drops tied carrier candidates and may pick such a bot.
    //   {op: "setup"}   picks a household with a baby or toddler in the world and a teen-or-older EP11 bot without the nanny chip
    //                   (needs Into the Future content in the save; none -> "no bot household" and the verdict is NOBUG), and a
    //                   baby or toddler for the carrier census. Remembers the counters.
    //   {op: "trigger"} EA's static CaregiverRoutingMonitor.CountBabiesToddlersAndCaregivers(household, the kid's lot, null, ...)
    //                   (the distance branch applies to an NPC household, or away from home); then Fixes.SelfPickupPicks(kid),
    //                   a read-only census of EA's and the fixed carrier choice on the kid's lot.
    //   {op: "read"}    line "toddlercarer force (carrier on|off, bot on|off): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = the
    //                   count ran EA's branch with the bot in it (would bot 38253 rose); FIXED = the bot was left out (fixed bot
    //                   38252 rose). The carrier census is reported, not judged (it changes only on a tie or a bot on the lot).
    public static partial class Handlers
    {
        static void RegisterForceToddlerCarer() { Dispatcher.Register("toddlercarer_force", ForceToddlerCarer); }

        static Household sTcfHh;
        static Sim sTcfKid, sTcfCensusKid;
        static int[] sTcfBase, sTcfAfter;
        static string sTcfCount = "", sTcfPicks = "";
        const int kTcfCarrier = 38250, kTcfCarrierWould = 38251, kTcfBot = 38252, kTcfBotWould = 38253, kTcfErr = 38254;

        static int[] TcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kTcfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool TcfUnchippedBot(Sim s)
        {
            if (s == null || !s.IsEP11Bot || s.SimDescription == null || !s.SimDescription.TeenOrAbove) return false;
            return s.SimDescription.TraitChipManager == null || !s.SimDescription.TraitChipManager.HasElement(10uL);
        }

        static object ForceToddlerCarer(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sTcfHh = null; sTcfKid = null; sTcfCensusKid = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.SimDescription.ToddlerOrBelow || s.LotCurrent == null) continue;
                    if (sTcfCensusKid == null) sTcfCensusKid = s;
                    Household hh = s.Household;
                    if (sTcfHh != null || hh == null) continue;
                    foreach (Sim m in hh.Sims) if (TcfUnchippedBot(m)) { sTcfHh = hh; sTcfKid = s; break; }
                }
                sTcfBase = (int[])TcfCounters().Clone(); sTcfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["bot_household"] = sTcfHh != null ? sTcfHh.Name : "none"; r["census_kid"] = sTcfCensusKid != null ? sTcfCensusKid.FullName : "none";
                return r;
            }
            if (sTcfBase == null) throw new McpException("toddlercarer_force: run op setup first");
            if (op == "trigger")
            {
                sTcfBase = (int[])TcfCounters().Clone();
                try
                {
                    if (sTcfHh != null && sTcfKid != null && !sTcfKid.HasBeenDestroyed && sTcfKid.LotCurrent != null)
                    {
                        int kids, carers, routing; Sim arb;
                        CaregiverRoutingMonitor.CountBabiesToddlersAndCaregivers(sTcfHh, sTcfKid.LotCurrent, null, out kids, out carers, out routing, out arb, false);
                        sTcfCount = "kids " + kids + ", caregivers " + carers + ", unattended " + (arb != null ? arb.FullName : "none");
                    }
                    else sTcfCount = "no bot household";
                    sTcfPicks = "none";
                    if (sTcfCensusKid != null)
                        foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                        {
                            Type t = asm.GetType("Ts3Fixes.Fixes", false);
                            MethodInfo m = t != null ? t.GetMethod("SelfPickupPicks", BindingFlags.Public | BindingFlags.Static) : null;
                            if (m != null) { sTcfPicks = (string)m.Invoke(null, new object[] { sTcfCensusKid }); break; }
                        }
                }
                finally { sTcfAfter = (int[])TcfCounters().Clone(); }
                Dictionary<string, object> res0 = Util.Obj();
                res0["count"] = sTcfCount; res0["carrier"] = sTcfPicks;
                return res0;
            }
            if (op != "read") throw new McpException("toddlercarer_force: op setup|trigger|read");
            if (sTcfAfter == null) throw new McpException("toddlercarer_force: run op trigger before read");
            int[] c = sTcfAfter, b = sTcfBase;
            int wb = c[kTcfBotWould] - b[kTcfBotWould], fb = c[kTcfBot] - b[kTcfBot], wc = c[kTcfCarrierWould] - b[kTcfCarrierWould];
            int fc = c[kTcfCarrier] - b[kTcfCarrier], err = c[kTcfErr] - b[kTcfErr];
            bool? onC = ModOn("selfpickupcarrier"), onB = ModOn("botcaregiver");
            string verdict = err > 0 ? "NOBUG" : wb >= 1 && fb == 0 ? "BROKEN" : fb >= 1 && wb == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "toddlercarer force (carrier " + (onC == true ? "on" : "off") + ", bot " + (onB == true ? "on" : "off") + "): "
                + (sTcfHh != null ? sTcfHh.Name : "no bot household") + "; count: " + sTcfCount + "; carrier census: " + sTcfPicks
                + "; would bot " + wb + ", fixed bot " + fb + ", would carrier " + wc + ", fixed carrier " + fc + ", errors " + err + "; verdict: " + verdict;
            res["would_bot_38253"] = wb; res["fixed_bot_38252"] = fb; res["would_carrier_38251"] = wc; res["fixed_carrier_38250"] = fc; res["errors_38254"] = err;
            return res;
        }
    }
}
