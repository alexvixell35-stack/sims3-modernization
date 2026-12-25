using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // onebestperkind, facepaintloop (docs/12425). Both ON, switches read per call, nothing saved.
    //
    // [verified, decompiled Sims3.Gameplay.Autonomy.BestScores, PriorityQueue, InteractionCandidate] A Sim's free choice is drawn from
    // the ten best scored pairs (BestScores.Add -> PriorityQueue(10), a binary min-heap). Every copy of an object takes a place of its own,
    // and an equal score never replaces: ten chairs at 50 keep everything at 50 or less out.
    //   onebestperkind [120041-120044] when all ten places are taken, a different thing gets the place of the lowest spare copy (same
    //     definition, same class of object, a better or equal one is in the list too). A further copy only competes with spare copies. While
    //     places are free, and among ten different things, EA's rule. Scores and EA's random pick are untouched.
    // [verified, decompiled FacePaintingBooth.GetPainted.Run] An autonomous Sim draws designs until one fits his age: `while (list.Count > 0
    // && obj == null)` with a list nobody shortens, and no wait. If the booth has none for him, the game stands still.
    //   facepaintloop [120045-120047] the autonomous test says no when none of the booth's designs fits.
    public static partial class Fixes
    {
        const int kNvyKind = 120041, kNvyFull = 120044, kNvyPaint = 120045;
        const int kNvyPlaces = 10;  // EA's PriorityQueue(10)

        static FieldInfo sNvyParts, sNvyName, sNvyVersion;
        static MethodInfo sNvyPrefixes;
        static Type sNvyDef;  // FacePaintingBooth.GetPainted.Definition, private

        static void ApplyNpcVariety()
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Patch(typeof(BestScores), "Add", new Type[] { typeof(InteractionObjectPair), typeof(float) }, typeof(NvyAddHook), "AddHook", "AddOrig");
            Type part = typeof(FacePaintingBooth).GetNestedType("CasPartInfo", all);
            sNvyDef = typeof(FacePaintingBooth.GetPainted).GetNestedType("Definition", all);
            sNvyParts = typeof(FacePaintingBooth).GetField("mCasPartInfos", all);
            sNvyName = part == null ? null : part.GetField("Name", all);
            sNvyVersion = part == null ? null : part.GetField("ProductVersion", all);
            sNvyPrefixes = typeof(FacePaintingBooth.GetPainted).GetMethod("GetPrefixStrings", all, null, new Type[] { typeof(Sim) }, null);
            if (sNvyDef == null || sNvyParts == null || sNvyName == null || sNvyVersion == null || sNvyPrefixes == null) { AppliedLog().Add("facepaintloop: not found: a part of FacePaintingBooth"); return; }
            Patch(sNvyDef, "Test", new Type[] { typeof(Sim), typeof(FacePaintingBooth), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(NvyPaintHook), "TestHook", "TestOrig");
        }

        // ---- onebestperkind ------------------------------------------------------------------------------------------------

        // Copies of one thing: EA's own test for "only the best of a kind" (AddInteractionOnlyIfBest: the same definition), and the same class of
        // object. Never two Sims or two places in town: whom to talk to and where to go stay EA's choice.
        static bool NvySameKind(InteractionObjectPair a, InteractionObjectPair b)
        {
            if (a == null || b == null || (object)a.InteractionDefinition != (object)b.InteractionDefinition) return false;
            IGameObject x = a.Target, y = b.Target;
            return x != null && y != null && x.GetType() == y.GetType() && !(x is Sim) && !(x is IMetaObject);
        }

        // The place of the full list that this pair should take: -1 = EA's rule, -2 = none (it is a copy and no better than what is there).
        // Slot 0 is the lowest score (min-heap).
        static int NvyPlace(BestScores bs, InteractionObjectPair s, float score)
        {
            int own = -1;  // the best copy that is there
            for (int i = 0; i < kNvyPlaces; i++)
                if (NvySameKind(bs.Element(i).InteractionObjectPair, s) && (own < 0 || bs.Element(i).InteractionScore > bs.Element(own).InteractionScore)) own = i;
            if (own >= 0 && score <= bs.Element(0).InteractionScore) return -1;  // a copy below everything: EA drops it too
            int spare = -1;
            for (int i = 0; i < kNvyPlaces; i++)
            {
                InteractionCandidate c = bs.Element(i);
                if (spare >= 0 && c.InteractionScore >= bs.Element(spare).InteractionScore) continue;
                for (int j = 0; j < kNvyPlaces; j++)
                {
                    if (j == i) continue;
                    InteractionCandidate d = bs.Element(j);
                    if (d.InteractionScore < c.InteractionScore || (d.InteractionScore == c.InteractionScore && j > i) || !NvySameKind(c.InteractionObjectPair, d.InteractionObjectPair)) continue;
                    spare = i;
                    break;
                }
            }
            if (own < 0) return spare;  // a new thing: the lowest spare copy goes; none: EA's rule
            if (score <= bs.Element(own).InteractionScore) return spare >= 0 && score > bs.Element(spare).InteractionScore ? spare : -2;  // a copy among copies
            return spare < 0 || bs.Element(own).InteractionScore < bs.Element(spare).InteractionScore ? own : spare;                      // the new best copy: the old one is a spare now
        }

        // Brings place i to the root, its parents one step down each (the heap stays a heap), and marks it as the lowest: EA's own step then replaces it.
        static void NvyFree(BestScores bs, int i)
        {
            while (i > 0)
            {
                int up = (i - 1) >> 1;
                InteractionCandidate c = bs.Element(i), p = bs.Element(up);
                c.InteractionObjectPair = p.InteractionObjectPair; c.InteractionScore = p.InteractionScore;
                i = up;
            }
            bs.Element(0).InteractionScore = -1f;
        }

        // Every scored pair of every search comes through here: no allocation, and work only when the list is full.
        public class NvyAddHook
        {
            public void AddHook(InteractionObjectPair s, float score)
            {
                BestScores bs = (BestScores)(object)this;
                if (score > 0f && bs.Count == kNvyPlaces && !bs.AllowZeroScore)
                {
                    bool drop = false;
                    try
                    {
                        if (s.Tuning != null && !s.Tuning.AlwaysChooseBest && !(s.Target is IMetaObject))
                        {
                            int[] c = PatchCounters();
                            c[kNvyFull]++;
                            int at = NvyPlace(bs, s, score);
                            // EA would do the same: take the lowest place, or leave it out
                            bool same = at == -1 || (at == 0 && score > bs.Element(0).InteractionScore) || (at == -2 && score <= bs.Element(0).InteractionScore);
                            if (!same)
                            {
                                bool on = ShortcutOn("onebestperkind");
                                c[on ? kNvyKind + 1 : kNvyKind]++;
                                if (on && at >= 0) NvyFree(bs, at);
                                drop = on && at == -2;
                            }
                        }
                    }
                    catch (Exception) { PatchCounters()[kNvyKind + 2]++; }
                    if (drop) return;
                }
                AddOrig(s, score);
            }
            public void AddOrig(InteractionObjectPair s, float score) { }
        }

        // ---- facepaintloop -------------------------------------------------------------------------------------------------

        // EA's own question for one design (GetPainted.Run): is there a part for this age under one of the Sim's four names? Stops at the first that fits.
        static bool NvyDesignFits(Sim sim, FacePaintingBooth booth)
        {
            IList parts = (IList)sNvyParts.GetValue(booth);
            if (parts.Count == 0) return true;  // EA's loop doesn't start then
            string[] prefixes = (string[])sNvyPrefixes.Invoke(null, new object[] { sim });
            CASAgeGenderFlags age = sim.SimDescription.Age;
            foreach (object p in parts)
            {
                string name = (string)sNvyName.GetValue(p);
                uint group = ResourceUtils.ProductVersionToGroupId((ProductVersion)sNvyVersion.GetValue(p));
                foreach (string prefix in prefixes)
                {
                    CASPart part = new CASPart(new ResourceKey(ResourceUtils.HashString64(prefix + name), 55242443u, group));
                    if (part.Key != ResourceKey.kInvalidResourceKey && (part.Age & age) == age) return true;
                }
            }
            return false;
        }

        public class NvyPaintHook
        {
            public bool TestHook(Sim a, FacePaintingBooth target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                bool ok = TestOrig(a, target, isAutonomous, ref tip);
                if (!ok || !isAutonomous) return ok;
                try
                {
                    if (NvyDesignFits(a, target)) return true;
                    bool on = ShortcutOn("facepaintloop");
                    PatchCounters()[on ? kNvyPaint + 1 : kNvyPaint]++;
                    return !on;
                }
                catch (Exception) { PatchCounters()[kNvyPaint + 2]++; return ok; }
            }
            public bool TestOrig(Sim a, FacePaintingBooth target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }
    }
}
