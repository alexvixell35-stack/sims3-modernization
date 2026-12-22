using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12002 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Two single NPCs who are strangers are made a steady couple; undo takes the relationship away again.
    public static partial class Handlers
    {
        static void RegisterForceSplitCouple()
        {
            Dispatcher.Register("spcouplesplit_force", delegate (Args a) { return GspRun(a, 0); });
        }

        static readonly string[] kGspSwitch = { "spcouplesplit" };
        static readonly int[] kGspWould = { 107080 };
        const BindingFlags kGspAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sGspBase;
        static bool sGspSet;
        delegate void GspVoidFn();
        static object GspGet(object o, Type t, string f) { return t.GetField(f, kGspAll).GetValue(o); }
        static void GspSet(object o, Type t, string f, object v) { t.GetField(f, kGspAll).SetValue(o, v); }
        static Delegate GspFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kGspAll)); }  // bind-ok: EA's concrete methods

        static SimDescription sGspA, sGspB, sGspC;
        static Relationship sGspRel;
        static bool sGspBug;
        static string sGspWhat;
        delegate void GspUndoFn();
        static readonly List<GspUndoFn> sGspBack = new List<GspUndoFn>();

        // Strangers from different homes in the world, NPCs, single, no job in common; a new relationship, taken away by undo.
        static void GspPair(bool withThird)
        {
            List<Sim> met = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && s.SimDescription.IsValidDescription
                    && s.Household != null && s.SimDescription.Partner == null && s.SimDescription.Genealogy != null && s.SimDescription.Genealogy.Spouse == null && !s.HasTrait(TraitNames.LongDistanceFriend) && !s.HasTrait(TraitNames.BroodingTrait)) met.Add(s);
            for (int i = 0; i < met.Count && sGspRel == null; i++)
                for (int j = 0; j < met.Count && sGspRel == null; j++)
                {
                    SimDescription a = met[i].SimDescription, b = met[j].SimDescription;
                    if (i == j || a.Household == b.Household || a.Age != b.Age || Relationship.Get(a, b, false) != null || a.Genealogy.IsBloodRelated(b.Genealogy) || Sims3.Gameplay.Careers.Occupation.HaveWorkingRelation(a, b)) continue;
                    sGspA = a; sGspB = b;
                    if (withThird)
                    {
                        sGspC = null;
                        foreach (Sim s in met) if (s.SimDescription != a && s.SimDescription != b && s.Household != a.Household && s.Household != b.Household) sGspC = s.SimDescription;
                        if (sGspC == null) throw new McpException("no third NPC");
                    }
                    sGspRel = Relationship.Get(a, b, true);
                }
            if (sGspRel == null) throw new McpException("no two single NPCs who are strangers");
        }

        static void GspStarted(float days) { GspSet(sGspRel.LTR, typeof(LongTermRelationship), "mWhenStateStarted", SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, days)); }

        // EA's midnight fade for this pair only: for the length of the call the town's list of relationships holds just this one.
        static void GspFade()
        {
            Dictionary<SimDescription, Dictionary<SimDescription, Relationship>> all = Relationship.sAllRelationships, one = new Dictionary<SimDescription, Dictionary<SimDescription, Relationship>>();
            one[sGspA] = new Dictionary<SimDescription, Relationship>(); one[sGspB] = new Dictionary<SimDescription, Relationship>();
            one[sGspA][sGspB] = sGspRel; one[sGspB][sGspA] = sGspRel;
            Relationship.sAllRelationships = one;
            try { Relationship.DecayAll(); sGspKept = one[sGspA].ContainsKey(sGspB); }
            finally { Relationship.sAllRelationships = all; }
        }
        static bool sGspKept;

        static object GspRun(Args a, int part)
        {
            RequireLive();
            string sw = kGspSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { GspUndo(); sGspSet = true; GspSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sGspSet; GspUndo(); return r; }
            if (!sGspSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 107082) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sGspBase = (int[])c.Clone(); GspTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sGspBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kGspWould[part];
            int would = c[ws] - sGspBase[ws], fixd = c[ws + 1] - sGspBase[ws + 1], err = c[ws + 2] - sGspBase[ws + 2];
            bool bug;
            string detail = GspRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void GspSetup(int part, Dictionary<string, object> r)
        {
            string sw = kGspSwitch[part];
            switch (sw)
            {
                case "spcouplesplit":
                {
                    GspPair(false);
                    sGspRel.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.Romantic | LongTermRelationship.InteractionBits.MakeCommitment);
                    sGspRel.LTR.SetLiking(50f);
                    if (sGspRel.LTR.CurrentLTR != LongTermRelationshipTypes.Partner || sGspA.Partner != sGspB) throw new McpException("the pair is " + sGspRel.LTR.CurrentLTR + ", not partners");
                    SimDescription a = sGspA, b = sGspB;
                    sGspBack.Add(delegate { if (a.Partner == b) a.ClearPartner(); });
                    break;
                }
            }
        }

        static void GspTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kGspSwitch[part];
            switch (sw)
            {
                case "spcouplesplit":
                {
                    ChangeRelationship quarrel = (ChangeRelationship)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ChangeRelationship));  // EA draws the Sims by chance
                    FieldInfo kind = typeof(ChangeRelationship).GetField("mActionType", kGspAll);
                    kind.SetValue(quarrel, Enum.Parse(kind.FieldType, "Decrease"));
                    GspSet(quarrel, typeof(ChangeRelationship), "mSimIdA", sGspA.SimDescriptionId);
                    GspSet(quarrel, typeof(ChangeRelationship), "mSimIdB", sGspB.SimDescriptionId);
                    SimUtils.RelationshipSpec now = SimUtils.RelationshipSpec.MakeFrom(sGspRel);
                    now.LTRName = LongTermRelationshipTypes.Friend;  // what EA draws for a quarrel between partners: 40 less up to 40
                    now.Liking = 5f;
                    GspSet(quarrel, typeof(ChangeRelationship), "mNewLTR", now);
                    float before = sGspRel.LTR.Liking;
                    quarrel.Execute();
                    sGspBug = sGspA.Partner == sGspB;
                    sGspWhat = "a quarrel takes the liking from " + before.ToString("0") + " below EA's limit of 10, afterwards they are " + sGspRel.LTR.CurrentLTR;
                    break;
                }
            }
        }

        static string GspRead(int part, out bool bug)
        {
            bug = sGspBug;
            return sGspWhat;
        }

        static void GspUndo()
        {
            for (int i = sGspBack.Count - 1; i >= 0; i--) sGspBack[i]();
            sGspBack.Clear();
            if (sGspRel != null)
            {
                foreach (SimDescription d in new SimDescription[] { sGspA, sGspB })
                    if (d.CreatedSim != null)
                        foreach (BuffNames n in new BuffNames[] { BuffNames.LostAFriend, BuffNames.NewFriend, BuffNames.Betrayed, BuffNames.HeartBroken, BuffNames.FirstRomance }) d.CreatedSim.BuffManager.RemoveElement(n);
                Relationship.RemoveRelationship(sGspRel);
            }
            sGspRel = null; sGspA = null; sGspB = null; sGspC = null; sGspWhat = null; sGspBug = false;
            sGspSet = false; sGspBase = null;
        }
    }
}
