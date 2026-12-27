using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Agent
{
    // horsecompfreeze_force (repro horsecompfreeze-force, docs/2197): EquestrianCenter.EnterEquestrianCompetition freezes the
    // rider's and the horse's Fun in InRabbitHole and resumes them only on the normal path; Cleanup does not.
    //   {op: "run", case: "reset"}   rider = the active Sim, horse = a horse of the world (else another Sim): Fun decay on for
    //                   both, then on a new EnterEquestrianCompetition (no rabbit hole) EA's FreezeRiderMotives(rider) and
    //                   FreezeHorseMotives(horse) (the swapped methods), then Cleanup() as a reset inside the race runs it (EA's
    //                   Cleanup ends on the rabbit hole it does not have; that NullReferenceException is caught and named).
    //                   Line "horsecompfreeze force (switch off|on) reset: ...; verdict: BROKEN|FIXED|NOBUG": BROKEN = Fun still
    //                   frozen and would 29616 up; FIXED = Fun back on for both and fixed 29617 up.
    //   {op: "run", case: "resume"}  the same, but the rider's Hunger is frozen first (another owner), and EA's ResumeMotives
    //                   (by reflection) runs for horse and rider before Cleanup, as on the normal path. Line
    //                   "horsecompfreeze force (kinds off|on) resume: ...; verdict: SHARED|OWN|NOBUG": SHARED = EA's blanket
    //                   restore also ended the Hunger freeze; OWN = Fun back on, Hunger kept frozen, 29619 up.
    // Each run puts the touched kinds back to their state before it, per kind.
    public static partial class Handlers
    {
        delegate void HcfResumeFn(Sim sim);
        static void RegisterForceHorseCompFreeze() { Dispatcher.Register("horsecompfreeze_force", ForceHorseCompFreeze); }

        static int[] HcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 29623) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool HcfOnK(Sim s, CommodityKind k)
        {
            Motive m = s.Motives.GetMotive(k);
            return m == null || m.HasDecay;
        }

        static void HcfPut(Sim s, CommodityKind k, bool on)
        {
            if (on) s.Motives.RestoreDecay(k); else s.Motives.FreezeDecay(k, false);
        }

        // The kinds EA's tuning freezes for that part (kRiderCommoditiesToFreeze / kHorseCommoditiesToFreeze) which the Sim has.
        static List<CommodityKind> HcfTuned(Sim s, string field)
        {
            FieldInfo f = typeof(EquestrianCenter).GetField(field, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            CommodityKind[] all = f != null ? f.GetValue(null) as CommodityKind[] : null;
            if (all == null) throw new McpException("horsecompfreeze_force: EquestrianCenter." + field + " not found");
            List<CommodityKind> l = new List<CommodityKind>();
            foreach (CommodityKind k in all) if (s.Motives.GetMotive(k) != null && !l.Contains(k)) l.Add(k);
            return l;
        }

        // 1 every kind decays, 0 none does, 2 mixed
        static int HcfState(Sim s, List<CommodityKind> kinds)
        {
            int on = 0;
            foreach (CommodityKind k in kinds) if (HcfOnK(s, k)) on++;
            return on == kinds.Count ? 1 : on == 0 ? 0 : 2;
        }

        static string HcfNames(List<CommodityKind> kinds)
        {
            string r = "";
            foreach (CommodityKind k in kinds) r += (r.Length > 0 ? "+" : "") + k;
            return r;
        }

        static object ForceHorseCompFreeze(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run"), cs = a.Str("case", "reset");
            if (op != "run" || (cs != "reset" && cs != "resume")) throw new McpException("horsecompfreeze_force: op run, case reset|resume");
            Sim rider = Sim.ActiveActor;
            if (rider == null || rider.HasBeenDestroyed || !rider.InWorld || rider.Motives == null || rider.Motives.GetMotive(CommodityKind.Fun) == null)
                throw new McpException("horsecompfreeze_force: no active Sim with Fun in the world");
            Sim horse = null;
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (x == null || x == rider || x.HasBeenDestroyed || !x.InWorld || x.Motives == null) continue;
                if (x.IsHorse) { horse = x; break; }
            }
            if (horse == null) throw new McpException("horsecompfreeze_force: no horse in the world (spawn_horse first)");
            List<CommodityKind> rk = HcfTuned(rider, "kRiderCommoditiesToFreeze"), hk = HcfTuned(horse, "kHorseCommoditiesToFreeze");
            string kindText = "kinds rider " + HcfNames(rk) + ", horse " + HcfNames(hk);
            if (rk.Count == 0 || hk.Count == 0) throw new McpException("horsecompfreeze_force: EA's tuning freezes nothing here: " + kindText);
            bool resume = cs == "resume";
            bool rHunger = HcfOnK(rider, CommodityKind.Hunger);
            List<CommodityKind> rWas = rk.FindAll(delegate(CommodityKind k) { return !HcfOnK(rider, k); }), hWas = hk.FindAll(delegate(CommodityKind k) { return !HcfOnK(horse, k); });
            foreach (CommodityKind k in rk) rider.Motives.RestoreDecay(k);
            foreach (CommodityKind k in hk) horse.Motives.RestoreDecay(k);
            if (resume) rider.Motives.FreezeDecay(CommodityKind.Hunger, false); // another owner's freeze
            int[] b = (int[])HcfCounters().Clone();
            EquestrianCenter.EnterEquestrianCompetition ia = new EquestrianCenter.EnterEquestrianCompetition();
            ia.FreezeRiderMotives(rider);
            ia.FreezeHorseMotives(horse);
            bool frozeR = HcfState(rider, rk) == 0, frozeH = HcfState(horse, hk) == 0;
            if (resume)
            {
                MethodInfo mi = typeof(EquestrianCenter.EnterEquestrianCompetition).GetMethod("ResumeMotives", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (mi == null) throw new McpException("horsecompfreeze_force: EnterEquestrianCompetition.ResumeMotives not found");
                HcfResumeFn back = (HcfResumeFn)Delegate.CreateDelegate(typeof(HcfResumeFn), ia, mi);  // bind-ok: concrete; hooked, so Invoke would throw
                back(horse);
                back(rider);
            }
            string tail = "none";
            try { ia.Cleanup(); }
            catch (NullReferenceException) { tail = "NullReferenceException (no rabbit hole)"; }
            int[] c = HcfCounters();
            bool rFunOn = HcfState(rider, resume ? rk.FindAll(delegate(CommodityKind k) { return k != CommodityKind.Hunger; }) : rk) == 1, hFunOn = HcfState(horse, hk) == 1, rHungerOn = HcfOnK(rider, CommodityKind.Hunger);
            foreach (CommodityKind k in rk) HcfPut(rider, k, !rWas.Contains(k));
            foreach (CommodityKind k in hk) HcfPut(horse, k, !hWas.Contains(k));
            HcfPut(rider, CommodityKind.Hunger, rHunger);
            int would = c[29616] - b[29616], fixedN = c[29617] - b[29617], kinds = c[29618] - b[29618], perKind = c[29619] - b[29619], err = c[29623] - b[29623];
            string verdict;
            Dictionary<string, object> res = Util.Obj();
            if (!resume)
            {
                bool? on = ModOn("horsecompfreeze");
                verdict = err > 0 || !frozeR || !frozeH ? "NOBUG" : would > 0 && fixedN == 0 && !rFunOn && !hFunOn ? "BROKEN" : fixedN > 0 && would == 0 && rFunOn && hFunOn ? "FIXED" : "NOBUG";
                res["line"] = "horsecompfreeze force (switch " + (on == true ? "on" : "off") + ") reset: rider " + rider.FullName + ", horse " + horse.FullName + ", " + kindText
                    + ", frozen by the competition " + frozeR + "/" + frozeH + ", after Cleanup decay rider " + (rFunOn ? "on" : "off") + ", horse " + (hFunOn ? "on" : "off")
                    + "; would " + would + ", fixed " + fixedN + " (kinds " + kinds + "), errors " + err + ", EA cleanup tail " + tail + "; verdict: " + verdict;
            }
            else
            {
                bool? on = ModOn("horsecompfreezekinds");
                verdict = err > 0 || !frozeR ? "NOBUG" : rFunOn && rHungerOn && perKind == 0 ? "SHARED" : rFunOn && hFunOn && !rHungerOn && perKind > 0 ? "OWN" : "NOBUG";
                res["line"] = "horsecompfreeze force (kinds " + (on == true ? "on" : "off") + ") resume: rider " + rider.FullName + ", horse " + horse.FullName
                    + ", after ResumeMotives decay rider " + (rFunOn ? "on" : "off") + ", horse " + (hFunOn ? "on" : "off") + ", rider Hunger (other owner) " + (rHungerOn ? "on" : "off")
                    + "; resume per kind " + perKind + ", Cleanup fixed " + fixedN + ", errors " + err + ", EA cleanup tail " + tail + "; verdict: " + verdict;
            }
            res["would_29616"] = would; res["fixed_29617"] = fixedN; res["kinds_29618"] = kinds; res["resume_kinds_29619"] = perKind; res["errors_29623"] = err;
            return res;
        }
    }
}
