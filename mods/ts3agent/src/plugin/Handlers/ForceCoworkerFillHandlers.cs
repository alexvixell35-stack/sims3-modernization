using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // coworkerfill_force (repro coworkerfill-force, docs/4803): test set-up only.
    //   {op: "setup"}: two instantiated NPC adults with no job (not the active household, not a service Sim) join EA's Law
    //     Enforcement career at the nearest police station and are made each other's partner (LawEnforcement.mPartner), so EA's
    //     ShouldConsiderAsCoworker rejects each as a coworker of the other: the set Career.AddCoworker's other-locations stage
    //     builds with partnered officers. The counters are noted.
    //   {op: "trigger"}: switch on: EA's protected Occupation.ChooseCoworkerFromSet on officer A's career with the set {B} (the
    //     fix's hook); switch off: EA's loop would never end on that set, so the fix's off-path test runs instead
    //     (Ts3Fixes.Fixes.CwfProbe, the would counter), not EA's loop. Then the partners are cleared and both quit.
    //   {op: "read"}: the line: whether EA's loop could end, counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceCoworkerFill() { Dispatcher.Register("coworkerfill_force", ForceCoworkerFill); }

        delegate bool CffChooseFn(Dictionary<SimDescription, bool> candidateCoworkers);
        delegate bool CffProbeFn(Occupation occ, ICollection<SimDescription> set);

        static SimDescription sCffA, sCffB;
        static int[] sCffBase;
        static bool sCffRan, sCffSpin, sCffReturned;
        static readonly int[] kCffSlots = { 42430, 42431, 42432 };
        static readonly string[] kCffNames = { "would", "fixed", "errors" };
        const BindingFlags kCffAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static object ForceCoworkerFill(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            FieldInfo partner = typeof(LawEnforcement).GetField("mPartner", kCffAll);
            if (partner == null) throw new McpException("coworkerfill_force: LawEnforcement.mPartner not found");
            if (op == "setup")
            {
                CffUndo(partner);
                List<SimDescription> got = new List<SimDescription>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (got.Count >= 2) break;
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Household == Household.ActiveHousehold || s.IsPet) continue;
                    if (!s.SimDescription.YoungAdultOrAdult || s.Household == null || s.Household.IsServiceNpcHousehold || s.SimDescription.Occupation != null) continue;
                    CareerLocation loc = Career.FindClosestCareerLocation(s, OccupationNames.LawEnforcement);
                    if (loc == null) throw new McpException("coworkerfill_force setup: no police station in this world");
                    AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                    p.CharacterImportRequest = false;
                    if (s.AcquireOccupation(p) && s.SimDescription.Occupation is LawEnforcement) got.Add(s.SimDescription);
                }
                if (got.Count < 2) { sCffA = got.Count > 0 ? got[0] : null; CffUndo(partner); throw new McpException("coworkerfill_force setup: two NPC officers needed, got " + got.Count); }
                sCffA = got[0];
                sCffB = got[1];
                partner.SetValue(sCffA.Occupation, sCffB);
                partner.SetValue(sCffB.Occupation, sCffA);
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 42433) throw new McpException("coworkerfill_force setup: ts3fixes counters missing or too short");
                sCffBase = new int[kCffSlots.Length];
                for (int i = 0; i < kCffSlots.Length; i++) sCffBase[i] = c[kCffSlots[i]];
                sCffRan = false;
                r["a"] = sCffA.FullName;
                r["b"] = sCffB.FullName;
                return r;
            }
            if (op == "trigger")
            {
                if (sCffA == null || sCffB == null) throw new McpException("coworkerfill_force trigger: no setup");
                Occupation occ = sCffA.Occupation;
                Dictionary<SimDescription, bool> set = new Dictionary<SimDescription, bool>();
                set[sCffB] = true;
                try
                {
                    if (ModOn("coworkerfill") == true)
                    {
                        MethodInfo choose = typeof(Occupation).GetMethod("ChooseCoworkerFromSet", kCffAll, null, new Type[] { typeof(Dictionary<SimDescription, bool>) }, null);
                        if (choose == null) throw new McpException("coworkerfill_force trigger: ChooseCoworkerFromSet not found");
                        // bind-ok: EA's concrete Occupation.ChooseCoworkerFromSet (hooked: Invoke threw TargetException in the 12-22 load)
                        ((CffChooseFn)Delegate.CreateDelegate(typeof(CffChooseFn), occ, choose))(set);  // bind-ok: see above
                        sCffReturned = true;
                        sCffSpin = false;
                    }
                    else
                    {
                        Type fx = null;
                        foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { fx = asm.GetType("Ts3Fixes.Fixes"); if (fx != null) break; }
                        MethodInfo probe = fx == null ? null : fx.GetMethod("CwfProbe", kCffAll);
                        if (probe == null) throw new McpException("coworkerfill_force trigger: Ts3Fixes.Fixes.CwfProbe not found");
                        // bind-ok: our own static probe, bound like the EA call above
                        sCffSpin = ((CffProbeFn)Delegate.CreateDelegate(typeof(CffProbeFn), probe))(occ, set.Keys);  // bind-ok: our own static probe
                        sCffReturned = false;
                    }
                }
                finally { CffUndo(partner); }
                sCffRan = true;
                r["spin"] = sCffSpin;
                r["returned"] = sCffReturned;
                return r;
            }
            if (op != "read") throw new McpException("coworkerfill_force: op must be setup, trigger or read");
            if (!sCffRan || sCffBase == null) throw new McpException("coworkerfill_force read: no trigger since setup");
            bool? on = ModOn("coworkerfill");
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            int[] d = new int[kCffSlots.Length];
            for (int i = 0; i < kCffSlots.Length; i++)
            {
                d[i] = cc[kCffSlots[i]] - sCffBase[i];
                r[kCffNames[i]] = d[i];
                deltas += ", " + kCffNames[i] + " +" + d[i];
            }
            string verdict = sCffSpin ? "BROKEN" : on == true && sCffReturned && d[1] > 0 ? "FIXED" : "NOBUG";
            r["line"] = "coworkerfill force (switch " + (on == true ? "on" : "off") + "): set of one partnered officer, EA loop endless " + sCffSpin + ", pick returned " + sCffReturned
                + deltas + "; verdict: " + verdict;
            return r;
        }

        // Undo of setup: partners cleared, both officers quit (EA's LeaveJob).
        static void CffUndo(FieldInfo partner)
        {
            foreach (SimDescription sd in new SimDescription[] { sCffA, sCffB })
            {
                if (sd == null || sd.Occupation == null) continue;
                try { if (sd.Occupation is LawEnforcement) partner.SetValue(sd.Occupation, null); } catch (Exception) { }
                try { sd.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit); } catch (Exception) { }
            }
            sCffA = sCffB = null;
        }
    }
}
