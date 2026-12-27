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

        static Household sTcfqHh;
        static Sim sTcfqKid, sTcfqCensusKid;
        static int[] sTcfqBase, sTcfqAfter;
        static string sTcfqCount = "", sTcfqPicks = "";
        const int kTcfqCarrier = 38250, kTcfqCarrierWould = 38251, kTcfqBot = 38252, kTcfqBotWould = 38253, kTcfqErr = 38254;

        static int[] TcfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kTcfqErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool TcfqUnchippedBot(Sim s)
        {
            if (s == null || !s.IsEP11Bot || s.SimDescription == null || !s.SimDescription.TeenOrAbove) return false;
            return s.SimDescription.TraitChipManager == null || !s.SimDescription.TraitChipManager.HasElement(10uL);
        }

        // No toddler in town: a townie family gets one, where a grown Sim of it stands.
        static Sim TcfqToddler()
        {
            foreach (Sim p in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (p == null || p.HasBeenDestroyed || !p.InWorld || !p.IsHuman || p.IsSelectable || !p.SimDescription.YoungAdultOrAbove || p.Household == null || p.Household.IsSpecialHousehold || p.LotHome == null || p.LotCurrent == null || p.LotCurrent.IsWorldLot || p.SimDescription.IsGhost) continue;
                SimDescription d = Genetics.MakeSim(Sims3.SimIFace.CAS.CASAgeGenderFlags.Toddler, Sims3.SimIFace.CAS.CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                if (d == null) throw new McpException("the game made no toddler");
                d.FirstName = "Test"; d.LastName = p.SimDescription.LastName;
                p.Household.Add(d);
                Sim k = d.Instantiate(p.Position);
                if (k == null) throw new McpException("the toddler did not appear");
                return k;
            }
            throw new McpException("no townie family for a toddler");
        }

        static object ForceToddlerCarer(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sTcfqHh = null; sTcfqKid = null; sTcfqCensusKid = null;
                bool kids0 = false;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.ToddlerOrBelow && !s.IsSelectable && s.Household != null && !s.Household.IsSpecialHousehold) kids0 = true;
                if (!kids0) { TcfqToddler(); throw new McpException("toddlercarer_force: the new toddler is not in the world yet"); }
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.SimDescription.ToddlerOrBelow || s.LotCurrent == null) continue;
                    if (sTcfqCensusKid == null) sTcfqCensusKid = s;
                    Household hh = s.Household;
                    if (sTcfqHh != null || hh == null) continue;
                    foreach (Sim m in hh.Sims) if (TcfqUnchippedBot(m)) { sTcfqHh = hh; sTcfqKid = s; break; }
                }
                if (sTcfqHh == null)  // no family with such a bot in town: a townie family with a toddler gets one
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.SimDescription.ToddlerOrBelow || s.LotCurrent == null) continue;
                        if (s.Household == null || s.Household == Household.ActiveHousehold || s.Household.IsSpecialHousehold) continue;
                        SimDescription d = Sims3.Gameplay.ActorSystems.OccultRobot.MakeRobot(Sims3.SimIFace.CAS.CASAgeGenderFlags.Adult, Sims3.SimIFace.CAS.CASAgeGenderFlags.Male, Sims3.SimIFace.CAS.RobotForms.Humanoid);
                        if (d == null) throw new McpException("toddlercarer_force: OccultRobot.MakeRobot failed (Into the Future missing?)");
                        s.Household.Add(d);
                        Sim bot = Genetics.InstantiateRobotAndGrantPhone(d, s.Position);
                        if (!TcfqUnchippedBot(bot)) throw new McpException("toddlercarer_force: the new bot is gone or has the nanny chip");
                        sTcfqHh = s.Household; sTcfqKid = s;
                        break;
                    }
                sTcfqBase = (int[])TcfqCounters().Clone(); sTcfqAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["bot_household"] = sTcfqHh != null ? sTcfqHh.Name : "none"; r["census_kid"] = sTcfqCensusKid != null ? sTcfqCensusKid.FullName : "none";
                return r;
            }
            if (sTcfqBase == null) throw new McpException("toddlercarer_force: run op setup first");
            if (op == "trigger")
            {
                sTcfqBase = (int[])TcfqCounters().Clone();
                try
                {
                    if (sTcfqHh != null && sTcfqKid != null && !sTcfqKid.HasBeenDestroyed && sTcfqKid.LotCurrent != null)
                    {
                        int kids, carers, routing; Sim arb;
                        CaregiverRoutingMonitor.CountBabiesToddlersAndCaregivers(sTcfqHh, sTcfqKid.LotCurrent, null, out kids, out carers, out routing, out arb, false);
                        sTcfqCount = "kids " + kids + ", caregivers " + carers + ", unattended " + (arb != null ? arb.FullName : "none");
                    }
                    else sTcfqCount = "no bot household";
                    sTcfqPicks = "none";
                    if (sTcfqCensusKid != null)
                        foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                        {
                            Type t = asm.GetType("Ts3Fixes.Fixes", false);
                            MethodInfo m = t != null ? t.GetMethod("SelfPickupPicks", BindingFlags.Public | BindingFlags.Static) : null;
                            if (m != null) { sTcfqPicks = (string)m.Invoke(null, new object[] { sTcfqCensusKid }); break; }
                        }
                }
                finally { sTcfqAfter = (int[])TcfqCounters().Clone(); }
                Dictionary<string, object> res0 = Util.Obj();
                res0["count"] = sTcfqCount; res0["carrier"] = sTcfqPicks;
                return res0;
            }
            if (op != "read") throw new McpException("toddlercarer_force: op setup|trigger|read");
            if (sTcfqAfter == null) throw new McpException("toddlercarer_force: run op trigger before read");
            int[] c = sTcfqAfter, b = sTcfqBase;
            int wb = c[kTcfqBotWould] - b[kTcfqBotWould], fb = c[kTcfqBot] - b[kTcfqBot], wc = c[kTcfqCarrierWould] - b[kTcfqCarrierWould];
            int fc = c[kTcfqCarrier] - b[kTcfqCarrier], err = c[kTcfqErr] - b[kTcfqErr];
            bool? onC = ModOn("selfpickupcarrier"), onB = ModOn("botcaregiver");
            string verdict = err > 0 ? "NOBUG" : wb >= 1 && fb == 0 ? "BROKEN" : fb >= 1 && wb == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "toddlercarer force (carrier " + (onC == true ? "on" : "off") + ", bot " + (onB == true ? "on" : "off") + "): "
                + (sTcfqHh != null ? sTcfqHh.Name : "no bot household") + "; count: " + sTcfqCount + "; carrier census: " + sTcfqPicks
                + "; would bot " + wb + ", fixed bot " + fb + ", would carrier " + wc + ", fixed carrier " + fc + ", errors " + err + "; verdict: " + verdict;
            res["would_bot_38253"] = wb; res["fixed_bot_38252"] = fb; res["would_carrier_38251"] = wc; res["fixed_carrier_38250"] = fc; res["errors_38254"] = err;
            return res;
        }
    }
}
