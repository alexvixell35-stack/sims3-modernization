using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // careertransfergate_force (repro careertransfergate-force, docs/3501): EA's career transfer card shows a Yes/No offer
    // that DoTransfer then refuses in silence.
    //   {op: "setup"}   a bare Science career at level 5 owned by the active Sim (not its job: a detached object), and in the
    //                   Sim's QuitCareers a bare Medical entry with HighestLevelAchieved 1 (an existing entry is set aside and
    //                   put back by undo). Science's TransferToMedicalCareer rolls 4..6, Medical's Base has them all, so the
    //                   dialog is shown and DoTransfer's quit-career test refuses every roll.
    //   {op: "trigger"} runs EA's real event (from Science's CareerEventList) RunEvent(career) as a script task; the off arm
    //                   then needs an auto_dialog {accept: true} to answer the offer with Yes.
    //   {op: "read"}    line "careertransfergate force (switch off|on): done <bool>, transfer set up <bool>; would .., skipped ..,
    //                   branch .., errors ..; verdict: BROKEN|FIXED|NOBUG". BROKEN = the run ended, no transfer was set up and
    //                   would 34608 went up (the offer was shown and accepted for nothing); FIXED = the run ended at once,
    //                   skipped 34609 up, would 0.
    //   {op: "undo"}    restores QuitCareers and drops the bare career.
    public static partial class Handlers
    {
        static void RegisterForceCareerTransferGate() { Dispatcher.Register("careertransfergate_force", ForceCareerTransferGate); }

        const int kCtgW = 34608, kCtgS = 34609, kCtgB = 34610, kCtgE = 34611;
        const BindingFlags kCtgAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static SimDescription sCtgSd;
        static Career sCtgCareer;
        static Career.EventDaily sCtgEvent;
        static Occupation sCtgPrevQuit;
        static bool sCtgHadQuit, sCtgDone, sCtgStarted;
        static int[] sCtgBase;

        static int[] CtgCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCtgE) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void CtgSet(Type t, object o, string name, object v)
        {
            for (Type k = t; k != null; k = k.BaseType)
            {
                FieldInfo f = k.GetField(name, kCtgAll | BindingFlags.DeclaredOnly);
                if (f != null) { f.SetValue(o, v); return; }
            }
            throw new McpException("careertransfergate_force: field " + name + " not found on " + t.Name);
        }

        static object ForceCareerTransferGate(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sCtgSd != null; CtgUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                CtgUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.SimDescription == null || sim.SimDescription.CareerManager == null) throw new McpException("careertransfergate_force: no active Sim with a career manager");
                SimDescription sd = sim.SimDescription;
                Career sci = CareerManager.GetStaticCareer(OccupationNames.Science) as Career;
                Career med = CareerManager.GetStaticCareer(OccupationNames.Medical) as Career;
                if (sci == null || med == null) throw new McpException("careertransfergate_force: Science or Medical career missing");
                Career.EventDaily ev = null;
                foreach (Career.EventDaily e in sci.CareerEventList) if (e is Science.TransferToMedicalCareer) { ev = e; break; }
                if (ev == null) throw new McpException("careertransfergate_force: Science has no TransferToMedicalCareer event");
                Dictionary<int, CareerLevel> sb;
                if (!sci.CareerLevels.TryGetValue("Base", out sb) || !sb.ContainsKey(5)) throw new McpException("careertransfergate_force: Science Base level 5 missing");
                Career c = (Career)FormatterServices.GetUninitializedObject(typeof(Science));
                CtgSet(typeof(Science), c, "mCurLevel", sb[5]);
                CtgSet(typeof(Science), c, "OwnerDescription", sd);
                Occupation q = (Occupation)FormatterServices.GetUninitializedObject(typeof(Medical));
                CtgSet(typeof(Medical), q, "mHighestLevelAchievedVal", 1);
                Dictionary<OccupationNames, Occupation> quit = sd.CareerManager.QuitCareers;
                sCtgHadQuit = quit.TryGetValue(OccupationNames.Medical, out sCtgPrevQuit);
                quit[OccupationNames.Medical] = q;
                sCtgSd = sd; sCtgCareer = c; sCtgEvent = ev; sCtgDone = false; sCtgStarted = false; sCtgBase = (int[])CtgCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sd.FullName; r["had_quit_medical"] = sCtgHadQuit;
                return r;
            }
            if (sCtgSd == null) throw new McpException("careertransfergate_force: run op setup first");
            if (op == "trigger")
            {
                Career c = sCtgCareer; Career.EventDaily ev = sCtgEvent;
                sCtgStarted = true;
                RunAsync("careertransfergate_force RunEvent", delegate { try { ev.RunEvent(c); } finally { sCtgDone = true; } });
                Dictionary<string, object> t = Util.Obj();
                t["started"] = true;
                return t;
            }
            if (op != "read") throw new McpException("careertransfergate_force: op setup|trigger|read|undo");
            if (!sCtgStarted) throw new McpException("careertransfergate_force: run op trigger before read");
            FieldInfo tf = typeof(Career).GetField("mTransferCareer", kCtgAll);
            bool setUp = tf != null && (OccupationNames)tf.GetValue(sCtgCareer) != OccupationNames.Undefined;
            int[] k = CtgCounters();
            int w = k[kCtgW] - sCtgBase[kCtgW], s = k[kCtgS] - sCtgBase[kCtgS], b = k[kCtgB] - sCtgBase[kCtgB], e2 = k[kCtgE] - sCtgBase[kCtgE];
            bool? on = ModOn("careertransfergate");
            string verdict = e2 > 0 || !sCtgDone ? "NOBUG" : !setUp && w >= 1 && s == 0 ? "BROKEN" : !setUp && s >= 1 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "careertransfergate force (switch " + (on == true ? "on" : "off") + "): done " + sCtgDone + ", transfer set up " + setUp
                + "; would " + w + ", skipped " + s + ", branch " + b + ", errors " + e2 + "; verdict: " + verdict;
            res["would_34608"] = w; res["skipped_34609"] = s; res["errors_34611"] = e2;
            return res;
        }

        static void CtgUndo()
        {
            try
            {
                if (sCtgSd != null && sCtgSd.CareerManager != null)
                {
                    if (sCtgHadQuit) sCtgSd.CareerManager.QuitCareers[OccupationNames.Medical] = sCtgPrevQuit;
                    else sCtgSd.CareerManager.QuitCareers.Remove(OccupationNames.Medical);
                }
            }
            finally { sCtgSd = null; sCtgCareer = null; sCtgEvent = null; sCtgPrevQuit = null; sCtgHadQuit = false; sCtgDone = false; sCtgStarted = false; sCtgBase = null; }
        }
    }
}
