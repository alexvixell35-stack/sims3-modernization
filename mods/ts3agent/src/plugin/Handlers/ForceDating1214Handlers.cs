using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Situations;
using Sims3.UI;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros of docs/2050 (DatingFix.cs). Each step: {op: "setup"} makes the case, {op: "trigger"} runs EA's method
    // (the hooked one), {op: "read"} returns "line" = "<sw> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" plus the
    // counter deltas of the trigger, {op: "undo"} puts back what setup changed. Setup throws when no Sim fits.
    // datenpcask_force: an NPC asks a household Sim on a date: EA's StartGroupingSituation(npc, household Sim, true).
    //   BROKEN = the NPC leads (EA never scores such a date), FIXED = the household Sim leads.
    // groupmotiveraise_force: an NPC joins an NPC's group with Fun and Social at 90 (EA's StartGroupingSituation, not a date).
    //   BROKEN = Fun dropped to EA's kMax(Date)MotiveValue, FIXED = Fun kept.
    // nemesispartner_force: two NPCs made Partner at liking -100, EA's SocialTest.TestDeclareNemesis.
    //   BROKEN = offered (true), FIXED = hidden (false).
    // ceremonylisten_force: a WeddingCeremony as a load leaves it (both [Persistable(false)] listeners null), EA's PostLoad.
    //   BROKEN = still no ring-Sim-died listener, FIXED = re-added.
    public static partial class Handlers
    {
        static void RegisterForceDating1214()
        {
            Dispatcher.Register("datenpcask_force", ForceDateNpcAsk);
            Dispatcher.Register("groupmotiveraise_force", ForceGroupMotiveRaise);
            Dispatcher.Register("nemesispartner_force", ForceNemesisPartner);
            Dispatcher.Register("ceremonylisten_force", ForceCeremonyListen);
        }

        static int[] DfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 23468) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static bool DfAdultFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAbove
                && !s.SimDescription.IsGhost && s.Household != null && s.GetSituationOfType<GroupingSituation>() == null;
        }

        static List<Sim> DfNpcs()
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (DfAdultFree(s) && !s.IsSelectable && s.Household != Household.ActiveHousehold) l.Add(s);
            return l;
        }

        static string DfVerdict(int err, int would, int fixedN, bool brokenSeen, bool fixedSeen)
        {
            if (err > 0) return "NOBUG";
            if (brokenSeen && would > 0 && fixedN == 0) return "BROKEN";
            if (fixedSeen && fixedN > 0 && would == 0) return "FIXED";
            return "NOBUG";
        }

        static string DfArm(string sw) { bool? on = ModOn(sw); return on == true ? "on" : "off"; }

        // counter deltas: would, fixed (npc + hh when hh > 0), errors
        static void DfDelta(Dictionary<string, object> r, int[] b, int[] c, int would, int npc, int hh, int err, out int w, out int f, out int e)
        {
            w = c[would] - b[would]; f = c[npc] - b[npc] + (hh > 0 ? c[hh] - b[hh] : 0); e = c[err] - b[err];
            r["would_" + would] = w; r["fixed_" + npc + (hh > 0 ? "_" + hh : "")] = f; r["errors_" + err] = e;
        }

        static void DfExitGroup(Sim s)
        {
            GroupingSituation gs = s == null ? null : s.GetSituationOfType<GroupingSituation>();
            if (gs != null) gs.Exit();
        }

        // ---- datenpcask ----
        static Sim sDnaNpc, sDnaHh;
        static int[] sDnaBase, sDnaAfter;
        static Sim sDnaLeader;

        static object ForceDateNpcAsk(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sDnaNpc = null; sDnaHh = null; sDnaAfter = null; sDnaLeader = null;
                Household hh = Household.ActiveHousehold;
                if (hh == null) throw new McpException("datenpcask_force: no active household");
                foreach (Sim h in hh.Sims)
                {
                    if (!DfAdultFree(h) || !h.IsSelectable || GroupingSituation.DoesGroupingSituationExistForFamily(h)) continue;
                    foreach (Sim n in DfNpcs())
                        if (GroupingSituation.CanStartGroupingSituation(n, h) && GroupingSituation.CanStartGroupingSituation(h, n)) { sDnaNpc = n; sDnaHh = h; break; }
                    if (sDnaNpc != null) break;
                }
                if (sDnaNpc == null) throw new McpException("datenpcask_force: no adult household Sim + adult NPC pair, both out of any group, that EA lets start a group both ways");
                Dictionary<string, object> r = Util.Obj();
                r["npc"] = sDnaNpc.FullName; r["household"] = sDnaHh.FullName;
                return r;
            }
            if (op == "undo") { DfExitGroup(sDnaHh); DfExitGroup(sDnaNpc); return Util.Obj(); }
            if (sDnaNpc == null) throw new McpException("datenpcask_force: run op setup first");
            if (op == "trigger")
            {
                sDnaBase = DfCounters();
                GroupingSituation gs = GroupingSituation.StartGroupingSituation(sDnaNpc, sDnaHh, true); // the NPC asks: initiator = NPC
                sDnaAfter = DfCounters();
                sDnaLeader = gs == null ? null : gs.Leader;
                DfExitGroup(sDnaHh); DfExitGroup(sDnaNpc); // EA's CleanUp reason scores nothing
                Dictionary<string, object> t = Util.Obj();
                t["started"] = gs != null;
                return t;
            }
            if (op != "read") throw new McpException("datenpcask_force: op setup|trigger|read|undo");
            if (sDnaAfter == null) throw new McpException("datenpcask_force: run op trigger before read");
            Dictionary<string, object> res = Util.Obj();
            int w, f, e;
            DfDelta(res, sDnaBase, sDnaAfter, 23440, 23441, 23442, 23443, out w, out f, out e);
            string lead = sDnaLeader == null ? "none" : sDnaLeader == sDnaNpc ? "the NPC" : sDnaLeader == sDnaHh ? "the household Sim" : "other";
            res["line"] = "datenpcask force (switch " + DfArm("datenpcask") + "): NPC " + sDnaNpc.FullName + " asks " + sDnaHh.FullName + " on a date, leader " + lead
                + "; led by the NPC kept " + w + ", swapped " + f + ", errors " + e + "; verdict: "
                + DfVerdict(e, w, f, sDnaLeader == sDnaNpc, sDnaLeader == sDnaHh);
            return res;
        }

        // ---- groupmotiveraise ----
        static Sim sGmrLead, sGmrJoin;
        static int[] sGmrBase, sGmrAfter;
        static float sGmrFunBefore = -1000f, sGmrFunAfter = -1000f, sGmrFunOrig, sGmrSocOrig;

        static object ForceGroupMotiveRaise(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sGmrLead = null; sGmrJoin = null; sGmrAfter = null;
                List<Sim> npcs = DfNpcs();
                foreach (Sim l in npcs)
                {
                    foreach (Sim j in npcs)
                        if (j != l && j.Motives != null && j.Motives.GetMotive(CommodityKind.Fun) != null && GroupingSituation.CanStartGroupingSituation(l, j)) { sGmrLead = l; sGmrJoin = j; break; }
                    if (sGmrLead != null) break;
                }
                if (sGmrLead == null) throw new McpException("groupmotiveraise_force: no two adult NPCs out of any group that EA lets start a group");
                sGmrFunOrig = sGmrJoin.Motives.GetValue(CommodityKind.Fun);
                sGmrSocOrig = sGmrJoin.Motives.GetValue(CommodityKind.Social);
                Dictionary<string, object> r = Util.Obj();
                r["leader"] = sGmrLead.FullName; r["joiner"] = sGmrJoin.FullName;
                return r;
            }
            if (op == "undo")
            {
                DfExitGroup(sGmrJoin); DfExitGroup(sGmrLead);
                if (sGmrJoin != null && sGmrJoin.Motives != null) { sGmrJoin.Motives.SetValue(CommodityKind.Fun, sGmrFunOrig); sGmrJoin.Motives.SetValue(CommodityKind.Social, sGmrSocOrig); }
                return Util.Obj();
            }
            if (sGmrLead == null) throw new McpException("groupmotiveraise_force: run op setup first");
            if (op == "trigger")
            {
                sGmrJoin.Motives.SetValue(CommodityKind.Fun, 90f);
                sGmrJoin.Motives.SetValue(CommodityKind.Social, 90f);
                sGmrFunBefore = sGmrJoin.Motives.GetValue(CommodityKind.Fun);
                sGmrBase = DfCounters();
                GroupingSituation gs = GroupingSituation.StartGroupingSituation(sGmrLead, sGmrJoin, false);
                sGmrAfter = DfCounters();
                sGmrFunAfter = sGmrJoin.Motives.GetValue(CommodityKind.Fun);
                DfExitGroup(sGmrJoin); DfExitGroup(sGmrLead);
                Dictionary<string, object> t = Util.Obj();
                t["started"] = gs != null;
                return t;
            }
            if (op != "read") throw new McpException("groupmotiveraise_force: op setup|trigger|read|undo");
            if (sGmrAfter == null) throw new McpException("groupmotiveraise_force: run op trigger before read");
            Dictionary<string, object> res = Util.Obj();
            int w, f, e;
            DfDelta(res, sGmrBase, sGmrAfter, 23452, 23453, 23454, 23455, out w, out f, out e);
            bool dropped = sGmrFunAfter < sGmrFunBefore - 5f, kept = sGmrFunAfter >= sGmrFunBefore - 5f;
            res["line"] = "groupmotiveraise force (switch " + DfArm("groupmotiveraise") + "): " + sGmrJoin.FullName + " joins " + sGmrLead.FullName + "'s group, Fun "
                + Math.Round(sGmrFunBefore) + " -> " + Math.Round(sGmrFunAfter) + "; lowered kept " + w + ", put back " + f + ", errors " + e + "; verdict: "
                + DfVerdict(e, w, f, dropped, kept);
            return res;
        }

        // ---- nemesispartner ----
        static Sim sNpA, sNpB;
        static Relationship sNpRel;
        static bool sNpMade;
        static LongTermRelationshipTypes sNpLtr;
        static float sNpLiking;
        static int[] sNpBase, sNpAfter;
        static bool sNpOffered;

        static object ForceNemesisPartner(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                NpUndo();
                List<Sim> npcs = DfNpcs();
                foreach (Sim x in npcs)
                {
                    foreach (Sim y in npcs)
                    {
                        if (y == x) continue;
                        Relationship r0 = Relationship.Get(x, y, false);
                        if (r0 != null && r0.LTR != null && r0.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.MakeEnemy)) continue;
                        sNpA = x; sNpB = y; break;
                    }
                    if (sNpA != null) break;
                }
                if (sNpA == null) throw new McpException("nemesispartner_force: no two adult NPCs (not already nemeses)");
                sNpMade = Relationship.Get(sNpA, sNpB, false) == null;
                sNpRel = Relationship.Get(sNpA, sNpB, true);
                if (sNpRel == null || sNpRel.LTR == null) throw new McpException("nemesispartner_force: no relationship could be made");
                sNpLtr = sNpRel.LTR.CurrentLTR; sNpLiking = sNpRel.LTR.Liking;
                sNpRel.LTR.ForceChangeState(LongTermRelationshipTypes.Partner);
                sNpRel.LTR.SetLiking(-100f);
                sNpAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["a"] = sNpA.FullName; r["b"] = sNpB.FullName; r["ltr"] = sNpRel.LTR.CurrentLTR.ToString(); r["liking"] = sNpRel.LTR.Liking;
                return r;
            }
            if (op == "undo") { NpUndo(); return Util.Obj(); }
            if (sNpRel == null) throw new McpException("nemesispartner_force: run op setup first");
            if (op == "trigger")
            {
                GreyedOutTooltipCallback cb = null;
                sNpBase = DfCounters();
                sNpOffered = SocialTest.TestDeclareNemesis(sNpA, sNpB, null, false, ref cb);
                sNpAfter = DfCounters();
                Dictionary<string, object> t = Util.Obj();
                t["offered"] = sNpOffered;
                return t;
            }
            if (op != "read") throw new McpException("nemesispartner_force: op setup|trigger|read|undo");
            if (sNpAfter == null) throw new McpException("nemesispartner_force: run op trigger before read");
            Dictionary<string, object> res = Util.Obj();
            int w, f, e;
            DfDelta(res, sNpBase, sNpAfter, 23463, 23464, 0, 23465, out w, out f, out e);
            res["line"] = "nemesispartner force (switch " + DfArm("nemesispartner") + "): " + sNpA.FullName + " and " + sNpB.FullName + " " + sNpRel.LTR.CurrentLTR
                + " at liking " + Math.Round(sNpRel.LTR.Liking) + ", Declare Nemesis offered " + sNpOffered + "; offered kept " + w + ", hidden " + f + ", errors " + e
                + "; verdict: " + DfVerdict(e, w, f, sNpOffered, !sNpOffered);
            return res;
        }

        static void NpUndo()
        {
            if (sNpRel != null && sNpRel.LTR != null && sNpA != null && sNpB != null)
            {
                if (sNpMade) Relationship.RemoveRelationship(sNpRel);
                else { sNpRel.LTR.ForceChangeState(sNpLtr); sNpRel.LTR.SetLiking(sNpLiking); }
            }
            sNpRel = null; sNpA = null; sNpB = null;
        }

        // ---- ceremonylisten ----
        static WeddingCeremony sClW;
        static int[] sClBase, sClAfter;
        static bool sClBefore, sClAfterSet;
        static FieldInfo sClDied = typeof(WeddingCeremony).GetField("mListenerSimDied", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static FieldInfo sClArch = typeof(WeddingCeremony).GetField("mListenerArchDisposed", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static object ForceCeremonyListen(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                ClUndo();
                if (sClDied == null || sClArch == null) throw new McpException("ceremonylisten_force: WeddingCeremony listener fields not found");
                sClW = new WeddingCeremony(); // EA's load constructor: both listeners null, as after a load
                sClAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["died_listener"] = sClDied.GetValue(sClW) != null;
                return r;
            }
            if (op == "undo") { ClUndo(); return Util.Obj(); }
            if (sClW == null) throw new McpException("ceremonylisten_force: run op setup first");
            if (op == "trigger")
            {
                sClBefore = sClDied.GetValue(sClW) != null;
                sClBase = DfCounters();
                sClW.PostLoad();
                sClAfter = DfCounters();
                sClAfterSet = sClDied.GetValue(sClW) != null;
                Dictionary<string, object> t = Util.Obj();
                t["died_listener"] = sClAfterSet;
                return t;
            }
            if (op != "read") throw new McpException("ceremonylisten_force: op setup|trigger|read|undo");
            if (sClAfter == null) throw new McpException("ceremonylisten_force: run op trigger before read");
            Dictionary<string, object> res = Util.Obj();
            int w, f, e;
            DfDelta(res, sClBase, sClAfter, 23456, 23457, 23458, 23459, out w, out f, out e);
            res["line"] = "ceremonylisten force (switch " + DfArm("ceremonylisten") + "): loaded WeddingCeremony, ring-Sim-died listener before PostLoad " + sClBefore
                + ", after " + sClAfterSet + "; missing kept " + w + ", re-added " + f + ", errors " + e + "; verdict: "
                + DfVerdict(e, w, f, !sClAfterSet, sClAfterSet && !sClBefore);
            return res;
        }

        static void ClUndo()
        {
            if (sClW == null) return;
            foreach (FieldInfo fi in new FieldInfo[] { sClDied, sClArch })
            {
                EventListener l = fi == null ? null : fi.GetValue(sClW) as EventListener;
                if (l != null) { EventTracker.RemoveListener(l); fi.SetValue(sClW, null); }
            }
            // the load constructor listed it in Situation.sAllSituations; it never ran, so take it out again
            FieldInfo all = typeof(Situation).GetField("sAllSituations", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            System.Collections.IList list = all == null ? null : all.GetValue(null) as System.Collections.IList;
            if (list != null) list.Remove(sClW);
            sClW = null;
        }
    }
}
