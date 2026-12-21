using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // deadpartnerid_force (repro deadpartnerid-force, docs/2545). Test set-up only, with EA's own methods:
    //   setup {scope: "npc"|"hh"}: two Sims with no partner (npc: two NPCs of other households; hh: an active-household
    //     survivor and an NPC) are made a steady pair (SetPartner + ForceChangeState(Partner), so the MakeCommitment bit is
    //     set as by EA's Go Steady). Fails the job when no such pair can be made.
    //   trigger: EA's Urnstone.FinalizeSimDeathRelationships on the NPC "dead" Sim (the death's relationship step; nobody dies).
    //   read: the pair's LTR state; BROKEN = still Partner (EA cleared the partner but never recomputed the LTR), FIXED = the
    //     state moved off Partner and the survivor has no partner. Counter deltas since setup.
    public static partial class Handlers
    {
        static void RegisterForceDeadPartnerId() { Dispatcher.Register("deadpartnerid_force", ForceDeadPartnerId); }

        static SimDescription sDpfDead, sDpfSurvivor;
        static int[] sDpfBase;
        static readonly int[] sDpfSlots = { 14190, 13443, 13444, 13447, 13448 };
        static readonly string[] sDpfNames = { "would", "fixed", "fixed_hh", "hh_left", "errors" };

        static int[] DpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14190) throw new McpException("ts3fixes counters not found (ts3fixes not loaded, or built without the deadpartnerid slots)");
            return c;
        }

        static bool DpfFree(SimDescription d, bool teen)
        {
            return d != null && d.IsHuman && d.Partner == null && d.CreatedSim != null && !d.IsGhost && d.DeathStyle == SimDescription.DeathType.None
                && (teen ? d.Teen : d.YoungAdultOrAbove);
        }

        static bool DpfNpc(SimDescription d)
        {
            Household h = d.Household;
            return h != null && h != Household.ActiveHousehold && !h.IsServiceNpcHousehold && !h.IsSpecialHousehold && !d.CreatedSim.IsSelectable;
        }

        static object ForceDeadPartnerId(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                bool hh = a.Str("scope", "npc") == "hh";
                List<SimDescription> survivors = new List<SimDescription>(), npcs = new List<SimDescription>();
                foreach (Household h in Household.sHouseholdList)
                    foreach (SimDescription d in h.AllSimDescriptions)
                    {
                        if (!DpfFree(d, false) && !DpfFree(d, true)) continue;
                        if (DpfNpc(d)) npcs.Add(d);
                        if (hh ? h == Household.ActiveHousehold : DpfNpc(d)) survivors.Add(d);
                    }
                sDpfDead = sDpfSurvivor = null;
                int tries = 0;
                foreach (SimDescription s in survivors)
                {
                    foreach (SimDescription d in npcs)
                    {
                        if (d == s || d.Household == s.Household || d.Teen != s.Teen || d == sDpfLastDead) continue;
                        if (++tries > 40) break;
                        Relationship rel = Relationship.Get(s, d, true);
                        if (rel == null || rel.LTR == null) continue;
                        s.SetPartner(d);
                        rel.LTR.ForceChangeState(LongTermRelationshipTypes.Partner);
                        if (rel.LTR.CurrentLTR == LongTermRelationshipTypes.Partner && rel.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.MakeCommitment)
                            && s.Partner == d && d.Partner == s)
                        { sDpfSurvivor = s; sDpfDead = d; break; }
                        s.ClearPartner();  // EA refused the state for this pair (kin, age); try the next one
                    }
                    if (sDpfSurvivor != null || tries > 40) break;
                }
                if (sDpfSurvivor == null)
                    throw new McpException("deadpartnerid_force setup: no " + (hh ? "active-household" : "NPC") + " survivor + NPC pair could be made a steady pair (" + survivors.Count + " survivors, " + npcs.Count + " NPCs, " + tries + " tried)");
                sDpfBase = (int[])DpfCounters().Clone();
                r["survivor"] = sDpfSurvivor.FullName; r["dead"] = sDpfDead.FullName; r["scope"] = hh ? "hh" : "npc";
                r["ltr"] = Relationship.Get(sDpfSurvivor, sDpfDead, false).LTR.CurrentLTR.ToString();
                return r;
            }
            if (sDpfSurvivor == null || sDpfBase == null) throw new McpException("deadpartnerid_force: run op setup first");
            if (op == "trigger")
            {
                Urnstone.FinalizeSimDeathRelationships(sDpfDead, 0f);  // EA's death relationship step (hooked by deadpartnerid)
                sDpfLastDead = sDpfDead;
                r["survivor_partner"] = sDpfSurvivor.Partner != null ? sDpfSurvivor.Partner.FullName : "none";
                r["dead_partner"] = sDpfDead.Partner != null ? sDpfDead.Partner.FullName : "none";
                return r;
            }
            if (op != "read") throw new McpException("deadpartnerid_force op: setup | trigger | read");
            Relationship rr = Relationship.Get(sDpfSurvivor, sDpfDead, false);
            if (rr == null || rr.LTR == null) throw new McpException("deadpartnerid_force read: the pair's relationship is gone");
            LongTermRelationship ltr = rr.LTR;
            bool steady = ltr.CurrentLTR == LongTermRelationshipTypes.Partner;
            bool cleared = sDpfSurvivor.Partner == null && sDpfDead.Partner == null && !ltr.HasInteractionBit(LongTermRelationship.InteractionBits.MakeCommitment)
                && ltr.HasInteractionBit(LongTermRelationship.InteractionBits.BreakUp);
            string verdict = !cleared ? "NOBUG" : steady ? "BROKEN" : "FIXED";
            int[] c = DpfCounters();
            string deltas = "";
            for (int i = 0; i < sDpfSlots.Length; i++)
            {
                int dv = c[sDpfSlots[i]] - sDpfBase[sDpfSlots[i]];
                r[sDpfNames[i]] = dv;
                deltas += (i > 0 ? ", " : "") + sDpfNames[i] + " " + sDpfSlots[i] + "+" + dv;
            }
            bool on = ModOn("deadpartnerid") == true;
            r["line"] = "deadpartnerid force (switch " + (on ? "on" : "off") + "): survivor " + (IsHhName(sDpfSurvivor) ? "household" : "NPC") + ", partners cleared " + cleared
                + ", ltr " + ltr.CurrentLTR + ", romantic " + rr.AreRomantic() + "; counters " + deltas + "; verdict: " + verdict;
            return r;
        }
        static SimDescription sDpfLastDead;
        static bool IsHhName(SimDescription d) { return d.Household != null && d.Household == Household.ActiveHousehold; }
    }
}
