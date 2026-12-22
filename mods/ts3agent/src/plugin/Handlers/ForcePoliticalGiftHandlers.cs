using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // politicalgift_force (repro politicalgift-force, docs/3502): EA's "high" Business to Political card gives its 500 campaign
    // money only if the job is already Political when TankPerformanceMetrics runs, but at work the transfer is deferred.
    //   {op: "setup"}   picks an instantiated adult human with no job (active household first) and builds a detached Business
    //                   career object owned by it with a pending transfer to Political, Base branch, level 6 (what
    //                   SetupTransferOfOccupation leaves while the Sim is at work)
    //   {op: "trigger"} EA's real TransferToPoliticalCareerHigh (Business's CareerEventList) TankPerformanceMetrics(that career),
    //                   then EA's Career.DoTransferCareer on it (what LeaveJobOnExitCheck runs at the end of the shift): the Sim
    //                   gets the Political job
    //   {op: "read"}    line "politicalgift force (switch off|on): political <bool>, campaign money <n>; would .., pending ..,
    //                   applied .., dropped .., errors ..; verdict: BROKEN|FIXED|NOBUG". BROKEN = Political job, 0 money, would
    //                   up; FIXED = Political job, >= 500 money, applied up.
    //   {op: "undo"}    the Sim leaves the Political job again; its QuitCareers entry for Political is put back as it was.
    public static partial class Handlers
    {
        delegate void PgTransferFn();
        static void RegisterForcePoliticalGift() { Dispatcher.Register("politicalgift_force", ForcePoliticalGift); }

        const int kPgW = 34616, kPgP = 34617, kPgA = 34618, kPgD = 34619, kPgE = 34620;
        const BindingFlags kPgAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        static SimDescription sPgSd;
        static Career sPgCareer;
        static Occupation sPgPrevQuit;
        static bool sPgHadQuit, sPgTriggered;
        static int[] sPgBase;

        static int[] PgCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPgE) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void PgSet(object o, string name, object v)
        {
            FieldInfo f = typeof(Career).GetField(name, kPgAll) ?? typeof(Occupation).GetField(name, kPgAll);
            if (f == null) throw new McpException("politicalgift_force: field " + name + " not found");
            f.SetValue(o, v);
        }

        static SimDescription PgPick()
        {
            List<Sim> all = new List<Sim>(Sims3.Gameplay.Queries.GetObjects<Sim>());
            all.Sort(delegate (Sim x, Sim y) { return (y.IsInActiveHousehold ? 1 : 0) - (x.IsInActiveHousehold ? 1 : 0); });
            foreach (Sim s in all)
            {
                SimDescription sd = s.SimDescription;
                if (s.HasBeenDestroyed || sd == null || s.IsPet || !sd.YoungAdultOrAbove || sd.Elder || sd.Occupation != null || sd.CareerManager == null) continue;
                if (Career.FindClosestCareerLocation(sd, OccupationNames.Political) == null) continue;
                return sd;
            }
            return null;
        }

        static object ForcePoliticalGift(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sPgSd != null; PgUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                PgUndo();
                SimDescription sd = PgPick();
                if (sd == null) throw new McpException("politicalgift_force: no instantiated adult without a job, or no City Hall in this world");
                Career c = (Career)FormatterServices.GetUninitializedObject(typeof(Business));
                PgSet(c, "OwnerDescription", sd);
                PgSet(c, "mTransferCareer", OccupationNames.Political);
                PgSet(c, "mTransferBranchName", "Base");
                PgSet(c, "mTransferLevel", 6);
                sPgHadQuit = sd.CareerManager.QuitCareers.TryGetValue(OccupationNames.Political, out sPgPrevQuit);
                sPgSd = sd; sPgCareer = c; sPgTriggered = false; sPgBase = (int[])PgCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sd.FullName;
                return r;
            }
            if (sPgSd == null) throw new McpException("politicalgift_force: run op setup first");
            if (op == "trigger")
            {
                Career biz = CareerManager.GetStaticCareer(OccupationNames.Business) as Career;
                Business.TransferToPoliticalCareerHigh ev = null;
                if (biz != null) foreach (Career.EventDaily e in biz.CareerEventList) { ev = e as Business.TransferToPoliticalCareerHigh; if (ev != null) break; }
                if (ev == null) throw new McpException("politicalgift_force: Business has no TransferToPoliticalCareerHigh event");
                ev.TankPerformanceMetrics(sPgCareer);
                MethodInfo m = typeof(Career).GetMethod("DoTransferCareer", kPgAll);
                if (m == null) throw new McpException("politicalgift_force: Career.DoTransferCareer not found");
                ((PgTransferFn)Delegate.CreateDelegate(typeof(PgTransferFn), sPgCareer, m))();  // bind-ok: EA's concrete private DoTransferCareer (hooked: Invoke threw TargetException, 12-22 load)
                sPgTriggered = true;
                Dictionary<string, object> t = Util.Obj();
                t["job"] = sPgSd.Occupation == null ? null : sPgSd.Occupation.Guid.ToString();
                return t;
            }
            if (op != "read") throw new McpException("politicalgift_force: op setup|trigger|read|undo");
            if (!sPgTriggered) throw new McpException("politicalgift_force: run op trigger before read");
            Political p = sPgSd.Occupation as Political;
            int money = p == null ? -1 : (int)p.CampaignMoneyRaised;
            int[] k = PgCounters();
            int w = k[kPgW] - sPgBase[kPgW], pe = k[kPgP] - sPgBase[kPgP], ap = k[kPgA] - sPgBase[kPgA], dr = k[kPgD] - sPgBase[kPgD], er = k[kPgE] - sPgBase[kPgE];
            bool? on = ModOn("politicalgift");
            string verdict = er > 0 || p == null ? "NOBUG" : money == 0 && w >= 1 && ap == 0 ? "BROKEN" : money >= 500 && ap >= 1 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "politicalgift force (switch " + (on == true ? "on" : "off") + "): political " + (p != null) + ", campaign money " + money
                + "; would " + w + ", pending " + pe + ", applied " + ap + ", dropped " + dr + ", errors " + er + "; verdict: " + verdict;
            res["would_34616"] = w; res["applied_34618"] = ap; res["errors_34620"] = er;
            return res;
        }

        static void PgUndo()
        {
            try
            {
                if (sPgSd != null && sPgSd.Occupation is Political && sPgTriggered)
                {
                    sPgSd.Occupation.LeaveJob(Career.LeaveJobReason.kQuit);
                    if (sPgSd.CareerManager != null)
                    {
                        if (sPgHadQuit) sPgSd.CareerManager.QuitCareers[OccupationNames.Political] = sPgPrevQuit;
                        else sPgSd.CareerManager.QuitCareers.Remove(OccupationNames.Political);
                    }
                }
            }
            finally { sPgSd = null; sPgCareer = null; sPgPrevQuit = null; sPgHadQuit = false; sPgTriggered = false; sPgBase = null; }
        }
    }
}
