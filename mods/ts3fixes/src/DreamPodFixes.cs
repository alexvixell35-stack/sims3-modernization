using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Dream pods (docs/8404). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   dreamanimstate   [71100-71102] a steady dream keeps its animation; it no longer jumps to another kind every few minutes
    //   dreamcleanupran  [71103-71105] cancelling a second Sleep order does not end the dream that is running
    //   dreamskillneed   [71106-71108] the 12 dreams that need a skill are offered only to a Sim who has it
    //   podshieldcount   [71109-71111] a nap in the pod no longer upsets the shield for the next dreamers
    public static partial class Fixes
    {
        const int kDpfAnim = 71100, kDpfClean = 71103, kDpfNeed = 71106, kDpfShield = 71109;
        const BindingFlags kDpfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). DpfDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool DpfTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void DpfDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool DpfHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void DpfVoidFn();
        static readonly FieldInfo sDpfLast = typeof(BedDreamPod.DreamPodSleep).GetField("mPreviousDreamScore", kDpfAll), sDpfShields = typeof(BedDreamPod).GetField("mForceFieldRequestCount", kDpfAll),
            sDpfGood = typeof(BedDreamPod).GetField("kMinScoreForGoodDreamOutcome", kDpfAll), sDpfNormal = typeof(BedDreamPod).GetField("kMinScoreForNeutralDreamOutcome", kDpfAll),
            sDpfZzz = typeof(BedDreamPod.DreamPodData).GetField("mZzzEffect", kDpfAll);

        static void ApplyDreamPodFixes()
        {
            if (ShortcutOn("dreamanimstate") && DpfHave("dreamanimstate", sDpfLast, "DreamPodSleep.mPreviousDreamScore") && DpfHave("dreamanimstate", sDpfZzz, "DreamPodData.mZzzEffect")
                && DpfHave("dreamanimstate", sDpfGood, "BedDreamPod.kMinScoreForGoodDreamOutcome") && DpfHave("dreamanimstate", sDpfNormal, "BedDreamPod.kMinScoreForNeutralDreamOutcome"))
            {
                Patch(typeof(BedDreamPod.DreamPodSleep), "RequestSleepAnimation", Type.EmptyTypes, typeof(DpfAnimHook), "AskHook", "AskOrig");
                Patch(typeof(BedDreamPod.DreamPodData), "StartZzzEffect", Type.EmptyTypes, typeof(DpfZzzHook), "StartHook", "StartOrig");
            }
            if (ShortcutOn("dreamcleanupran"))
                Patch(typeof(BedDreamPod.DreamPodSleep), "Cleanup", Type.EmptyTypes, typeof(DpfCleanHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("dreamskillneed"))
                Patch(typeof(BedDreamPod), "GetValidDreamsForSim", new Type[] { typeof(Sim) }, typeof(DpfNeedHook), "ListHook", "ListOrig");
            if (ShortcutOn("podshieldcount") && DpfHave("podshieldcount", sDpfShields, "BedDreamPod.mForceFieldRequestCount"))
            {
                Patch(typeof(BedDreamPod), "UnrequestForceField", Type.EmptyTypes, typeof(DpfShieldHook), "EndHook", "EndOrig");
                Patch(typeof(BedDreamPod), "RequestActivateForceField", Type.EmptyTypes, typeof(DpfShieldHook), "BeginHook", "BeginOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The kind of a dream by its score: 0 good, 1 normal, 2 bad (the order of EA's DreamState).
        internal static int DpfKind(float score, float good, float normal) { return score >= good ? 0 : score >= normal ? 1 : 2; }

        // EA asks for another animation although the kind is the same? (a steady bad dream is the one case it gets right)
        internal static bool DpfJumps(int kind, int last) { return kind == last && kind < 2; }

        // Does the Sim have what the dream needs?
        internal static bool DpfMeets(int has, int needs) { return has >= needs; }

        // ---- dreamanimstate ----------------------------------------------------------------------------------------------

        // The dream of this Sim in this pod, or null (EA's GetDreamData).
        static BedDreamPod.DreamData DpfDream(BedDreamPod pod, Sim s)
        {
            BedDreamPod.DreamPodData d = pod == null || s == null ? null : pod.GetPartContaining(s) as BedDreamPod.DreamPodData;
            return d == null ? null : d.DreamData;
        }

        public class DpfAnimHook
        {
            public void AskHook()
            {
                try
                {
                    BedDreamPod.DreamPodSleep i = (BedDreamPod.DreamPodSleep)(object)this;
                    BedDreamPod.DreamData d = DpfDream(i.Target, i.Actor);
                    if (d != null && DpfJumps(DpfKind(d.CurrentDreamScore, (float)sDpfGood.GetValue(null), (float)sDpfNormal.GetValue(null)), (int)sDpfLast.GetValue(this)) && DpfTry("dreamanimstate", kDpfAnim))
                    {
                        DpfDone(true, kDpfAnim);
                        return;  // the right animation is on
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDpfAnim + 2]++; }
                AskOrig();
            }
            public void AskOrig() { }
        }

        public class DpfZzzHook
        {
            // each change of the animation starts a new effect over the old one, which then nobody can stop
            public void StartHook()
            {
                try { if (sDpfZzz.GetValue(this) != null && ShortcutOn("dreamanimstate")) ((BedDreamPod.DreamPodData)(object)this).StopZzzEffect(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDpfAnim + 2]++; }
                StartOrig();
            }
            public void StartOrig() { }
        }

        // ---- dreamcleanupran ---------------------------------------------------------------------------------------------

        public class DpfCleanHook
        {
            public void CleanupHook()
            {
                BedDreamPod.DreamPodSleep i = (BedDreamPod.DreamPodSleep)(object)this;
                MethodInfo end = null;
                try
                {
                    // never begun, while this Sim sleeps on another order of the same kind in the same pod. A first order that is
                    // cancelled before it begins still ends EA's way, else the chosen dream would stay with the pod.
                    BedDreamPod.DreamPodSleep now = i.Actor != null ? i.Actor.CurrentInteraction as BedDreamPod.DreamPodSleep : null;
                    if (i.InteractionStartedAt.Ticks == 0 && now != null && now != i && now.InteractionStartedAt.Ticks != 0 && now.Target == i.Target && DpfTry("dreamcleanupran", kDpfClean))
                    {
                        end = typeof(BedDreamPod.DreamPodSleep).BaseType.GetMethod("Cleanup", kDpfAll);
                        DpfDone(end != null, kDpfClean);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDpfClean + 2]++; }
                if (end != null) ((DpfVoidFn)Bind(typeof(DpfVoidFn), i, end))();
                else CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- dreamskillneed ----------------------------------------------------------------------------------------------

        static Dictionary<BedDreamPod.NonPersistableDreamData, KeyValuePair<SkillNames, int>> sDpfNeeds;  // dreams whose one skill EA's reader skips

        // EA's reader takes a list of skill and level pairs only when it is longer than one pair, and every dream has one pair.
        static void DpfReadNeeds()
        {
            Dictionary<BedDreamPod.NonPersistableDreamData, KeyValuePair<SkillNames, int>> r = new Dictionary<BedDreamPod.NonPersistableDreamData, KeyValuePair<SkillNames, int>>();
            XmlDbData data = XmlDbData.ReadData("DreamPodDreams");
            XmlDbTable t = null;
            if (data != null && data.Tables.TryGetValue("DreamThemes", out t) && t != null)
                foreach (XmlDbRow row in t.Rows)
                {
                    DreamIdentification id;
                    BedDreamPod.NonPersistableDreamData d;
                    SkillNames skill;
                    string[] p = row.GetString("RequiredSkillsAndLevel").Split(',');
                    if (p.Length != 2 || !row.TryGetEnum("DreamIdentification", out id, DreamIdentification.kDreamId_Invalid) || !BedDreamPod.sNonPersistableDreamDataList.TryGetValue(id, out d)) continue;
                    if (d.mRequiredSkills == null && ParserFunctions.TryParseEnum(p[0].Trim(), out skill, SkillNames.None) && skill != SkillNames.None) r[d] = new KeyValuePair<SkillNames, int>(skill, ParserFunctions.ParseInt(p[1].Trim(), 0));
                }
            sDpfNeeds = r;
        }

        // The requirement goes where EA's reader would have put it; switched off, it goes out again.
        static void DpfSetNeeds(bool on)
        {
            foreach (KeyValuePair<BedDreamPod.NonPersistableDreamData, KeyValuePair<SkillNames, int>> n in sDpfNeeds)
            {
                n.Key.mRequiredSkills = on ? new List<SkillNames>(new SkillNames[] { n.Value.Key }) : null;
                n.Key.mRequiredSkillLevels = on ? new List<int>(new int[] { n.Value.Value }) : null;
            }
        }

        public class DpfNeedHook
        {
            protected List<DreamIdentification> ListHook(Sim sim)
            {
                bool on = false;
                try
                {
                    if (sDpfNeeds == null) DpfReadNeeds();
                    bool lacks = false;
                    foreach (KeyValuePair<SkillNames, int> n in sDpfNeeds.Values) lacks |= !DpfMeets(sim.SkillManager.GetSkillLevel(n.Key), Math.Max(n.Value, 0));
                    on = lacks ? DpfTry("dreamskillneed", kDpfNeed) : ShortcutOn("dreamskillneed");
                    DpfSetNeeds(on);
                    if (on && lacks) DpfDone(true, kDpfNeed);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDpfNeed + 2]++; }
                return ListOrig(sim);
            }
            protected List<DreamIdentification> ListOrig(Sim sim) { return null; }
        }

        // ---- podshieldcount ----------------------------------------------------------------------------------------------

        public class DpfShieldHook
        {
            // BedNap ends a request it never made; the count goes below zero and stays there
            public void EndHook()
            {
                try
                {
                    if ((int)sDpfShields.GetValue(this) <= 0 && DpfTry("podshieldcount", kDpfShield))
                    {
                        sDpfShields.SetValue(this, 0);
                        DpfDone(true, kDpfShield);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDpfShield + 2]++; }
                EndOrig();
            }
            public void EndOrig() { }

            public void BeginHook()
            {
                try { if ((int)sDpfShields.GetValue(this) < 0 && DpfTry("podshieldcount", kDpfShield)) { sDpfShields.SetValue(this, 0); DpfDone(true, kDpfShield); } }  // from an older save
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDpfShield + 2]++; }
                BeginOrig();
            }
            public void BeginOrig() { }
        }
    }
}
