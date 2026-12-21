using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // celebgatepet_force {op: setup|trigger|read} (repro celebgatepet-force, docs/2562). Test set-up only.
    // setup: a lot with an IElectronicGate and a resident household (Late Night's gated homes); a grown pet of that household
    //   at home (one from EA's adoption pool joins the household when it has none); the active Sim as visitor (not a member,
    //   no job at the lot); every human member's Liking toward the visitor at or below the gate's MinVisitRelationship, the
    //   pet's above it. trigger: Lot.CanVisitCelebrityLot(visitor), EA's test (hooked by celebgatepet when on at load).
    // read: line "celebgatepet force (switch off|on): ...; verdict: BROKEN (pass, only the pet vouched) | FIXED (refused)".
    public static partial class Handlers
    {
        static void RegisterForceCelebGatePet() { Dispatcher.Register("celebgatepet_force", ForceCelebGatePet); }

        static Lot sCgfLot;
        static Sim sCgfPet, sCgfVisitor;
        static int[] sCgfC0;
        static string sCgfAnswer;

        static int[] CgfCounters() { return AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]; }

        static object ForceCelebGatePet(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            if (op == "setup") return CgfSetup();
            if (sCgfLot == null) throw new McpException("celebgatepet_force: run op setup first");
            if (op == "trigger")
            {
                if (!sCgfPet.IsAtHome) throw new McpException(sCgfPet.FullName + " is not at home on " + sCgfLot.Name + ": the pet cannot vouch, no case");
                sCgfAnswer = sCgfLot.CanVisitCelebrityLot(sCgfVisitor) ? "pass" : "refused";
                return "CanVisitCelebrityLot(" + sCgfVisitor.FullName + ") at " + sCgfLot.Name + ": " + sCgfAnswer;
            }
            if (op != "read") throw new McpException("op: setup, trigger or read");
            if (sCgfAnswer == null) throw new McpException("celebgatepet_force: run op trigger first");
            int[] c = CgfCounters();
            bool on = ModOn("celebgatepet") == true;
            string verdict = sCgfAnswer == "pass" ? "BROKEN" : "FIXED";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "celebgatepet force (switch " + (on ? "on" : "off") + "): lot " + sCgfLot.Name + ", pet " + sCgfPet.FullName
                + " at home " + sCgfPet.IsAtHome + ", visitor " + sCgfVisitor.FullName + ", CanVisitCelebrityLot " + sCgfAnswer
                + "; verdict: " + verdict;
            r["would"] = CgfDelta(c, 14380); r["fixed"] = CgfDelta(c, 13520); r["errors"] = CgfDelta(c, 13521);
            return r;
        }

        static int CgfDelta(int[] c, int i) { return c == null || sCgfC0 == null || c.Length <= i ? -1 : c[i] - sCgfC0[i]; }

        static object CgfSetup()
        {
            sCgfLot = null; sCgfAnswer = null;
            Sim visitor = Util.ActiveSim();
            if (visitor == null) throw new McpException("no active Sim to be the visitor");
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.Household == null || l.Household.LotHome != l || l.Household == visitor.Household) continue;
                IElectronicGate[] g = l.GetObjects<IElectronicGate>();
                if (g == null || g.Length == 0) continue;
                if (visitor.Occupation != null && visitor.Occupation.HasJobAtLot(l)) continue;
                lot = l; break;
            }
            if (lot == null) throw new McpException("no lot with an electronic gate and a resident household (Late Night gated home) the active Sim does not work at");
            Household h = lot.Household;
            Sim pet = null;
            foreach (Sim m in h.AllActors)
                if (m != null && !m.IsHuman && m.SimDescription != null && !m.SimDescription.ChildOrBelow) { pet = m; break; }
            if (pet == null)
            {
                SimDescription pd = null;
                foreach (PetPoolType t in new PetPoolType[] { PetPoolType.AdoptDog, PetPoolType.AdoptCat })
                {
                    List<SimDescription> pool = PetPoolManager.GetPetsByType(t);
                    if (pool != null)
                        foreach (SimDescription d in pool)
                            if (d != null && !d.ChildOrBelow && h.CanAddSpeciesToHousehold(d.Species) && PetPoolManager.RemovePet(t, d, true)) { pd = d; break; }
                    if (pd != null) break;
                }
                if (pd == null) throw new McpException(h.Name + " has no grown pet and no grown adoptable pet fits the household");
                h.Add(pd);
                pet = pd.Instantiate(lot.GetCenterPosition());
                if (pet == null) throw new McpException(pd.FullName + " could not be instantiated on " + lot.Name);
            }
            if (!pet.IsAtHome) pet.SetPosition(lot.GetCenterPosition()); // the lot of a moved Sim updates a moment later: trigger checks it
            float min = lot.GetObjects<IElectronicGate>()[0].MinVisitRelationship;
            foreach (Sim m in h.AllActors)
            {
                if (m == null || !m.IsHuman) continue;
                Relationship hr = m.GetRelationship(visitor.SimDescription, false);
                if (hr != null && hr.LTR.Liking > min) hr.LTR.SetLiking(min - 1f);
            }
            Relationship pr = pet.GetRelationship(visitor.SimDescription, true);
            if (pr == null) throw new McpException("no relationship between " + pet.FullName + " and " + visitor.FullName);
            pr.LTR.SetLiking(Math.Min(100f, min + 20f));
            sCgfLot = lot; sCgfPet = pet; sCgfVisitor = visitor;
            int[] c = CgfCounters();
            sCgfC0 = c == null ? null : (int[])c.Clone();
            return "lot " + lot.Name + " (" + h.Name + "), pet " + pet.FullName + " liking " + pr.LTR.Liking + " > min " + min
                + ", humans at or below min, visitor " + visitor.FullName;
        }
    }
}
