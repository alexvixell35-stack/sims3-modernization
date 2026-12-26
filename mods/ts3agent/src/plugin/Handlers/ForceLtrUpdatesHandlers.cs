using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // ltrupdates_force (repros lostfriendorigin-force and hauntedbothsides-force, docs/3010).
    //   {case: "lfo", op: "setup"}   B = an instantiated human NPC (teen or older, no Lost a Friend buff, not Brooding),
    //                                A = a human Sim description with no Sim object and no relationship with B; a new
    //                                relationship (A first, as EA's FriendlyAndNonRomanticLtrUpdates takes it) is made
    //                                friends (SetLiking 60, EA's UpdateLTR sets HaveBeenFriends).
    //   {case: "lfo", op: "trigger"} SetLiking 0: EA's UpdateLTR runs the lose-a-friend branch; B's Lost a Friend origin is read.
    //   {case: "lfo", op: "read"}    "lostfriendorigin force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"
    //                                BROKEN = B's moodlet "from socializing" (would up); FIXED = from neglect (fixed up).
    //   {case: "lfo", op: "undo"}    removes B's Lost a Friend / New Friend buffs and the relationship setup made.
    //   {case: "hbs", op: "setup"}   A, B, C = three instantiated human NPCs; A and B friends (SetLiking 60); A gets EA's
    //                                Haunted buff tied to a stand-in urnstone whose ghost is C, B gets Haunted tied to one
    //                                whose ghost is A (EA reads only Urnstone.DeadSimsDescription.CreatedSim there).
    //   {case: "hbs", op: "trigger"} calls EA's LongTermRelationship.UpdateHauntedSimGhostRelationship(A, B), then cancels
    //                                A's queue (EA's buff removal queues "return to grave" on the ghost, here a live Sim).
    //   {case: "hbs", op: "read"}    "hauntedbothsides force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"
    //                                BROKEN = B keeps Haunted (would up); FIXED = B's Haunted removed (fixed up).
    //   {case: "hbs", op: "undo"}    removes both Haunted buffs (stand-in urnstones cleared first: no ghost is sent off).
    public static partial class Handlers
    {
        static void RegisterForceLtrUpdates() { Dispatcher.Register("ltrupdates_force", ForceLtrUpdates); }

        const int kLtfLfoWould = 31680, kLtfLfoFixed = 31681, kLtfLfoErr = 31682;
        const int kLtfHbsWould = 31684, kLtfHbsFixed = 31685, kLtfHbsErr = 31686;
        static readonly List<ulong> sLtfUsedA = new List<ulong>();
        static SimDescription sLtfA;
        static Sim sLtfB, sLtfHa, sLtfHb, sLtfHc;
        delegate void LtfHauntFn(Sim a, Sim b);
        static Relationship sLtfRel, sLtfHrel;
        static bool sLtfHrelMade;
        static int[] sLtfBase, sLtfAfter;
        static string sLtfOrigin;
        static bool sLtfHaunted;

        static int[] LtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kLtfHbsErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool LtfNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove
                && !s.IsSelectable && s.Household != Household.ActiveHousehold && s.BuffManager != null;
        }

        static object ForceLtrUpdates(Args a)
        {
            RequireLive();
            string kase = a.Str("case", "lfo"), op = a.Str("op", "read");
            if (kase == "lfo") return LtfLfo(op);
            if (kase == "hbs") return LtfHbs(op);
            throw new McpException("ltrupdates_force: case lfo|hbs");
        }

        static object LtfLfo(string op)
        {
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = LtfLfoUndo(); return r; }
            if (op == "setup")
            {
                LtfLfoUndo();
                sLtfB = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (LtfNpc(s) && !s.BuffManager.HasElement(BuffNames.LostAFriend) && !s.TraitManager.HasElement(TraitNames.BroodingTrait)) { sLtfB = s; break; }
                if (sLtfB == null) throw new McpException("ltrupdates_force lfo: no instantiated human NPC without Lost a Friend");
                sLtfA = null;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h.IsActive) continue;
                    foreach (SimDescription d in h.AllSimDescriptions)
                        if (d != null && d.CreatedSim == null && d.IsHuman && d.TeenOrAbove && !d.IsDead && d.IsValidDescription && !sLtfUsedA.Contains(d.SimDescriptionId)
                            && Relationship.Get(d, sLtfB.SimDescription, false) == null) { sLtfA = d; break; }
                    if (sLtfA != null) break;
                }
                if (sLtfA == null) throw new McpException("ltrupdates_force lfo: no human Sim description without a Sim object and without a relationship to B");
                sLtfUsedA.Add(sLtfA.SimDescriptionId);
                sLtfRel = Relationship.Get(sLtfA, sLtfB.SimDescription, true);
                if (sLtfRel == null || sLtfRel.SimDescriptionA != sLtfA) { LtfLfoUndo(); throw new McpException("ltrupdates_force lfo: the new relationship does not hold A first"); }
                sLtfRel.LTR.SetLiking(60f);
                if (!sLtfRel.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.HaveBeenFriends)) { LtfLfoUndo(); throw new McpException("ltrupdates_force lfo: liking 60 did not make them friends"); }
                sLtfBase = (int[])LtfCounters().Clone(); sLtfAfter = null; sLtfOrigin = null;
                r["a"] = sLtfA.FullName; r["b"] = sLtfB.FullName; r["ltr"] = sLtfRel.LTR.CurrentLTR.ToString();
                return r;
            }
            if (sLtfRel == null || sLtfB == null) throw new McpException("ltrupdates_force lfo: run op setup first");
            if (op == "trigger")
            {
                if (sLtfA.CreatedSim != null) throw new McpException("ltrupdates_force lfo: A got a Sim object meanwhile (run op setup again)");
                sLtfBase = (int[])LtfCounters().Clone();
                sLtfRel.LTR.SetLiking(0f);
                sLtfAfter = (int[])LtfCounters().Clone();
                BuffInstance bi = sLtfB.BuffManager.GetElement(BuffNames.LostAFriend);
                sLtfOrigin = bi == null ? "none" : bi.BuffOrigin.ToString();
                r["ltr"] = sLtfRel.LTR.CurrentLTR.ToString(); r["origin"] = sLtfOrigin;
                return r;
            }
            if (op != "read") throw new McpException("ltrupdates_force: op setup|trigger|read|undo");
            if (sLtfAfter == null) throw new McpException("ltrupdates_force lfo: run op trigger before read");
            int would = sLtfAfter[kLtfLfoWould] - sLtfBase[kLtfLfoWould], fix = sLtfAfter[kLtfLfoFixed] - sLtfBase[kLtfLfoFixed], err = sLtfAfter[kLtfLfoErr] - sLtfBase[kLtfLfoErr];
            bool? on = ModOn("lostfriendorigin");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sLtfOrigin == "FromSocialization" ? "BROKEN" : fix > 0 && would == 0 && sLtfOrigin == "FromNeglect" ? "FIXED" : "NOBUG";
            r["line"] = "lostfriendorigin force (switch " + (on == true ? "on" : "off") + "): " + sLtfA.FullName + " (no Sim object) and " + sLtfB.FullName
                + " stopped being friends: " + sLtfB.FullName + "'s Lost a Friend origin " + sLtfOrigin + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            r["would_31680"] = would; r["fixed_31681"] = fix; r["errors_31682"] = err;
            return r;
        }

        static bool LtfLfoUndo()
        {
            bool had = sLtfRel != null;
            try
            {
                if (sLtfB != null && sLtfB.BuffManager != null && sLtfA != null)
                {
                    sLtfB.BuffManager.RemoveElement(BuffNames.LostAFriend, sLtfA.SimDescriptionId);
                    sLtfB.BuffManager.RemoveElement(BuffNames.NewFriend, sLtfA.SimDescriptionId);
                    sLtfB.BuffManager.RemoveElement(BuffNames.LostAFriend);
                }
                if (sLtfRel != null) Relationship.RemoveRelationship(sLtfRel);
            }
            catch (Exception) { }
            sLtfRel = null; sLtfAfter = null;
            return had;
        }

        static BuffHaunted.BuffInstanceHaunted LtfHaunt(Sim s, SimDescription ghost)
        {
            if (!s.BuffManager.AddElement(BuffNames.Haunted, Origin.None)) throw new McpException("ltrupdates_force hbs: EA's Haunted buff was not added (Supernatural not installed?)");
            BuffHaunted.BuffInstanceHaunted h = s.BuffManager.GetElement(BuffNames.Haunted) as BuffHaunted.BuffInstanceHaunted;
            if (h == null) throw new McpException("ltrupdates_force hbs: no Haunted buff instance");
            Urnstone u = (Urnstone)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(UrnstoneHuman));
            u.DeadSimsDescription = ghost;
            h.mUrnStone = u;
            h.mGhostsAlreadyFriendlyWith = null;
            return h;
        }

        static object LtfHbs(string op)
        {
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = LtfHbsUndo(); return r; }
            if (op == "setup")
            {
                LtfHbsUndo();
                List<Sim> pick = new List<Sim>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (LtfNpc(s) && !s.BuffManager.HasElement(BuffNames.Haunted)) { pick.Add(s); if (pick.Count == 3) break; }
                if (pick.Count < 3) throw new McpException("ltrupdates_force hbs: needs three instantiated human NPCs without Haunted");
                sLtfHa = pick[0]; sLtfHb = pick[1]; sLtfHc = pick[2];
                sLtfHrelMade = Relationship.Get(sLtfHa.SimDescription, sLtfHb.SimDescription, false) == null;
                sLtfHrel = Relationship.Get(sLtfHa.SimDescription, sLtfHb.SimDescription, true);
                if (sLtfHrel == null) throw new McpException("ltrupdates_force hbs: no relationship for A and B");
                sLtfHrel.LTR.SetLiking(60f);
                if (!sLtfHrel.AreFriends()) { LtfHbsUndo(); throw new McpException("ltrupdates_force hbs: liking 60 did not make A and B friends"); }
                LtfHaunt(sLtfHa, sLtfHc.SimDescription);  // A haunted by another ghost (C)
                LtfHaunt(sLtfHb, sLtfHa.SimDescription);  // B haunted by A, and they are friends now
                sLtfBase = (int[])LtfCounters().Clone(); sLtfAfter = null;
                r["a"] = sLtfHa.FullName; r["b"] = sLtfHb.FullName; r["c"] = sLtfHc.FullName;
                return r;
            }
            if (sLtfHrel == null || sLtfHa == null || sLtfHb == null) throw new McpException("ltrupdates_force hbs: run op setup first");
            if (op == "trigger")
            {
                if (!sLtfHa.BuffManager.HasElement(BuffNames.Haunted) || !sLtfHb.BuffManager.HasElement(BuffNames.Haunted)) throw new McpException("ltrupdates_force hbs: the setup no longer holds (run op setup again)");
                MethodInfo m = typeof(LongTermRelationship).GetMethod("UpdateHauntedSimGhostRelationship", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (m == null) throw new McpException("ltrupdates_force hbs: LongTermRelationship.UpdateHauntedSimGhostRelationship not found");
                sLtfBase = (int[])LtfCounters().Clone();
                ((LtfHauntFn)Delegate.CreateDelegate(typeof(LtfHauntFn), sLtfHrel.LTR, m))(sLtfHa, sLtfHb);  // bind-ok: concrete; hooked, so Invoke would throw
                sLtfAfter = (int[])LtfCounters().Clone();
                sLtfHa.InteractionQueue.CancelAllInteractions();  // EA's removal sends "the ghost" (here a live Sim) back to its grave
                sLtfHaunted = sLtfHb.BuffManager.HasElement(BuffNames.Haunted);
                r["b_haunted"] = sLtfHaunted; r["a_haunted"] = sLtfHa.BuffManager.HasElement(BuffNames.Haunted);
                return r;
            }
            if (op != "read") throw new McpException("ltrupdates_force: op setup|trigger|read|undo");
            if (sLtfAfter == null) throw new McpException("ltrupdates_force hbs: run op trigger before read");
            int would = sLtfAfter[kLtfHbsWould] - sLtfBase[kLtfHbsWould], fix = sLtfAfter[kLtfHbsFixed] - sLtfBase[kLtfHbsFixed], err = sLtfAfter[kLtfHbsErr] - sLtfBase[kLtfHbsErr];
            bool? on = ModOn("hauntedbothsides");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sLtfHaunted ? "BROKEN" : fix > 0 && would == 0 && !sLtfHaunted ? "FIXED" : "NOBUG";
            r["line"] = "hauntedbothsides force (switch " + (on == true ? "on" : "off") + "): " + sLtfHa.FullName + " (haunted by " + sLtfHc.FullName + ") and "
                + sLtfHb.FullName + " (haunted by " + sLtfHa.FullName + ") are friends: " + sLtfHb.FullName + " haunted after the update " + sLtfHaunted
                + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            r["would_31684"] = would; r["fixed_31685"] = fix; r["errors_31686"] = err;
            return r;
        }

        static bool LtfHbsUndo()
        {
            bool had = sLtfHrel != null;
            foreach (Sim s in new Sim[] { sLtfHa, sLtfHb })
            {
                try
                {
                    if (s == null || s.BuffManager == null) continue;
                    BuffHaunted.BuffInstanceHaunted h = s.BuffManager.GetElement(BuffNames.Haunted) as BuffHaunted.BuffInstanceHaunted;
                    if (h == null) continue;
                    h.mUrnStone = null;  // stand-in urnstone: no ghost to send back
                    s.BuffManager.RemoveElement(BuffNames.Haunted);
                }
                catch (Exception) { }
            }
            try { if (sLtfHrel != null && sLtfHrelMade) Relationship.RemoveRelationship(sLtfHrel); } catch (Exception) { }
            sLtfHrel = null; sLtfAfter = null;
            return had;
        }
    }
}
