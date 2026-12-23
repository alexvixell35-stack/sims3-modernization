using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // promsteal_force (docs/2546): the forced repro of promsteal. Test set-up only, NPCs only (promsteal's NPC scope).
    // op setup: three unpartnered NPCs P, N, M of one age (teens first) from three households, P instantiated. N and M go steady
    //   with EA's own SetPartner + MakeCommitment + Partner LTR; P and N become prom dates (EA's PromSituation.AddPromDate; when no
    //   prom is scheduled, a bare PromSituation without alarms or announcement is set as sInstance and removed again at cleanup).
    // op trigger: runs EA's PromSituation.ExecuteEventForActor(SealTheDeal, P) as a task; its AcceptCancelDialog is answered by
    //   the autopilot (repro step dialog_expect accept:true rules:false before this one).
    // op read: "done" once the event returned; "line" = "promsteal force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the
    //   counter deltas since setup. BROKEN: accepted, M has no partner, M-N still MakeCommitment without BreakUp. FIXED: accepted
    //   and M-N carries EA's BreakUp bit, MakeCommitment gone.
    // op cleanup: removes the prom dates (and the bare situation), the Sims' new relationships stay (NPCs of a test save).
    public static partial class Handlers
    {
        delegate void PsfExecFn(int promEvent, Sim actor);  // PromEvent is a private enum
        static void RegisterForcePromSteal() { Dispatcher.Register("promsteal_force", ForcePromSteal); }

        const BindingFlags kPsfAny = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        static SimDescription sPsfP, sPsfN, sPsfM;
        static readonly List<SimDescription> sPsfUsed = new List<SimDescription>();
        static int[] sPsfBase;
        static bool sPsfCreated, sPsfDone;
        static string sPsfError;
        static readonly int[] kPsfSlots = { 14200, 13450, 13451, 13452, 13453 };
        static readonly string[] kPsfNames = { "would", "fixed", "fixed_hh", "hh_left", "errors" };

        static object ForcePromSteal(Args a)
        {
            string op = a.Str("op", "read");
            if (op == "setup") return PsfSetup();
            if (op == "trigger") return PsfTrigger();
            if (op == "read") return PsfRead();
            if (op == "cleanup") return PsfCleanup();
            throw new McpException("promsteal_force: op setup|trigger|read|cleanup");
        }

        static int[] PsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14200) throw new McpException("promsteal_force: ts3fixes counters missing or below slot 14200 (old ts3fixes package)");
            return c;
        }

        static bool PsfEligible(SimDescription d, Household active)
        {
            return d != null && !d.IsDead && d.IsHuman && d.Partner == null && !sPsfUsed.Contains(d) && d.Household != null && d.Household != active
                && !d.Household.IsSpecialHousehold && !d.IsPregnant && (d.CreatedSim == null || !d.CreatedSim.IsSelectable);
        }

        static object PsfSetup()
        {
            int[] c = PsfCounters();
            FieldInfo inst = typeof(PromSituation).GetField("sInstance", kPsfAny), dates = typeof(PromSituation).GetField("mDates", kPsfAny);
            if (inst == null || dates == null) throw new McpException("promsteal_force: PromSituation.sInstance or mDates not found");
            Household active = Household.ActiveHousehold;
            foreach (CASAgeGenderFlags age in new CASAgeGenderFlags[] { CASAgeGenderFlags.Teen, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Adult })
            {
                SimDescription p = null, n = null, m = null;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h == active || h.IsSpecialHousehold) continue;
                    SimDescription hp = null, hn = null;  // one Sim per household for the trio: no relatives paired
                    foreach (SimDescription d in h.AllSimDescriptions)
                    {
                        if (d.Age != age || !PsfEligible(d, active)) continue;
                        if (d.CreatedSim != null && hp == null) hp = d; else if (hn == null) hn = d;
                    }
                    if (p == null && hp != null) p = hp;
                    else if (n == null && (hn ?? hp) != null) n = hn ?? hp;
                    else if (m == null && (hn ?? hp) != null) m = hn ?? hp;
                    if (p != null && n != null && m != null) break;
                }
                if (p == null || n == null || m == null) continue;
                // N and M go steady (EA's own calls, as a Make Commitment accept does)
                n.SetPartner(m);
                Relationship nm = Relationship.Get(n, m, true);
                nm.LTR.ForceChangeState(LongTermRelationshipTypes.Partner);
                nm.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.MakeCommitment);
                if (inst.GetValue(null) == null)
                {
                    PromSituation bare = (PromSituation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PromSituation));
                    dates.SetValue(bare, Activator.CreateInstance(dates.FieldType));
                    inst.SetValue(null, bare);
                    sPsfCreated = true;
                }
                PromSituation.AddPromDate(p, n);
                sPsfP = p; sPsfN = n; sPsfM = m;
                sPsfUsed.Add(p); sPsfUsed.Add(n); sPsfUsed.Add(m);
                sPsfBase = new int[kPsfSlots.Length];
                for (int i = 0; i < kPsfSlots.Length; i++) sPsfBase[i] = c[kPsfSlots[i]];
                sPsfDone = false; sPsfError = null;
                Dictionary<string, object> r = Util.Obj();
                r["actor"] = p.FullName; r["date"] = n.FullName; r["old_partner"] = m.FullName; r["age"] = age.ToString();
                r["bare_situation"] = sPsfCreated;
                r["date_partner_is_old"] = n.Partner == m;
                return r;
            }
            throw new McpException("promsteal_force: no three unpartnered NPCs of one age (teen, young adult or adult) in three households with the first one instantiated");
        }

        static object PsfTrigger()
        {
            if (sPsfP == null) throw new McpException("promsteal_force: run op setup first");
            Sim actor = sPsfP.CreatedSim;
            if (actor == null) throw new McpException("promsteal_force: actor " + sPsfP.FullName + " is no longer instantiated");
            FieldInfo inst = typeof(PromSituation).GetField("sInstance", kPsfAny);
            MethodInfo exec = typeof(PromSituation).GetMethod("ExecuteEventForActor", kPsfAny);
            Type evType = typeof(PromSituation).GetNestedType("PromEvent", kPsfAny);
            object sit = inst != null ? inst.GetValue(null) : null;
            if (exec == null || evType == null || sit == null) throw new McpException("promsteal_force: PromSituation.ExecuteEventForActor / PromEvent / sInstance not found");
            int seal = (int)Enum.Parse(evType, "SealTheDeal");
            sPsfDone = false; sPsfError = null;
            RunAsync("promsteal_force trigger", delegate
            {
                try { ((PsfExecFn)Delegate.CreateDelegate(typeof(PsfExecFn), sit, exec))(seal, actor); }  // bind-ok: concrete; hooked, so Invoke would throw
                catch (Exception e) { sPsfError = (e.InnerException ?? e).GetType().Name + ": " + (e.InnerException ?? e).Message; }
                sPsfDone = true;
            });
            Dictionary<string, object> r = Util.Obj();
            r["started"] = true; r["actor"] = sPsfP.FullName;
            return r;
        }

        static object PsfRead()
        {
            if (sPsfP == null) throw new McpException("promsteal_force: run op setup first");
            int[] c = PsfCounters();
            bool? on = ModOn("promsteal");
            Dictionary<string, object> r = Util.Obj();
            r["done"] = sPsfDone;
            if (sPsfError != null) r["error"] = sPsfError;
            bool accepted = sPsfP.Partner == sPsfN;
            Relationship nm = Relationship.Get(sPsfN, sPsfM, false);
            LongTermRelationship ltr = nm != null ? nm.LTR : null;
            bool commit = ltr != null && ltr.HasInteractionBit(LongTermRelationship.InteractionBits.MakeCommitment);
            bool breakUp = ltr != null && ltr.HasInteractionBit(LongTermRelationship.InteractionBits.BreakUp);
            string deltas = "";
            for (int i = 0; i < kPsfSlots.Length; i++)
            {
                int d = c[kPsfSlots[i]] - sPsfBase[i];
                r["delta_" + kPsfNames[i]] = d;
                deltas += (i == 0 ? "" : ", ") + kPsfNames[i] + " " + kPsfSlots[i] + "+" + d;
            }
            string verdict = !sPsfDone || sPsfError != null || !accepted ? "NOBUG" : breakUp && !commit ? "FIXED" : commit && !breakUp ? "BROKEN" : "NOBUG";
            r["line"] = "promsteal force (switch " + (on == true ? "on" : "off") + "): done " + sPsfDone + ", accepted " + accepted
                + ", old partner's partner " + (sPsfM.Partner == null ? "none" : sPsfM.Partner.FullName) + ", old pair LTR " + (ltr != null ? ltr.CurrentLTR.ToString() : "none")
                + ", commitment " + commit + ", break-up " + breakUp + (sPsfError != null ? ", error " + sPsfError : "") + "; counters " + deltas + "; verdict: " + verdict;
            return r;
        }

        static object PsfCleanup()
        {
            Dictionary<string, object> r = Util.Obj();
            FieldInfo inst = typeof(PromSituation).GetField("sInstance", kPsfAny), dates = typeof(PromSituation).GetField("mDates", kPsfAny);
            object sit = inst != null ? inst.GetValue(null) : null;
            if (PsfUnsetBare(sit, inst)) { r["bare_situation_removed"] = true; }
            else if (sit != null && dates != null)
            {
                System.Collections.IDictionary map = dates.GetValue(sit) as System.Collections.IDictionary;
                foreach (SimDescription d in sPsfUsed) if (map != null && map.Contains(d)) map.Remove(d);
                r["dates_removed"] = true;
            }
            sPsfP = sPsfN = sPsfM = null;
            r["ok"] = true;
            return r;
        }

        // the bare situation setup made: unset it (it has no alarms, carpool or listeners to remove)
        static bool PsfUnsetBare(object sit, FieldInfo inst)
        {
            if (!sPsfCreated || sit == null) return false;
            inst.SetValue(null, null);
            sPsfCreated = false;
            return true;
        }
    }
}
