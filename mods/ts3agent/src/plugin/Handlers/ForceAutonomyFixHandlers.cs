using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Agent
{
    // Forced repros of AutonomyFix.cs (docs/2034). Each {op: "trigger"} makes the bug state on an active-household human
    // with EA's own methods and makes one synchronous call into EA's hooked method, counters taken around it; {op: "read"}
    // returns "<sw> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" plus the call's counter deltas.
    // The hh twin of each switch is flipped with it by the repro, so household Sims are in scope on the on arm.
    // funexittest_force: Hunger set between the user-directed limit (kFunExitHunger) and the autonomous one
    //   (kAutonomousFunExitHunger), other motives full, then Motives.FunInteractionTest(false). EA answers "not blocked"
    //   (BROKEN); the fix answers "blocked" at the exit's limit (FIXED).
    // bedtimeenergydesire_force: a Sim whose IsTimeForBed is true (the repro sets the clock to 02:00); Energy is stepped
    //   down from Autonomy.kEnergyThresholdBelowWhichTheyWantToSleepWhenSleepyDuringTheirBedTime until EA's
    //   HowMuchCommodityChangeIsDesired(Energy, +1) answers kDesireToGoToSleepWhenSleepy (a gain: the hook passes it untouched),
    //   then the same call with a -10 change. EA answers the bedtime constant (BROKEN); the fix answers 0 (FIXED).
    // decayfreezerestore_force: BuffPristine added (its OnAddition freezes Hygiene decay), then EA's
    //   Motives.RestoreDecay(Hygiene). EA leaves Hygiene decaying with the buff on (BROKEN); the fix freezes it again (FIXED).
    //   The buff is removed after the read-back (its OnRemoval restores decay).
    public static partial class Handlers
    {
        static void RegisterForceAutonomyFix()
        {
            Dispatcher.Register("funexittest_force", ForceFunExitTest);
            Dispatcher.Register("bedtimeenergydesire_force", ForceBedtimeEnergyDesire);
            Dispatcher.Register("decayfreezerestore_force", ForceDecayFreezeRestore);
        }

        const int kAffLast = 23297;
        static int[] sAffBase, sAffAfter;
        static string sAffWhich, sAffFacts;
        static bool sAffBroken, sAffFixed;

        static int[] AffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kAffLast) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // An instantiated teen-or-older human of the active household (setup_sims ran: idle, autonomy off), not alien, not a bot.
        static Sim AffSim(string why, bool needBedtime)
        {
            Household hh = Household.ActiveHousehold;
            if (hh == null || hh.Sims == null) throw new McpException(why + ": no active household");
            foreach (Sim s in hh.Sims)
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Motives == null || !s.IsHuman) continue;
                SimDescription sd = s.SimDescription;
                if (!sd.TeenOrAbove || sd.IsAlien || sd.IsEP11Bot) continue;
                if (needBedtime && !s.IsTimeForBed) continue;
                return s;
            }
            throw new McpException(why + ": no teen-or-older human of the active household" + (needBedtime ? " whose IsTimeForBed is true (clock at 02:00?)" : ""));
        }

        static float AffStaticFloat(Type t, string name)
        {
            FieldInfo f = t.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null || f.FieldType != typeof(float)) throw new McpException(t.Name + "." + name + " not found");
            return (float)f.GetValue(null);
        }

        static Dictionary<string, object> AffRead(string sw, string which, int would, int fix, int err)
        {
            if (sAffWhich != which || sAffAfter == null) throw new McpException(sw + "_force: run op trigger first");
            int dw = sAffAfter[would] - sAffBase[would], df = sAffAfter[fix] - sAffBase[fix], de = sAffAfter[err] - sAffBase[err];
            bool? on = ModOn(sw);
            string verdict = de > 0 ? "NOBUG" : dw > 0 && df == 0 && sAffBroken ? "BROKEN" : df > 0 && dw == 0 && sAffFixed ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sAffFacts + "; would " + dw + ", fixed " + df + ", errors " + de + "; verdict: " + verdict;
            res["would_" + would] = dw; res["fixed_" + fix] = df; res["errors_" + err] = de;
            return res;
        }

        static object ForceFunExitTest(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "read") return AffRead("funexittest", "fun", 23280, 23281, 23284);
            if (op != "trigger") throw new McpException("funexittest_force: op trigger|read");
            Sim sim = AffSim("funexittest_force", false);
            float user = AffStaticFloat(typeof(Motives), "kFunExitHunger"), auto = AffStaticFloat(typeof(Motives), "kAutonomousFunExitHunger");
            if (!(auto > user + 2f)) throw new McpException("funexittest_force: no Hunger gap (kFunExitHunger " + user + ", kAutonomousFunExitHunger " + auto + "), the bug cannot show");
            Motives m = sim.Motives;
            float want = (user + auto) / 2f, old = m.GetValue(CommodityKind.Hunger);
            m.CheatValue(CommodityKind.Bladder, 100f); m.CheatValue(CommodityKind.Energy, 100f); m.CheatValue(CommodityKind.Social, 100f);
            m.CheatValue(CommodityKind.Hunger, want);
            float got = m.GetValue(CommodityKind.Hunger);
            if (!(got > user && got <= auto)) throw new McpException("funexittest_force: Hunger reads " + got + " after the set, not inside (" + user + ", " + auto + "]");
            bool blocked;
            try
            {
                sAffBase = (int[])AffCounters().Clone();
                blocked = m.FunInteractionTest(false);
                sAffAfter = (int[])AffCounters().Clone();
            }
            finally { m.CheatValue(CommodityKind.Hunger, old); }
            sAffWhich = "fun";
            sAffBroken = !blocked; sAffFixed = blocked;
            sAffFacts = sim.FullName + " Hunger " + got + " (user limit " + user + ", autonomous limit " + auto + "), FunInteractionTest(false) = " + (blocked ? "blocked" : "not blocked");
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = sim.FullName; r["hunger"] = got; r["blocked"] = blocked;
            return r;
        }

        static object ForceBedtimeEnergyDesire(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "read") return AffRead("bedtimeenergydesire", "bed", 23285, 23286, 23287);
            if (op != "trigger") throw new McpException("bedtimeenergydesire_force: op trigger|read");
            Sim sim = AffSim("bedtimeenergydesire_force", true);
            InteractionScorer sc = sim.Autonomy == null ? null : sim.Autonomy.InteractionScorer;
            if (sc == null) throw new McpException("bedtimeenergydesire_force: " + sim.FullName + " has no InteractionScorer");
            float bedtime = AutonomyT.kDesireToGoToSleepWhenSleepy;
            float top = AutonomyT.kEnergyThresholdBelowWhichTheyWantToSleepWhenSleepyDuringTheirBedTime;
            Motives m = sim.Motives;
            float old = m.GetValue(CommodityKind.Energy), at = float.NaN;
            float got;
            try
            {
                for (float e = top; e >= -100f; e -= 5f)
                {
                    m.CheatValue(CommodityKind.Energy, e);
                    if (sc.HowMuchCommodityChangeIsDesired(CommodityKind.Energy, 1f) == bedtime) { at = m.GetValue(CommodityKind.Energy); break; }
                }
                if (float.IsNaN(at)) throw new McpException("bedtimeenergydesire_force: EA's Energy desire is never the bedtime constant for " + sim.FullName + " from " + top + " down to -100 (curve not flat there)");
                sAffBase = (int[])AffCounters().Clone();
                got = sc.HowMuchCommodityChangeIsDesired(CommodityKind.Energy, -10f);
                sAffAfter = (int[])AffCounters().Clone();
            }
            finally { m.CheatValue(CommodityKind.Energy, old); }
            sAffWhich = "bed";
            sAffBroken = got == bedtime; sAffFixed = got == 0f;
            sAffFacts = sim.FullName + " at bedtime, Energy " + at + ", HowMuchCommodityChangeIsDesired(Energy, -10) = " + got + " (bedtime constant " + bedtime + ")";
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = sim.FullName; r["energy"] = at; r["desire"] = got;
            return r;
        }

        static object ForceDecayFreezeRestore(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "read") return AffRead("decayfreezerestore", "decay", 23291, 23292, 23293);
            if (op != "trigger") throw new McpException("decayfreezerestore_force: op trigger|read");
            Sim sim = AffSim("decayfreezerestore_force", false);
            ulong guid = 0;
            if (BuffManager.BuffDictionary != null)
                foreach (KeyValuePair<ulong, BuffInstance> kv in BuffManager.BuffDictionary)
                    if (kv.Value != null && kv.Value.mBuff is BuffPristine) { guid = kv.Key; break; }
            if (guid == 0) throw new McpException("decayfreezerestore_force: no BuffPristine in BuffManager.BuffDictionary");
            BuffManager bm = sim.BuffManager;
            Motives m = sim.Motives;
            Motive hyg = m.GetMotive(CommodityKind.Hygiene);
            if (bm == null || hyg == null) throw new McpException("decayfreezerestore_force: " + sim.FullName + " has no buff manager or Hygiene");
            bool had = bm.HasElement(guid);
            if (!had && !bm.AddElement(guid, Origin.None)) throw new McpException("decayfreezerestore_force: BuffPristine not added to " + sim.FullName);
            bool decay;
            try
            {
                if (!bm.HasElement(guid)) throw new McpException("decayfreezerestore_force: BuffPristine not on " + sim.FullName + " after the add");
                if (hyg.HasDecay) throw new McpException("decayfreezerestore_force: Hygiene still decays with BuffPristine on (its OnAddition did not freeze it)");
                sAffBase = (int[])AffCounters().Clone();
                m.RestoreDecay(CommodityKind.Hygiene);
                sAffAfter = (int[])AffCounters().Clone();
                decay = hyg.HasDecay;
            }
            finally { if (!had) bm.RemoveElement(guid); }
            sAffWhich = "decay";
            sAffBroken = decay; sAffFixed = !decay;
            sAffFacts = sim.FullName + " with BuffPristine, after RestoreDecay(Hygiene) Hygiene " + (decay ? "decays" : "stays frozen");
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = sim.FullName; r["hygiene_decays"] = decay;
            return r;
        }
    }
}
