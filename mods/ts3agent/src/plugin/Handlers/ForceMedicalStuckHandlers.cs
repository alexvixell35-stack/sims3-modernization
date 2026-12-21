using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // medicalstuck_force {op: setup|trigger|read} (repro medicalstuck-force, docs/2564). Test set-up only.
    // setup: a household Sim is the doctor EA's DoctorTest wants (selectable, Medical career at kMinimumCareerLevelForEmergency
    //   or above: joined and promoted with EA's own calls when needed); an NPC (not selectable, human, child or older, not in a
    //   situation) is moved beside it on its lot. A medical emergency left by an earlier arm is ended with EA's Exit first.
    // trigger: MedicalEmergencySituation.Create(lot, victim) (EA's Medical career trigger; Init cancels the victim's queue and
    //   pushes StartPanic.MedicalEmergency), then the victim is reset before that push runs: the dropped push.
    // read (after a wait): "medicalstuck force (switch off|on): ...; verdict: BROKEN (still in StartPanic, not running,
    //   emergency-in-progress set) | FIXED (exited)".
    public static partial class Handlers
    {
        static void RegisterForceMedicalStuck() { Dispatcher.Register("medicalstuck_force", ForceMedicalStuck); }

        static Sim sMsfDoctor, sMsfVictim;
        static MedicalEmergencySituation sMsfSit;
        static int[] sMsfC0;

        static object ForceMedicalStuck(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            if (op == "setup") return MsfSetup();
            if (sMsfVictim == null) throw new McpException("medicalstuck_force: run op setup first");
            if (op == "trigger") return MsfTrigger();
            if (op != "read") throw new McpException("op: setup, trigger or read");
            if (sMsfSit == null) throw new McpException("medicalstuck_force: run op trigger first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            bool on = ModOn("medicalstuck") == true;
            bool exited = sMsfSit.SituationExited;
            string child = sMsfSit.Child == null ? "none" : sMsfSit.Child.GetType().Name;
            bool busy = MsfInProgress();
            string verdict = exited && !busy ? "FIXED" : !exited && child == "StartPanic" && !sMsfSit.Running && busy ? "BROKEN" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "medicalstuck force (switch " + (on ? "on" : "off") + "): victim " + sMsfVictim.FullName + ", doctor " + sMsfDoctor.FullName
                + ", exited " + exited + ", state " + child + ", running " + sMsfSit.Running + ", emergency in progress " + busy + "; verdict: " + verdict;
            r["would"] = MsfDelta(c, 14400); r["fixed"] = MsfDelta(c, 13540); r["errors"] = MsfDelta(c, 6388);
            return r;
        }

        static int MsfDelta(int[] c, int i) { return c == null || sMsfC0 == null || c.Length <= i ? -1 : c[i] - sMsfC0[i]; }

        static bool MsfInProgress()
        {
            FieldInfo f = typeof(MedicalEmergencySituation).GetField("sEmergencyInProgress", BindingFlags.Static | BindingFlags.NonPublic);
            if (f == null) throw new McpException("MedicalEmergencySituation.sEmergencyInProgress not found");
            return (bool)f.GetValue(null);
        }

        static object MsfSetup()
        {
            sMsfSit = null;
            if (sMsfVictim != null)  // an earlier arm's emergency: EA's Exit (its CleanUp clears sEmergencyInProgress)
            {
                MedicalEmergencySituation old = MedicalEmergencySituation.GetMedicalEmergencySituation(sMsfVictim);
                if (old != null && !old.SituationExited) old.Exit();
            }
            if (MsfInProgress()) throw new McpException("another medical emergency is in progress (EA allows one at a time)");
            // the doctor: a selectable young adult or older of the active household on a lot, a Medical one first, else one with no job
            Sim doc = null;
            Household hh = Household.ActiveHousehold;
            if (hh != null)
                foreach (Sim m in hh.AllActors)
                {
                    if (m == null || !m.IsHuman || !m.IsSelectable || m.LotCurrent == null || !m.SimDescription.YoungAdultOrAbove) continue;
                    if (m.Occupation is Medical) { doc = m; break; }
                    if (doc == null && m.Occupation == null) doc = m;
                }
            if (doc == null) throw new McpException("no selectable young adult or older of the active household on a lot with a Medical job or no job");
            Medical med = doc.Occupation as Medical;
            if (med == null)
            {
                CareerLocation loc = Career.FindClosestCareerLocation(doc, OccupationNames.Medical);
                if (loc == null) throw new McpException("no hospital in this world");
                AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                p.CharacterImportRequest = false;
                if (!doc.AcquireOccupation(p)) throw new McpException("the game refused the Medical job for " + doc.FullName);
                med = doc.Occupation as Medical;
                if (med == null) throw new McpException(doc.FullName + " has no Medical job after joining");
            }
            for (int i = 0; i < 10 && med.Level < Medical.kMinimumCareerLevelForEmergency; i++) med.PromoteSim();
            if (med.Level < Medical.kMinimumCareerLevelForEmergency) throw new McpException("Medical level " + med.Level + " below " + Medical.kMinimumCareerLevelForEmergency);
            Sim victim = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s == sMsfVictim || s.IsSelectable || !s.IsHuman || s.SimDescription == null || !s.SimDescription.ChildOrAbove) continue;
                if (s.Household == doc.Household || s.HasBeenDestroyed || s.Autonomy == null || s.Autonomy.SituationComponent == null) continue;
                if (s.Autonomy.SituationComponent.Situations.Count > 0 || s.Service != null) continue;
                victim = s; break;
            }
            if (victim == null) throw new McpException("no free NPC (human, child or older, in no situation) in the world");
            victim.InteractionQueue.CancelAllInteractions();
            victim.SetPosition(doc.Position + doc.ForwardVector * 1.5f);
            sMsfDoctor = doc; sMsfVictim = victim;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            sMsfC0 = c == null ? null : (int[])c.Clone();
            return "doctor " + doc.FullName + " (Medical level " + med.Level + "), victim " + victim.FullName + " moved to " + doc.LotCurrent.Name;
        }

        static object MsfTrigger()
        {
            Lot lot = sMsfDoctor.LotCurrent;
            if (lot == null || sMsfVictim.LotCurrent != lot) throw new McpException(sMsfVictim.FullName + " is not on the doctor's lot: setup failed");
            sMsfSit = MedicalEmergencySituation.Create(lot, sMsfVictim);
            if (sMsfSit == null) throw new McpException("MedicalEmergencySituation.Create refused (an emergency in progress)");
            if (sMsfSit.SituationExited || sMsfSit.Child == null || sMsfSit.Child.GetType().Name != "StartPanic")
                throw new McpException("the emergency did not stay in StartPanic (no doctor on the lot?): no case");
            sMsfVictim.SetObjectToReset();  // the victim is reset before MedicalEmergency.Run: the push is dropped (docs/2564 case)
            return "emergency made for " + sMsfVictim.FullName + " on " + lot.Name + ", victim reset, running " + sMsfSit.Running;
        }
    }
}
