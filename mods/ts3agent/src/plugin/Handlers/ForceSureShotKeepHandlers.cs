using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // Forced repro of ts3fixes sureshotkeep (repro sureshotkeep-force, docs/963): CareerEventManager.CancelAllActiveEvents (what
    // Sim.NullSelectableSimManagers runs when a Sim stops being selectable) on a career that has a sure-shot event. Test set-up only.
    // sureshotkeep_force {op: "setup"}: picks a household Sim whose career has a sure-shot event (Career.SureShotEvent, career
    //   event rows with SureShotEvent=1); when none has one, a household adult without a job joins the first such career with a
    //   workplace in this world (EA's AcquireOccupation, as the `career join` step). The manager's reference is put back with EA's
    //   own CareerEventManager.OnLoadFixup when an earlier arm lost it; counters snapshotted.
    // {op: "trigger"}: EA's CancelAllActiveEvents on that manager (the hooked method).
    // {op: "read"}: "line" = "sureshotkeep force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceSureShotKeep() { Dispatcher.Register("sureshotkeep_force", ForceSureShotKeep); }

        static Sim sFssSim;
        static int[] sFssC0;
        static string sFssFacts = "", sFssVerdict = "";

        static int[] FssCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 6932) throw new McpException("sureshotkeep_force: ts3fixes counters 6930-6932 missing (ts3fixes without sureshotkeep loaded?)");
            return c;
        }

        static FieldInfo FssField()
        {
            FieldInfo f = typeof(CareerEventManager).GetField("SureShotEvent", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("sureshotkeep_force: CareerEventManager.SureShotEvent not found");
            return f;
        }

        static Career FssCareer(Sim x)
        {
            if (x == null || x.HasBeenDestroyed || !x.InWorld || x.SimDescription == null || x.Household != Household.ActiveHousehold) return null;
            Career c = x.SimDescription.Occupation as Career;
            return c != null && c.SureShotEvent != null && c.CareerEventManager != null ? c : null;
        }

        static object ForceSureShotKeep(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = FssCounters();
            FieldInfo f = FssField();
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null) throw new McpException("sureshotkeep_force setup: no active household");
                Sim pick = FssCareer(sFssSim) != null ? sFssSim : null;
                string how = "had the career";
                foreach (Sim x in hh.AllActors) if (pick == null && FssCareer(x) != null) pick = x;
                if (pick == null)
                {
                    foreach (Sim x in hh.AllActors)
                    {
                        if (pick != null) break;
                        if (x == null || !x.InWorld || !x.SimDescription.IsHuman || !x.SimDescription.YoungAdultOrAdult || x.SimDescription.Occupation != null) continue;
                        foreach (Occupation o in CareerManager.OccupationList)
                        {
                            Career k = o as Career;
                            if (k == null || k.SureShotEvent == null) continue;
                            CareerLocation loc = Career.FindClosestCareerLocation(x, k.Guid);
                            if (loc == null) continue;
                            AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                            p.CharacterImportRequest = false;
                            if (x.AcquireOccupation(p) && FssCareer(x) != null) { pick = x; how = "joined " + k.Guid; break; }
                        }
                    }
                }
                if (pick == null) throw new McpException("sureshotkeep_force setup: no household Sim with a sure-shot career, and no jobless household adult could join one (no workplace in this world?)");
                sFssSim = pick;
                CareerEventManager m = FssCareer(pick).CareerEventManager;
                if (f.GetValue(m) == null) m.OnLoadFixup();  // EA's own restore (what a load does), so each arm starts from the intact state
                if (f.GetValue(m) == null) throw new McpException("sureshotkeep_force setup: the manager has no sure-shot reference even after OnLoadFixup");
                sFssC0 = (int[])c.Clone();
                sFssFacts = ""; sFssVerdict = "";
                r["sim"] = pick.FullName;
                r["career"] = FssCareer(pick).Guid.ToString();
                r["how"] = how;
                return r;
            }
            if (op == "trigger")
            {
                Career k = FssCareer(sFssSim);
                if (k == null || sFssC0 == null) throw new McpException("sureshotkeep_force trigger: run setup first");
                k.CareerEventManager.CancelAllActiveEvents();
                bool lost = f.GetValue(k.CareerEventManager) == null;
                sFssFacts = sFssSim.FullName + " (household, " + k.Guid + ") after CancelAllActiveEvents: sure-shot reference " + (lost ? "lost (null)" : "kept");
                sFssVerdict = lost ? "BROKEN" : "FIXED";
                r["facts"] = sFssFacts;
                return r;
            }
            if (sFssC0 == null) throw new McpException("sureshotkeep_force read: run setup and trigger first");
            int dWould = c[6931] - sFssC0[6931], dFixed = c[6930] - sFssC0[6930], dErr = c[6932] - sFssC0[6932];
            bool on = ModOn("sureshotkeep") == true;
            // the hook must have seen the cancel (would or fixed), else the case was not made
            string verdict = sFssVerdict.Length == 0 || dWould + dFixed == 0 ? "NOBUG" : sFssVerdict;
            string line = "sureshotkeep force (switch " + (on ? "on" : "off") + "): " + (sFssFacts.Length > 0 ? sFssFacts : "not triggered")
                + ", counters would +" + dWould + " fixed +" + dFixed + " errors +" + dErr + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line;
            r["would"] = dWould; r["fixed"] = dFixed; r["errors"] = dErr;
            return r;
        }
    }
}
