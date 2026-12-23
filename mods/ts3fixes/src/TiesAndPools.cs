using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Family ties and swimmers (docs/11603). Four switches, all ON by default. No tuning value changes. siblingsafterparents writes EA's own
    // sibling list, which EA saves anyway; the others keep nothing. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   siblingsafterparents [103090-103092] brothers and sisters stay family when their parents are deleted from the town
    //   stepfamilyrules      [103093-103095] inviting over, bedtime, homework and "criticize family" count step family as family
    //   dipperlistnull       [103096-103098] a skinny dipper who is gone leaves the pool's list, and a missing one stops nobody
    //   breathown            [103099-103101] in the breath contest each Sim's own state counts, not that of the one who asked
    public static partial class Fixes
    {
        const int kTapSiblings = 103090, kTapStep = 103093, kTapDipper = 103096, kTapBreath = 103099;

        const BindingFlags kTapAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TapDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TapTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TapDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static readonly Dictionary<string, bool> sTapSaid = new Dictionary<string, bool>();  // each kind of error is written to the log once

        static void TapThrew(string sw, int would, Exception e)
        {
            PatchCounters()[would + 2]++;
            string kind = sw + e.GetType().Name;
            if (sTapSaid.ContainsKey(kind)) return;
            sTapSaid[kind] = true;
            DiagLine(sw + ": threw " + e);
        }

        static bool TapHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sTapParents = typeof(Genealogy).GetField("mNaturalParents", kTapAll), sTapChildren = typeof(Genealogy).GetField("mChildren", kTapAll), sTapActor = typeof(Pool.HoldBreathContest).GetField("Actor", kTapAll),
            sTapNaked = typeof(SwimmingInPool).GetField("mIsSkinnyDipping", kTapAll), sTapSwimmer = typeof(SwimmingInPool).GetField("mSim", kTapAll);

        static void ApplyTiesAndPools()
        {
            if (ShortcutOn("siblingsafterparents") && TapHave("siblingsafterparents", sTapParents, "Genealogy.mNaturalParents") && TapHave("siblingsafterparents", sTapChildren, "Genealogy.mChildren"))
                Patch(typeof(Genealogy), "ClearAllGenealogyInformation", Type.EmptyTypes, typeof(TapClearHook), "ClearHook", "ClearOrig");
            if (ShortcutOn("stepfamilyrules"))
            {
                Type[] test = new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
                Patch(typeof(Genealogy), "IsBloodRelated", new Type[] { typeof(Genealogy) }, typeof(TapBloodHook), "BloodHook", "BloodOrig");
                Patch(typeof(SocialTest), "TestInviteOver", test, typeof(TapInviteHook), "TestHook", "TestOrig");
                Patch(typeof(SocialTest), "IsActorInSameHouseholdOrHasLikingWithTarget", test, typeof(TapOrderHook), "TestHook", "TestOrig");
                Patch(typeof(SocialTest), "TestCriticizeFamily", test, typeof(TapCriticHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("dipperlistnull"))
            {
                Patch(typeof(Pool), "SkinnyDippersReactToTeenOrBelow", new Type[] { typeof(List<ulong>) }, typeof(TapReactHook), "ReactHook", "ReactOrig");
                if (TapHave("dipperlistnull", sTapNaked, "SwimmingInPool.mIsSkinnyDipping") && TapHave("dipperlistnull", sTapSwimmer, "SwimmingInPool.mSim"))
                    Patch(typeof(SwimmingInPool), "OnSimDestroy", Type.EmptyTypes, typeof(TapGoneHook), "GoneHook", "GoneOrig");  // for dipperlistnull
            }
            if (ShortcutOn("breathown") && TapHave("breathown", sTapActor, "Pool.HoldBreathContest.Actor"))
                Patch(typeof(Pool.HoldBreathContest), "GetNumberOfLoop", new Type[] { typeof(Sim) }, typeof(TapBreathHook), "LoopHook", "LoopOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Write these two down as siblings? Only when neither has a parent left: as long as one has, EA works it out from the parents.
        internal static bool TapWrite(int parentsA, int parentsB, bool known) { return parentsA == 0 && parentsB == 0 && !known; }

        // Is the state of the one who asked taken for the other one?
        internal static bool TapMixed(bool same, bool askerHas, bool simHas) { return !same && askerHas && !simHas; }

        // ---- siblingsafterparents ---------------------------------------------------------------------------------------

        // -1: no list at all
        static int TapParents(Genealogy g) { List<Genealogy> l = (List<Genealogy>)sTapParents.GetValue(g); return l == null ? -1 : l.Count; }

        // Have these two just stopped being siblings? EA's question fills the copy of the Sim it is asked about, and that copy stays when the
        // last parent goes. So nothing is asked while a parent is left, and then both ways round: one copy alone is half a tie.
        static bool TapLost(Genealogy a, Genealogy b)
        {
            int pa = TapParents(a), pb = TapParents(b);
            return TapWrite(pa, pb, pa != 0 || pb != 0 || (Genealogy.IsSibling(a, b) && Genealogy.IsSibling(b, a)));
        }

        public class TapClearHook
        {
            public void ClearHook()
            {
                List<KeyValuePair<Genealogy, Genealogy>> pairs = null;
                try
                {
                    List<Genealogy> kids = (List<Genealogy>)sTapChildren.GetValue(this);
                    if (kids != null && kids.Count > 1)
                    {
                        pairs = new List<KeyValuePair<Genealogy, Genealogy>>();
                        for (int i = 0; i < kids.Count; i++)
                            for (int k = i + 1; k < kids.Count; k++) if (kids[i] != null && kids[k] != null) pairs.Add(new KeyValuePair<Genealogy, Genealogy>(kids[i], kids[k]));
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { TapThrew("siblingsafterparents", kTapSiblings, e); }
                ClearOrig();
                if (pairs != null) TapClearAfter(pairs);
            }
            public void ClearOrig() { }
        }

        // The game looks up the handler with the address behind the call: a try that starts directly after EA's body would also catch
        // what EA's body throws, count it as ours and swallow it. So the second half has its own method.
        static void TapClearAfter(List<KeyValuePair<Genealogy, Genealogy>> pairs)
        {
            try
            {
                // a copied family tree can have no list of parents at all (EA's Genealogy.Clone); EA's sibling rules throw on it
                for (int i = pairs.Count - 1; i >= 0; i--) if (TapParents(pairs[i].Key) < 0 || TapParents(pairs[i].Value) < 0) pairs.RemoveAt(i);
                int lost = 0, back = 0;
                foreach (KeyValuePair<Genealogy, Genealogy> p in pairs) if (TapLost(p.Key, p.Value)) lost++;
                if (lost == 0 || !TapTry("siblingsafterparents", kTapSiblings)) return;
                foreach (KeyValuePair<Genealogy, Genealogy> p in pairs)
                    if (TapLost(p.Key, p.Value)) p.Key.AddSibling(p.Value);  // EA's way for siblings without parents
                foreach (KeyValuePair<Genealogy, Genealogy> p in pairs) if (TapLost(p.Key, p.Value)) back++;
                TapDone(back == 0, kTapSiblings);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TapThrew("siblingsafterparents", kTapSiblings, e); }
        }

        // ---- stepfamilyrules --------------------------------------------------------------------------------------------

        static int sTapFamily;  // > 0 while one of the three rules asks; they run to the end without a pause

        public class TapBloodHook
        {
            public bool BloodHook(Genealogy other)
            {
                bool blood = BloodOrig(other);
                if (blood || sTapFamily == 0) return blood;
                try
                {
                    if (other == null || !((Genealogy)(object)this).IsStepRelated(other) || !TapTry("stepfamilyrules", kTapStep)) return blood;
                    TapDone(true, kTapStep);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { TapThrew("stepfamilyrules", kTapStep, e); }
                return blood;
            }
            public bool BloodOrig(Genealogy other) { return false; }
        }

        public class TapInviteHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                sTapFamily++;
                try { return TestOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback); } finally { sTapFamily--; }
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class TapOrderHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                sTapFamily++;
                try { return TestOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback); } finally { sTapFamily--; }
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class TapCriticHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                sTapFamily++;
                try { return TestOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback); } finally { sTapFamily--; }
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- dipperlistnull ---------------------------------------------------------------------------------------------

        public class TapReactHook
        {
            public static void ReactHook(List<ulong> skinnyDipperIDList)
            {
                try
                {
                    List<ulong> gone = null;
                    if (skinnyDipperIDList != null)
                        foreach (ulong id in skinnyDipperIDList)
                        {
                            SimDescription d = SimDescription.Find(id);
                            if (d != null && (d.CreatedSim == null || d.CreatedSim.Posture == null)) { if (gone == null) gone = new List<ulong>(); gone.Add(id); }  // EA asks him for his posture
                        }
                    if (gone != null && TapTry("dipperlistnull", kTapDipper))
                    {
                        foreach (ulong id in gone) skinnyDipperIDList.Remove(id);
                        TapDone(!skinnyDipperIDList.Contains(gone[0]), kTapDipper);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { TapThrew("dipperlistnull", kTapDipper, e); }
                ReactOrig(skinnyDipperIDList);
            }
            public static void ReactOrig(List<ulong> skinnyDipperIDList) { }
        }

        public class TapGoneHook
        {
            public void GoneHook()
            {
                GoneOrig();
                TapGoneAfter((SwimmingInPool)(object)this);
            }
            public void GoneOrig() { }
        }

        // its own method for the same reason as TapClearAfter
        static void TapGoneAfter(SwimmingInPool p)
        {
            try
            {
                Pool pool = p.ContainerPool as Pool;
                Sim s = sTapSwimmer.GetValue(p) as Sim;
                if (pool != null && s != null && s.SimDescription != null && (bool)sTapNaked.GetValue(p) && ShortcutOn("dipperlistnull")) pool.RemoveSkinnyDipper(s);  // as when he gets out
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TapThrew("dipperlistnull", kTapDipper, e); }
        }

        // ---- breathown --------------------------------------------------------------------------------------------------

        public class TapBreathHook
        {
            public int LoopHook(Sim sim)
            {
                Sim asker = null;
                try
                {
                    Sim a = sTapActor.GetValue(this) as Sim;
                    if (a != null && sim != null && a.BuffManager != null && sim.BuffManager != null && TapMixed(a == sim, a.BuffManager.HasElement(BuffNames.Blizzard), sim.BuffManager.HasElement(BuffNames.Blizzard)) && TapTry("breathown", kTapBreath)) asker = a;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { TapThrew("breathown", kTapBreath, e); }
                if (asker == null) return LoopOrig(sim);
                try { sTapActor.SetValue(this, sim); return LoopOrig(sim); }  // EA's count, with the Sim it is made for in the place it looks at
                finally { sTapActor.SetValue(this, asker); TapDone(sTapActor.GetValue(this) == asker, kTapBreath); }
            }
            public int LoopOrig(Sim sim) { return 0; }
        }
    }
}
