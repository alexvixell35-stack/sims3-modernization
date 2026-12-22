using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;

namespace Ts3Agent
{
    // renoopdialog_force (repro renoopdialog-force, docs/4802): test set-up only.
    //   {op: "setup"}: an instantiated NPC adult with no job (not the active household, not a service Sim) joins EA's Architect
    //     (InteriorDesigner) career by name; EA's CreateRandomJobForCustomer makes two renovations at two other NPCs' homes.
    //     The NPC's queue is cleared; the counters are noted.
    //   {op: "trigger"}: EA's protected Renovation.PushPerformJob for renovation A, then for B (the "Perform Job" buttons; the
    //     fix's hook when on at load). In the same call, before the Sim can run anything, the queued offer dialogs are counted
    //     with the renovation each will show (the instance's own when stored, else the static), then the queue is cleared and
    //     the NPC quits the career (EA's LeaveJob).
    //   {op: "read"}: the line: dialogs queued, whether A's dialog shows A, counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceRenoOpDialog() { Dispatcher.Register("renoopdialog_force", ForceRenoOpDialog); }

        delegate void RofPushFn();

        static SimDescription sRofSim;
        static InteriorDesigner.Renovation sRofA, sRofB;
        static int[] sRofBase;
        static int sRofQueued;
        static bool sRofAShowsA, sRofBShown, sRofRan;
        static readonly int[] kRofSlots = { 42420, 42421, 42422 };
        static readonly string[] kRofNames = { "would", "fixed", "errors" };
        const BindingFlags kRofAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static object ForceRenoOpDialog(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                RofUndo();
                List<Sim> npcs = new List<Sim>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Household == Household.ActiveHousehold || s.IsPet) continue;
                    if (!s.SimDescription.YoungAdultOrAdult || s.Household == null || s.Household.IsServiceNpcHousehold) continue;
                    npcs.Add(s);
                }
                foreach (Sim s in npcs)
                {
                    if (s.SimDescription.Occupation != null) continue;
                    AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.InteriorDesigner, false, true);
                    p.CharacterImportRequest = false;
                    if (!s.AcquireOccupation(p)) continue;
                    sRofSim = s.SimDescription;
                    break;
                }
                InteriorDesigner id = sRofSim == null ? null : sRofSim.Occupation as InteriorDesigner;
                if (id == null) { RofUndo(); throw new McpException("renoopdialog_force setup: no NPC adult could join the Architect career (Ambitions not installed?)"); }
                List<InteriorDesigner.Renovation> made = new List<InteriorDesigner.Renovation>();
                foreach (Sim customer in npcs)
                {
                    if (made.Count >= 2) break;
                    if (customer.SimDescription == sRofSim || customer.LotHome == null) continue;
                    if (!id.CreateRandomJobForCustomer(customer)) continue;
                    foreach (Job j in id.Jobs)
                    {
                        InteriorDesigner.Renovation rn = j as InteriorDesigner.Renovation;
                        if (rn != null && !made.Contains(rn)) made.Add(rn);
                    }
                }
                if (made.Count < 2) { RofUndo(); throw new McpException("renoopdialog_force setup: EA made " + made.Count + " renovations, 2 needed"); }
                sRofA = made[0];
                sRofB = made[1];
                Sim own = sRofSim.CreatedSim;
                if (own == null) { RofUndo(); throw new McpException("renoopdialog_force setup: the architect is not in the world"); }
                own.InteractionQueue.CancelAllInteractions();
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 42422) throw new McpException("renoopdialog_force setup: ts3fixes counters missing or too short");
                sRofBase = new int[kRofSlots.Length];
                for (int i = 0; i < kRofSlots.Length; i++) sRofBase[i] = c[kRofSlots[i]];
                sRofRan = false;
                r["sim"] = sRofSim.FullName;
                r["renovations"] = made.Count;
                return r;
            }
            if (op == "trigger")
            {
                Sim own = sRofSim == null ? null : sRofSim.CreatedSim;
                if (own == null || sRofA == null || sRofB == null) throw new McpException("renoopdialog_force trigger: no setup");
                MethodInfo push = typeof(InteriorDesigner.Renovation).GetMethod("PushPerformJob", kRofAll, null, Type.EmptyTypes, null);
                Type dlg = typeof(InteriorDesigner).GetNestedType("ShowOpportunityDialog", BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo instRen = dlg == null ? null : dlg.GetField("renovation", kRofAll);
                FieldInfo single = dlg == null ? null : dlg.GetField("Singleton", kRofAll);
                FieldInfo defRen = single == null ? null : single.FieldType.GetField("Renovation", kRofAll);
                if (push == null || instRen == null || defRen == null) throw new McpException("renoopdialog_force trigger: EA members not found");
                try
                {
                    // bind-ok: EA's concrete Renovation.PushPerformJob (hooked: Invoke threw TargetException in the 12-22 load)
                    ((RofPushFn)Delegate.CreateDelegate(typeof(RofPushFn), sRofA, push))();
                    // bind-ok: EA's concrete Renovation.PushPerformJob (hooked: Invoke threw TargetException in the 12-22 load)
                    ((RofPushFn)Delegate.CreateDelegate(typeof(RofPushFn), sRofB, push))();
                    object stat = defRen.GetValue(single.GetValue(null));
                    sRofQueued = 0;
                    sRofAShowsA = sRofBShown = false;
                    bool first = true;
                    foreach (InteractionInstance q in own.InteractionQueue.InteractionList)
                    {
                        if (q == null || q.GetType() != dlg) continue;
                        sRofQueued++;
                        object shown = ModOn("renoopdialog") == true && instRen.GetValue(q) != null ? instRen.GetValue(q) : stat;
                        if (first && ReferenceEquals(shown, sRofA)) sRofAShowsA = true;
                        if (ReferenceEquals(shown, sRofB)) sRofBShown = true;
                        first = false;
                    }
                }
                finally
                {
                    own.InteractionQueue.CancelAllInteractions();
                    RofUndo();
                }
                sRofRan = true;
                r["queued"] = sRofQueued;
                r["aShowsA"] = sRofAShowsA;
                return r;
            }
            if (op != "read") throw new McpException("renoopdialog_force: op must be setup, trigger or read");
            if (!sRofRan || sRofBase == null) throw new McpException("renoopdialog_force read: no trigger since setup");
            bool? on = ModOn("renoopdialog");
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            for (int i = 0; i < kRofSlots.Length; i++)
            {
                int d = cc[kRofSlots[i]] - sRofBase[i];
                r[kRofNames[i]] = d;
                deltas += ", " + kRofNames[i] + " +" + d;
            }
            bool good = sRofQueued == 2 && sRofAShowsA && sRofBShown;
            string verdict = !good ? "BROKEN" : on == true ? "FIXED" : "NOBUG";
            r["line"] = "renoopdialog force (switch " + (on == true ? "on" : "off") + "): two Perform Job pushes queued " + sRofQueued + " dialogs, A's shows A " + sRofAShowsA
                + ", B shown " + sRofBShown + deltas + "; verdict: " + verdict;
            return r;
        }

        // Undo of setup: the NPC quits the Architect career (EA's LeaveJob shuts its renovations down).
        static void RofUndo()
        {
            if (sRofSim != null && sRofSim.Occupation != null)
            {
                try { sRofSim.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit); } catch (Exception) { }
            }
            sRofSim = null;
            sRofA = sRofB = null;
        }
    }
}
