using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // deadpartnerid_force (repro deadpartnerid-force, docs/2545). Test set-up only, with EA's own methods:
    //   setup {scope: "npc"|"hh", kind: "married"|"engaged"}: two Sims with no partner (npc: two NPCs of other households; hh: an active-household
    //     survivor and an NPC) are made a steady pair (SetPartner + ForceChangeState(Partner), so the MakeCommitment bit is
    //     set as by EA's Go Steady), then engaged (Propose) and, for "married", wed (Marry): the bits a real couple has, since a
    //     wedding removes none of the earlier ones. Fails the job when no such pair can be made.
    //   trigger: EA's Urnstone.FinalizeSimDeathRelationships on the NPC "dead" Sim (the death's relationship step; nobody dies).
    //   load: the load step (deadpartneridload) for the couple an unfinished death left; answers with its own verdict line.
    //   read: the pair's LTR state; BROKEN = still a couple (Fiancee after a wedding, Partner after an engagement), FIXED = Ex
    //     Spouse or Ex and no romance. Counter deltas since setup.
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
                LongTermRelationship made = Relationship.Get(sDpfSurvivor, sDpfDead, false).LTR;
                sDpfMarried = a.Str("kind", "married") == "married";
                made.AddInteractionBit(LongTermRelationship.InteractionBits.Propose);
                if (sDpfMarried) made.AddInteractionBit(LongTermRelationship.InteractionBits.Marry);
                if (made.CurrentLTR != (sDpfMarried ? LongTermRelationshipTypes.Spouse : LongTermRelationshipTypes.Fiancee) || sDpfSurvivor.Partner != sDpfDead)
                    throw new McpException("deadpartnerid_force setup: the pair is " + made.CurrentLTR + ", not " + (sDpfMarried ? "married" : "engaged"));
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
            if (op == "load")
            {
                // what the load step does with a couple EA's death step left (deadpartnerid was off at the trigger): the Sim counts as
                // dead for the length of the call only
                Type f = null;
                foreach (Assembly x in AppDomain.CurrentDomain.GetAssemblies()) if (f == null) f = x.GetType("Ts3Fixes.Fixes");
                MethodInfo m = f == null ? null : f.GetMethod("DpiPairsOf");
                FieldInfo style = typeof(SimDescription).GetField("mDeathStyle", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (m == null || style == null) throw new McpException("deadpartnerid_force load: Fixes.DpiPairsOf or SimDescription.mDeathStyle not found");
                bool load = ModOn("deadpartneridload") == true;
                object was = style.GetValue(sDpfDead);
                int found;
                try { style.SetValue(sDpfDead, SimDescription.DeathType.OldAge); found = (int)m.Invoke(null, new object[] { sDpfDead, load }); }
                finally { style.SetValue(sDpfDead, was); }
                Relationship q = Relationship.Get(sDpfSurvivor, sDpfDead, false);
                r["line"] = "deadpartneridload force (switch " + (load ? "on" : "off") + "): couples left by the death " + found + ", now " + q.LTR.CurrentLTR + ", romantic " + q.AreRomantic()
                    + "; verdict: " + (found == 0 ? "NOBUG" : q.AreRomantic() ? "BROKEN" : "FIXED");
                return r;
            }
            if (op != "read") throw new McpException("deadpartnerid_force op: setup | trigger | read | load");
            Relationship rr = Relationship.Get(sDpfSurvivor, sDpfDead, false);
            if (rr == null || rr.LTR == null) throw new McpException("deadpartnerid_force read: the pair's relationship is gone");
            LongTermRelationship ltr = rr.LTR;
            bool couple = rr.AreRomantic() || ltr.CurrentLTR == LongTermRelationshipTypes.Partner || ltr.CurrentLTR == LongTermRelationshipTypes.Fiancee;
            bool cleared = sDpfSurvivor.Partner == null && sDpfDead.Partner == null && ltr.HasInteractionBit(sDpfMarried ? LongTermRelationship.InteractionBits.Divorce : LongTermRelationship.InteractionBits.BreakUp);
            string verdict = !cleared ? "NOBUG" : couple ? "BROKEN" : "FIXED";
            int[] c = DpfCounters();
            string deltas = "";
            for (int i = 0; i < sDpfSlots.Length; i++)
            {
                int dv = c[sDpfSlots[i]] - sDpfBase[sDpfSlots[i]];
                r[sDpfNames[i]] = dv;
                deltas += (i > 0 ? ", " : "") + sDpfNames[i] + " " + sDpfSlots[i] + "+" + dv;
            }
            bool on = ModOn("deadpartnerid") == true;
            r["line"] = "deadpartnerid force (switch " + (on ? "on" : "off") + "): survivor " + (IsHhName(sDpfSurvivor) ? "household" : "NPC") + ", " + (sDpfMarried ? "married" : "engaged") + ", partners cleared " + cleared
                + ", ltr " + ltr.CurrentLTR + ", romantic " + rr.AreRomantic() + "; counters " + deltas + "; verdict: " + verdict;
            return r;
        }
        static bool sDpfMarried;
        static SimDescription sDpfLastDead;
        static bool IsHhName(SimDescription d) { return d.Household != null && d.Household == Household.ActiveHousehold; }
    }
}
